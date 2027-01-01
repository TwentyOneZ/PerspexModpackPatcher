using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace PerspexModpackPatcher.Preloader;

// BepInEx discovers this in BepInEx/patchers before Chainloader.Start loads plugins.
public static class LegendsCompatibility
{
    private const string PublishedHash = "6D57A47434FAE8BDA9C71379189E15731C996512A2CCA12F73E747F61A9048F8";
    public static IEnumerable<string> TargetDLLs => Array.Empty<string>();
    public static void Patch(AssemblyDefinition _) { }

    // Run after BepInEx has patched and loaded UnityEngine.CoreModule. Accessing Chainloader
    // in Initialize loads that assembly too early and prevents the BepInEx entrypoint patch.
    public static void Finish()
    {
        var harmony = new Harmony("twentyonez.perspex.legends.preloader");
        harmony.Patch(AccessTools.Method(typeof(Chainloader), "Start"),
            transpiler: new HarmonyMethod(typeof(LegendsCompatibility), nameof(RedirectPluginLoad)));
        try
        {
            var resolver = Type.GetType("BepInEx.Preloader.PreloaderRunner, BepInEx.Preloader", true);
            harmony.Patch(AccessTools.DeclaredMethod(resolver, "LocalResolve"),
                prefix: new HarmonyMethod(typeof(LegendsCompatibility), nameof(ResolveDynamicLocations)));
        }
        catch (Exception error)
        {
            BepInEx.Logging.Logger.CreateLogSource("Perspex DynamicLocations compatibility")
                .LogWarning("Could not hook the BepInEx assembly resolver: " + error);
        }
    }

    public static IEnumerable<CodeInstruction> RedirectPluginLoad(IEnumerable<CodeInstruction> source)
    {
        var instructions = source.ToList();
        var original = AccessTools.Method(typeof(Assembly), nameof(Assembly.LoadFile), new[] { typeof(string) });
        var replacement = AccessTools.Method(typeof(LegendsCompatibility), nameof(LoadPlugin));
        var matches = instructions.Where(i => i.Calls(original)).ToArray();
        if (matches.Length != 1) throw new InvalidOperationException("BepInEx plugin loader changed; cannot intercept Legends safely.");
        matches[0].operand = replacement;
        return instructions;
    }

    public static Assembly LoadPlugin(string path)
    {
        if (string.Equals(Path.GetFileName(path), "DynamicLocations.dll", StringComparison.OrdinalIgnoreCase))
            return LoadDynamicLocations(path);
        if (!string.Equals(Path.GetFileName(path), "ValheimLegends.dll", StringComparison.OrdinalIgnoreCase))
            return Assembly.LoadFile(path);

        using (var sha = SHA256.Create())
        using (var stream = File.OpenRead(path))
        {
            var actual = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
            if (!string.Equals(actual, PublishedHash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Perspex expects the published Dekas Valheim Legends 0.7.10 DLL; found SHA256 " + actual);
        }

        using (var legends = AssemblyDefinition.ReadAssembly(path))
        using (var game = AssemblyDefinition.ReadAssembly(Path.Combine(Paths.ManagedPath, "assembly_valheim.dll")))
        {
            var counts = Rewrite(legends, game);
            using (var buffer = new MemoryStream())
            {
                legends.Write(buffer);
                BepInEx.Logging.Logger.CreateLogSource("Perspex Legends compatibility")
                    .LogInfo($"Patched Dekas Legends in memory: {counts.status} status, {counts.message} message, {counts.effect} effect calls.");
                return Assembly.Load(buffer.ToArray());
            }
        }
    }

    private static Assembly dynamicLocations;

    // A mod that searches the types of every assembly before DynamicLocations loads (Wire's Acoustics does) makes
    // BepInEx resolve ValheimRAFT's reference from disk. ValheimRAFT would then keep using that unpatched copy.
    public static bool ResolveDynamicLocations(ResolveEventArgs args, ref Assembly __result)
    {
        if (new AssemblyName(args.Name).Name != "DynamicLocations") return true;
        if (dynamicLocations == null)
        {
            var path = Directory.GetFiles(Paths.PluginPath, "DynamicLocations.dll", SearchOption.AllDirectories).FirstOrDefault();
            if (path == null) return true;
            LoadDynamicLocations(path);
        }
        __result = dynamicLocations;
        return false;
    }

    // The plugin loader and the resolver must share one copy.
    private static Assembly LoadDynamicLocations(string path) => dynamicLocations ??= ReadDynamicLocations(path);

    private static Assembly ReadDynamicLocations(string path)
    {
        var log = BepInEx.Logging.Logger.CreateLogSource("Perspex DynamicLocations compatibility");
        byte[] patched;
        try
        {
            using (var resolver = new DefaultAssemblyResolver())
            {
                // Writing needs the enum types behind constants, which live beside the game and plugins.
                resolver.AddSearchDirectory(Paths.ManagedPath);
                resolver.AddSearchDirectory(Paths.BepInExAssemblyDirectory);
                resolver.AddSearchDirectory(Path.GetDirectoryName(path));
                using (var plugin = AssemblyDefinition.ReadAssembly(path, new ReaderParameters { AssemblyResolver = resolver }))
                using (var game = AssemblyDefinition.ReadAssembly(Path.Combine(Paths.ManagedPath, "assembly_valheim.dll")))
                using (var buffer = new MemoryStream())
                {
                    if (!RewriteDynamicLocations(plugin, game))
                    {
                        log.LogInfo("No ambiguous PokeLocalZone lookup found; loading the original DLL.");
                        return Assembly.LoadFile(path);
                    }
                    plugin.Write(buffer);
                    patched = buffer.ToArray();
                }
            }
        }
        catch (Exception error)
        {
            log.LogWarning("Could not patch DynamicLocations; loading the original DLL: " + error);
            return Assembly.LoadFile(path);
        }
        log.LogInfo("Patched the PokeLocalZone lookup in memory.");
        return Assembly.Load(patched);
    }

    // Valheim10Compatibility adds PokeLocalZone(Vector2i) beside the native overload, so the
    // name-only reflection in PlayerSpawnController's static constructor becomes ambiguous and
    // every spawn fails. Name the native parameter type in that lookup.
    public static bool RewriteDynamicLocations(AssemblyDefinition plugin, AssemblyDefinition game)
    {
        var module = plugin.MainModule;
        var constructor = module.GetType("DynamicLocations.Controllers.PlayerSpawnController")?
            .Methods.SingleOrDefault(m => m.Name == ".cctor");
        if (constructor == null) return false;
        var lookups = constructor.Body.Instructions.Where(i => i.Operand is MethodReference call &&
            call.DeclaringType.FullName == "System.Type" && call.Name == "GetMethod" && call.Parameters.Count == 2 &&
            call.Parameters[1].ParameterType.FullName == "System.Reflection.BindingFlags" &&
            i.Previous?.Previous?.Operand as string == "PokeLocalZone").ToArray();
        if (lookups.Length != 1) return false;

        var zone = module.ImportReference(game.MainModule.GetType("ZoneSystem").Methods
            .Single(m => m.Name == "PokeLocalZone").Parameters[0].ParameterType);
        var old = (MethodReference)lookups[0].Operand;
        var type = old.DeclaringType;
        var scope = type.Scope;
        TypeReference Reference(string space, string name) => new TypeReference(space, name, module, scope);
        var typed = new MethodReference("GetMethod", old.ReturnType, type) { HasThis = true };
        typed.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
        typed.Parameters.Add(new ParameterDefinition(old.Parameters[1].ParameterType));
        typed.Parameters.Add(new ParameterDefinition(Reference("System.Reflection", "Binder")));
        typed.Parameters.Add(new ParameterDefinition(new ArrayType(type)));
        typed.Parameters.Add(new ParameterDefinition(new ArrayType(
            new TypeReference("System.Reflection", "ParameterModifier", module, scope, true))));
        var fromHandle = new MethodReference("GetTypeFromHandle", type, type);
        fromHandle.Parameters.Add(new ParameterDefinition(
            new TypeReference("System", "RuntimeTypeHandle", module, scope, true)));

        var processor = constructor.Body.GetILProcessor();
        foreach (var instruction in new[]
        {
            processor.Create(Mono.Cecil.Cil.OpCodes.Ldnull),
            processor.Create(Mono.Cecil.Cil.OpCodes.Ldc_I4_1),
            processor.Create(Mono.Cecil.Cil.OpCodes.Newarr, type),
            processor.Create(Mono.Cecil.Cil.OpCodes.Dup),
            processor.Create(Mono.Cecil.Cil.OpCodes.Ldc_I4_0),
            processor.Create(Mono.Cecil.Cil.OpCodes.Ldtoken, zone),
            processor.Create(Mono.Cecil.Cil.OpCodes.Call, fromHandle),
            processor.Create(Mono.Cecil.Cil.OpCodes.Stelem_Ref),
            processor.Create(Mono.Cecil.Cil.OpCodes.Ldnull)
        }) processor.InsertBefore(lookups[0], instruction);
        lookups[0].Operand = typed;
        return true;
    }

    public static (int status, int message, int effect) Rewrite(AssemblyDefinition legends, AssemblyDefinition game)
    {
        var module = legends.MainModule;
        var gameTypes = game.MainModule.Types.ToDictionary(t => t.FullName);
        MethodDefinition Current(string type, string name, int count, string first) =>
            gameTypes[type].Methods.Single(m => m.Name == name && m.Parameters.Count == count &&
                m.Parameters[0].ParameterType.FullName == first);

        var statusEffect = module.ImportReference(Current("SEMan", "AddStatusEffect", 5, "StatusEffect"));
        var statusHash = module.ImportReference(Current("SEMan", "AddStatusEffect", 5, "System.Int32"));
        var message = module.ImportReference(Current("Character", "Message", 5, "MessageHud/MessageType"));
        var effect = module.ImportReference(Current("EffectList", "Create", 6, "UnityEngine.Vector3"));
        var zdoId = effect.Parameters[5].ParameterType;
        var counts = (status: 0, message: 0, effect: 0);

        foreach (var method in AllTypes(module.Types).SelectMany(t => t.Methods).Where(m => m.HasBody))
        {
            var processor = method.Body.GetILProcessor();
            foreach (var instruction in method.Body.Instructions.ToArray())
            {
                if (!(instruction.Operand is MethodReference old)) continue;
                if (old.DeclaringType.FullName == "SEMan" && old.Name == "AddStatusEffect" && old.Parameters.Count == 4)
                {
                    processor.InsertBefore(instruction, processor.Create(Mono.Cecil.Cil.OpCodes.Ldc_I4_M1));
                    instruction.Operand = old.Parameters[0].ParameterType.FullName == "StatusEffect" ? statusEffect : statusHash;
                    counts.status++;
                }
                else if (old.DeclaringType.FullName == "Character" && old.Name == "Message" && old.Parameters.Count == 4)
                {
                    processor.InsertBefore(instruction, processor.Create(Mono.Cecil.Cil.OpCodes.Ldc_I4_0));
                    instruction.Operand = message;
                    counts.message++;
                }
                else if (old.DeclaringType.FullName == "EffectList" && old.Name == "Create" && old.Parameters.Count == 5)
                {
                    var variant = new VariableDefinition(zdoId);
                    method.Body.Variables.Add(variant);
                    method.Body.InitLocals = true;
                    processor.InsertBefore(instruction, processor.Create(Mono.Cecil.Cil.OpCodes.Ldloca, variant));
                    processor.InsertBefore(instruction, processor.Create(Mono.Cecil.Cil.OpCodes.Initobj, zdoId));
                    processor.InsertBefore(instruction, processor.Create(Mono.Cecil.Cil.OpCodes.Ldloc, variant));
                    instruction.Operand = effect;
                    counts.effect++;
                }
            }
        }
        if (counts.status != 93 || counts.message != 92 || counts.effect != 4)
            throw new InvalidOperationException($"Unexpected Dekas Legends call sites: {counts}.");
        return counts;
    }

    private static IEnumerable<TypeDefinition> AllTypes(IEnumerable<TypeDefinition> roots)
    {
        foreach (var type in roots)
        {
            yield return type;
            foreach (var nested in AllTypes(type.NestedTypes)) yield return nested;
        }
    }
}
