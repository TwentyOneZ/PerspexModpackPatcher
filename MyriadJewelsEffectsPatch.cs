using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Jewelcrafting.GemEffects;
using MyriadJewels.Effects.Bloodstone;
using MyriadJewels.Effects.Carnelian;
using MyriadJewels.Effects.Pyrite;
using MyriadJewels.Effects.Synergies;
using MyriadJewels.Effects.Tourmaline;
using UnityEngine;
using JewelApi = Jewelcrafting.API;

namespace PerspexModpackPatcher;

// MyriadJewels 0.1.4 only reads adrenaline from Balrond Battle Flow and dual wielding from Balrond Dual Mastery.
// Without them its Bloodstone, Adrenal Spike and dual wield gems do nothing. Here they use the game's own
// adrenaline and Smoothbrain DualWield. Regeneration delays, which shrank again on every update, are also fixed.
internal static class MyriadJewelsEffectsPatch
{
    private const float HighAdrenaline = 0.60f, HighAdrenalineSovereign = 0.45f, LowAdrenaline = 0.30f;
    private const float ActivationSeconds = 6f, SurgeSeconds = 5f;
    // Hits this close together, such as both weapons of a pair or several enemies, are one attack.
    private const float AttackSeconds = 0.2f;
    // Adrenal Spike and Warpath together, on average, for each attack.
    private const float MaxAdrenalinePerAttack = 0.5f;
    private const string CrowPrefab = "Volture", CrowPrefabFallback = "Bat";
    private const float CrowScale = 0.6f;

    internal static bool Installed;

    private static bool decaying, filled;
    private static float activeUntil, surgeUntil, pulseUntil, pulseBonus;
    private static float attackStart = -1f, rhythmUntil;
    private static int attack, activationAttack, surgeAttack = -1, rhythmHits;

    // Replaces only these effects of the MyriadJewels table. Slots and synergy requirements are the original ones.
    private const string Values = @"
Manic Cycle:
  slot: weapon
  gem: bloodstone
  power: [8, 14, 20]
Surge Detonate:
  slot: chest
  gem: bloodstone
  power: [30, 45, 60]
Overcharge Lean:
  slot: trinket
  gem: bloodstone
  power: [6, 10, 15]
Crest Amp:
  slot: head
  gem: bloodstone
  power: [4, 7, 10]
Trinket Resonance:
  item: [JC_Necklace_Red, JC_Necklace_Green, JC_Necklace_Blue, JC_Necklace_Yellow, JC_Necklace_Purple, JC_Necklace_Black, JC_Necklace_Orange]
  gem: bloodstone
  power: [10, 15, 20]
Adrenal Spike:
  slot: trinket
  gem: pyrite
  power:
    power: [1, 1.5, 2]
    chance: [8, 12, 15]
Off-Hand Catch-Up:
  slot: legs
  gem: tourmaline
  power: [5, 9, 14]
Paired Rhythm:
  slot: weapon
  gem: tourmaline
  power: [3, 5, 8]
Manic Engine:
  conditions:
    - bloodstone >= 4
    - red >= 2
    - red > yellow
  effect:
    Manic Engine: 10
Crest Sovereign:
  conditions:
    - bloodstone >= 4
    - yellow >= 2
    - yellow > red
  effect:
    Crest Sovereign: 4
Opposed Hearts:
  conditions:
    - bloodstone >= 3
    - purple >= 3
  effect:
    Opposed Hearts: 6
Twin Tempest:
  conditions:
    - tourmaline >= 4
    - black < 2
  effect:
    Twin Tempest: 5
Warpath:
  conditions:
    - tourmaline >= 3
    - bloodstone >= 3
  effect:
    Warpath: 0.3
";

    private static readonly (string name, string description, string detail)[] Texts =
    {
        ("Combat Crow", "Summons a small volture that scales with your kit.", "Combat volture familiar; gem quality $1%."),
        ("Manic Cycle", "You gain more adrenaline.", "Adrenaline gained increased by $1%."),
        ("Surge Detonate", "Your first attack after the trinket activates hits harder.",
            "After your trinket activates, your first attack within 5 seconds deals $1% more damage."),
        ("Overcharge Lean", "More damage after the trinket activates.",
            "Damage increased by $1% for 6 seconds after your trinket activates."),
        ("High-Water Anchor", "High adrenaline fades slower and protects you.",
            "At 60% adrenaline or more, it decays $1% slower and you take less damage, by about a sixth of that value."),
        ("Crest Amp", "More damage while adrenaline is high.", "Damage increased by $1% at 60% adrenaline or more."),
        ("Trinket Resonance", "The trinket's effect lasts longer.", "The effect of your trinket lasts $1% longer."),
        ("Adrenal Spike", "Attacks have a chance to give adrenaline.", "$2% chance on each attack to gain $1 adrenaline."),
        ("Twin Blade Aptitude", "Dual wield skills up.", "Your skill with the second weapon is increased by $1."),
        ("Off-Hand Catch-Up", "The second weapon of a pair hits harder.", "Your second weapon deals $1% more damage."),
        ("Paired Rhythm", "Hits with a pair of weapons build up damage.",
            "Every 4 hits with two weapons: $1% more damage for 3 seconds."),
        ("Manic Engine", "More adrenaline and a stronger Surge Detonate.",
            "Adrenaline gained increased by $1%. Surge Detonate deals 15% more."),
        ("Crest Sovereign", "Adrenaline counts as high sooner and gives damage.",
            "Adrenaline counts as high from 45% instead of 60%. While it is high, damage is increased by $1%."),
        ("Fused Pulse", "Faster eitr regeneration while adrenaline is high.",
            "Eitr regeneration increased by $1% while adrenaline is high."),
        ("Opposed Hearts", "Protection while adrenaline is low, damage after the trinket activates.",
            "Damage taken reduced by $1% below 30% adrenaline. Damage increased by $1% for 6 seconds after your trinket activates."),
        ("Twin Tempest", "A stronger pair of weapons and a longer Paired Rhythm.",
            "Damage with two weapons increased by $1%. Paired Rhythm lasts 5 seconds."),
        ("Warpath", "Attacks with a pair or a two-handed weapon give adrenaline.",
            "Each attack with two weapons or a two-handed weapon gives $1 adrenaline."),
        ("Pack & Pulse", "Familiars hit harder after the trinket activates.",
            "Familiars deal $1% more damage for 6 seconds after your trinket activates.")
    };

    internal static void Install(Harmony harmony)
    {
        var familiars = Find("Howlite.FamiliarController");
        AddValues();

        Remove(harmony, AccessTools.Method(typeof(Character), nameof(Character.Damage)), "Bloodstone.BloodstoneCombat", "Prefix");
        Remove(harmony, AccessTools.Method(typeof(Character), "RPC_Damage"), "Bloodstone.BloodstoneEdgeDefense", "Prefix");
        Remove(harmony, AccessTools.Method(typeof(Player), "FixedUpdate"), "Bloodstone.BloodstonePulseWatcher", "Postfix");
        Remove(harmony, AccessTools.Method(typeof(Player), "UpdateStats", Type.EmptyTypes), "Carnelian.CarnelianUpdateStats", "Prefix");
        Remove(harmony, AccessTools.Method(typeof(Humanoid), "BlockAttack"), "Carnelian.CombatBreath+ReduceBlockStamina", "Prefix");

        harmony.Patch(AccessTools.Method(typeof(Player), "RPC_UseStamina"), postfix: Own(nameof(StaminaDelay)));
        harmony.Patch(AccessTools.Method(typeof(Player), "RPC_UseEitr"), postfix: Own(nameof(EitrDelay)));
        // First in and last out, so that other mods that restore this field do not keep the reduced value.
        harmony.Patch(AccessTools.Method(typeof(Humanoid), "BlockAttack"),
            prefix: Own(nameof(BeforeBlock), Priority.First), finalizer: Own(nameof(AfterBlock), Priority.Last));

        harmony.Patch(AccessTools.Method(typeof(Player), "UpdateStats", new[] { typeof(float) }),
            prefix: Own(nameof(BeforeStats)), finalizer: Own(nameof(AfterStats)));
        harmony.Patch(AccessTools.Method(typeof(SEMan), nameof(SEMan.ModifyAdrenaline)),
            finalizer: Own(nameof(AfterModifyAdrenaline), Priority.Last));
        harmony.Patch(AccessTools.Method(typeof(Player), nameof(Player.AddAdrenaline)),
            prefix: Own(nameof(BeforeAdrenaline)), postfix: Own(nameof(AfterAdrenaline)));
        harmony.Patch(AccessTools.Method(typeof(SEMan), nameof(SEMan.ModifyEitrRegen)), postfix: Own(nameof(EitrRegen)));

        harmony.Patch(AccessTools.Method(typeof(Character), nameof(Character.Damage)), prefix: Own(nameof(Dealt), Priority.Low));
        harmony.Patch(AccessTools.Method(typeof(Character), "RPC_Damage"), prefix: Own(nameof(Taken), Priority.Low));
        harmony.Patch(AccessTools.Method(typeof(Skills), nameof(Skills.GetSkillFactor)), postfix: Own(nameof(SkillFactor)));

        harmony.Patch(AccessTools.Method(familiars, "Maintain"), transpiler: Own(nameof(UseVolture)));
        harmony.Patch(AccessTools.Method(familiars, "ComputeStats"), postfix: Own(nameof(FamiliarSize)));
        harmony.Patch(AccessTools.Method(familiars, "ScaleOutgoingHit"), postfix: Own(nameof(FamiliarHit)));

        harmony.Patch(AccessTools.Method(typeof(Localization), nameof(Localization.SetupLanguage)),
            postfix: Own(nameof(AddTexts), Priority.Last));
        FixKeys();
        AddTexts(Localization.instance);
        Installed = true;
    }

    private static HarmonyMethod Own(string name, int priority = Priority.Normal) =>
        new(typeof(MyriadJewelsEffectsPatch), name) { priority = priority };

    private static Type Find(string name) => AccessTools.TypeByName("MyriadJewels.Effects." + name)
        ?? throw new TypeLoadException("MyriadJewels 0.1.4 " + name);

    private static void Remove(Harmony harmony, MethodBase original, string type, string method)
    {
        var patch = AccessTools.Method(Find(type), method) ?? throw new MissingMethodException(type, method);
        harmony.Unpatch(original, patch);
    }

    // Jewelcrafting names the table after the assembly that calls it, so this cannot be inlined.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddValues() => JewelApi.AddGemConfig(Values);

    // The game ends a text key at "-" and "&", so the names with them were shown as "[jc_effect_high]-water_anchor".
    private static string Key(string name) => name.Replace(" & ", " and ").Replace('-', '_').Replace(' ', '_');

    private static void FixKeys()
    {
        foreach (var (name, _, _) in Texts)
            if (EffectDef.ValidEffects.TryGetValue(name, out var effect)) EffectDef.EffectNames[effect] = Key(name);
    }

    private static void AddTexts(Localization __instance)
    {
        var add = AccessTools.Method(typeof(Localization), "AddWord");
        foreach (var (name, description, detail) in Texts)
        {
            var key = "jc_effect_" + Key(name).ToLowerInvariant();
            add.Invoke(__instance, new object[] { key, name });
            add.Invoke(__instance, new object[] { key + "_desc", description });
            add.Invoke(__instance, new object[] { key + "_desc_detail", detail });
        }
    }

    // --- Adrenaline ---

    private static float AdrenalineShare(Player player)
    {
        var max = player.GetMaxAdrenaline();
        return max > 0f ? player.GetAdrenaline() / max : -1f; // no trinket
    }

    private static bool IsHigh(Player player)
    {
        var share = AdrenalineShare(player);
        return share >= HighAdrenaline || share >= HighAdrenalineSovereign &&
            JewelApi.GetEffectPower<CrestSovereign.Config>(player, "Crest Sovereign").Power > 0f;
    }

    private static void BeforeStats(Player __instance) => decaying = __instance == Player.m_localPlayer;

    private static void AfterStats() => decaying = false;

    // Status effects can add adrenaline while the trinket activates, so each call keeps its own result.
    private static void BeforeAdrenaline(Player __instance, ref float v, out bool __state)
    {
        __state = filled;
        filled = false;
        if (__instance != Player.m_localPlayer) return;
        if (v > 0f)
            v *= 1f + (JewelApi.GetEffectPower<ManicCycle.Config>(__instance, "Manic Cycle").Power +
                       JewelApi.GetEffectPower<ManicEngine.Config>(__instance, "Manic Engine").Power) / 100f;
        else if (v < 0f && decaying && IsHigh(__instance))
            v *= 1f - Mathf.Clamp(JewelApi.GetEffectPower<HighWaterAnchor.Config>(__instance, "High-Water Anchor").Power, 0f, 90f) / 100f;
    }

    private static void AfterModifyAdrenaline(Character ___m_character, float use)
    {
        if (___m_character is Player player && player == Player.m_localPlayer)
            filled = player.GetMaxAdrenaline() > 0f && player.GetAdrenaline() + use >= player.GetMaxAdrenaline();
    }

    private static void AfterAdrenaline(Player __instance, bool __state)
    {
        var activated = filled && __instance == Player.m_localPlayer && __instance.GetAdrenaline() <= 0f;
        filled = __state;
        if (!activated) return;
        activeUntil = Time.time + ActivationSeconds;
        surgeUntil = Time.time + SurgeSeconds;
        activationAttack = attack;
        surgeAttack = -1;
        pulseBonus = JewelApi.GetEffectPower<PackAndPulse.Config>(__instance, "Pack & Pulse").Power / 100f;
        pulseUntil = Time.time + ActivationSeconds;

        var longer = JewelApi.GetEffectPower<TrinketResonance.Config>(__instance, "Trinket Resonance").Power / 100f;
        foreach (var item in __instance.GetInventory().GetAllItems())
        {
            var original = item.m_equipped ? item.m_shared.m_fullAdrenalineSE : null;
            if (original == null || original.m_ttl <= 0f) continue;
            var effect = __instance.GetSEMan().GetStatusEffect(original.NameHash());
            if (effect != null) effect.m_ttl = original.m_ttl * (1f + longer);
        }
    }

    private static void EitrRegen(Character ___m_character, ref float eitrMultiplier)
    {
        if (___m_character is Player player && player == Player.m_localPlayer && IsHigh(player))
            eitrMultiplier += JewelApi.GetEffectPower<FusedPulse.Config>(player, "Fused Pulse").Power / 100f;
    }

    // --- Damage ---

    private static void Dealt(Character __instance, HitData hit)
    {
        var player = Player.m_localPlayer;
        if (player == null || hit == null || __instance == player || hit.GetAttacker() != player) return;
        var dual = LegendsDualWieldBalancePatch.IsDual(player);
        if (Time.time - attackStart > AttackSeconds)
        {
            attackStart = Time.time;
            attack++;
            AttackAdrenaline(player, dual);
        }

        var active = Time.time < activeUntil;
        var bonus = 0f;
        if (IsHigh(player))
            bonus += JewelApi.GetEffectPower<CrestAmp.Config>(player, "Crest Amp").Power +
                     JewelApi.GetEffectPower<CrestSovereign.Config>(player, "Crest Sovereign").Power;
        if (active)
            bonus += JewelApi.GetEffectPower<OverchargeLean.Config>(player, "Overcharge Lean").Power +
                     JewelApi.GetEffectPower<OpposedHearts.Config>(player, "Opposed Hearts").Power;
        // The attack that filled the bar is not the first one after it.
        if (surgeAttack < 0 && Time.time < surgeUntil && attack > activationAttack) surgeAttack = attack;
        if (surgeAttack == attack)
        {
            var surge = JewelApi.GetEffectPower<SurgeDetonate.Config>(player, "Surge Detonate").Power;
            if (surge > 0f)
                bonus += surge + 1.5f * JewelApi.GetEffectPower<ManicEngine.Config>(player, "Manic Engine").Power;
        }
        if (bonus > 0f) hit.ApplyModifier(1f + bonus / 100f);
        if (!dual) return;

        var tempest = JewelApi.GetEffectPower<TwinTempest.Config>(player, "Twin Tempest").Power;
        var rhythm = JewelApi.GetEffectPower<PairedRhythm.Config>(player, "Paired Rhythm").Power;
        if (rhythm > 0f && ++rhythmHits >= 4)
        {
            rhythmHits = 0;
            rhythmUntil = Time.time + (tempest > 0f ? 5f : 3f);
        }
        bonus = tempest + (Time.time < rhythmUntil ? rhythm : 0f);
        if (bonus > 0f) hit.ApplyModifier(1f + bonus / 100f);
    }

    private static void AttackAdrenaline(Player player, bool dual)
    {
        if (player.GetMaxAdrenaline() <= 0f) return;
        var spike = JewelApi.GetEffectPower<AdrenalSpike.Config>(player, "Adrenal Spike");
        var chance = spike.Power > 0f
            ? Mathf.Clamp01((spike.Chance + JewelApi.GetEffectPower<Cascade.Config>(player, "Cascade").Power) / 100f) : 0f;
        var twoHanded = player.LeftItem == null &&
            player.RightItem?.m_shared.m_itemType == ItemDrop.ItemData.ItemType.TwoHandedWeapon;
        var warpath = dual || twoHanded ? JewelApi.GetEffectPower<Warpath.Config>(player, "Warpath").Power : 0f;
        var average = chance * spike.Power + warpath;
        if (average <= 0f) return;
        var gain = warpath + (UnityEngine.Random.value < chance ? spike.Power : 0f);
        if (average > MaxAdrenalinePerAttack) gain *= MaxAdrenalinePerAttack / average;
        if (gain > 0f) player.AddAdrenaline(gain);
    }

    private static void Taken(Character __instance, HitData hit)
    {
        if (__instance is not Player player || player != Player.m_localPlayer || hit == null) return;
        var share = AdrenalineShare(player);
        if (share < 0f) return;
        var less = share < LowAdrenaline ? JewelApi.GetEffectPower<OpposedHearts.Config>(player, "Opposed Hearts").Power : 0f;
        if (IsHigh(player))
            less += AnchorProtection(JewelApi.GetEffectPower<HighWaterAnchor.Config>(player, "High-Water Anchor").Power);
        if (less > 0f) hit.ApplyModifier(1f - Mathf.Min(less, 20f) / 100f);
    }

    // 12, 20 and 30% slower decay give 2, 3 and 5% protection.
    internal static float AnchorProtection(float power) =>
        power <= 12f ? power / 6f : power <= 20f ? 2f + (power - 12f) / 8f : power <= 30f ? 3f + (power - 20f) / 5f : power / 6f;

    // --- Two weapons ---

    private static void SkillFactor(Player ___m_player, Skills.SkillType __0, ref float __result)
    {
        if (__result >= 1f || ___m_player == null || ___m_player != Player.m_localPlayer ||
            !LegendsDualWieldBalancePatch.IsDualSkill(__0)) return;
        __result = Mathf.Min(1f, __result +
            JewelApi.GetEffectPower<TwinBladeAptitude.Config>(___m_player, "Twin Blade Aptitude").Power / 100f);
    }

    // Called by LegendsDualWieldBalancePatch, which sets the damage of the second weapon.
    internal static float OffhandBonus(Player player) => player != Player.m_localPlayer ? 1f :
        1f + JewelApi.GetEffectPower<OffHandCatchUp.Config>(player, "Off-Hand Catch-Up").Power / 100f;

    // --- Stamina and eitr ---

    private static void StaminaDelay(Player __instance, float v, ref float ___m_staminaRegenTimer)
    {
        if (v == 0f || __instance != Player.m_localPlayer) return;
        ___m_staminaRegenTimer *= Shorter(JewelApi.GetEffectPower<SecondWind.Config>(__instance, "Second Wind").Power +
                                          JewelApi.GetEffectPower<SecondLung.Config>(__instance, "Second Lung").Power);
    }

    private static void EitrDelay(Player __instance, float v, ref float ___m_eitrRegenTimer)
    {
        if (v == 0f || __instance != Player.m_localPlayer) return;
        ___m_eitrRegenTimer *= Shorter(JewelApi.GetEffectPower<ClearHead.Config>(__instance, "Clear Head").Power +
                                       JewelApi.GetEffectPower<OrangeReservoir.Config>(__instance, "Orange Reservoir").Power);
    }

    private static float Shorter(float percent) => 1f - Mathf.Clamp(percent, 0f, 90f) / 100f;

    private static void BeforeBlock(Humanoid __instance, out float __state)
    {
        __state = __instance.m_blockStaminaDrain;
        if (__instance is not Player player || player != Player.m_localPlayer) return;
        var less = JewelApi.GetEffectPower<CombatBreath.Config>(player, "Combat Breath").Power +
                   JewelApi.GetEffectPower<SecondLung.Config>(player, "Second Lung").Power;
        if (less > 0f) __instance.m_blockStaminaDrain *= 100f / (100f + less);
    }

    private static void AfterBlock(Humanoid __instance, float __state) => __instance.m_blockStaminaDrain = __state;

    // --- Familiars ---

    // The crow prefabs come from a Balrond mod that is not in the pack.
    private static IEnumerable<CodeInstruction> UseVolture(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var replaced = 0;
        foreach (var instruction in code)
        {
            if (instruction.opcode != OpCodes.Ldstr) continue;
            var name = (string)instruction.operand;
            if (name != "CrowNestling_bal" && name != "GiantCrow_bal") continue;
            instruction.operand = name == "CrowNestling_bal" ? CrowPrefab : CrowPrefabFallback;
            replaced++;
        }
        if (replaced != 2) throw new InvalidOperationException("MyriadJewels 0.1.4 crow prefabs not found");
        return code;
    }

    private static void FamiliarSize(object __1, ref float __6)
    {
        if (Convert.ToInt32(__1) == 1) __6 *= CrowScale; // FamiliarKind.Crow
    }

    private static void FamiliarHit(HitData __0)
    {
        if (Time.time >= pulseUntil || pulseBonus <= 0f || Player.m_localPlayer == null) return;
        var view = __0?.GetAttacker()?.GetComponent<ZNetView>();
        if (view == null || !view.IsValid() || view.GetZDO().GetInt("Myriad.Familiar") <= 0 ||
            view.GetZDO().GetLong("Myriad.FamiliarOwner") != Player.m_localPlayer.GetPlayerID()) return;
        __0.ApplyModifier(1f + pulseBonus);
    }
}
