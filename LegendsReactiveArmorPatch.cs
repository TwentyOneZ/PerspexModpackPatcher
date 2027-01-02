using System.Linq;
using EpicMMOSystem;
using HarmonyLib;
using UnityEngine;
using ValheimLegends;

namespace PerspexModpackPatcher;

internal static class LegendsReactiveArmorPatch
{
    private const string ArmorName = "SE_VL_Reactivearmor";
    private const string CooldownName = "SE_VL_CDReactivearmor";
    private static readonly int ArmorHash = ArmorName.GetStableHashCode();
    private static readonly int CooldownHash = CooldownName.GetStableHashCode();

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(ObjectDB), "Awake"),
            postfix: new HarmonyMethod(typeof(LegendsReactiveArmorPatch), nameof(Register)));
        var copy = AccessTools.Method(typeof(ObjectDB), "CopyOtherDB");
        if (copy != null) harmony.Patch(copy,
            postfix: new HarmonyMethod(typeof(LegendsReactiveArmorPatch), nameof(Register)));
        if (ObjectDB.instance != null) Register(ObjectDB.instance);
        harmony.Patch(AccessTools.Method(typeof(Class_Metavoker), "Process_Input"),
            prefix: new HarmonyMethod(typeof(LegendsReactiveArmorPatch), nameof(Input)) { priority = Priority.First });
        harmony.Patch(AccessTools.Method(typeof(Character), "RPC_Damage"),
            prefix: new HarmonyMethod(typeof(LegendsReactiveArmorPatch), nameof(Absorb)) { priority = Priority.First });
    }

    private static void Register(ObjectDB __instance)
    {
        if (__instance.m_StatusEffects == null) return;
        if (!__instance.m_StatusEffects.Exists(effect => effect != null && effect.name == ArmorName))
            __instance.m_StatusEffects.Add(ScriptableObject.CreateInstance<PerspexReactiveArmor>());
        if (!__instance.m_StatusEffects.Exists(effect => effect != null && effect.name == CooldownName))
            __instance.m_StatusEffects.Add(ScriptableObject.CreateInstance<PerspexReactiveCooldown>());
    }

    private static float Cooldown() => VL_Utility.GetLightCooldownTime;
    private static float Cost() => 20f * VL_GlobalConfigs.g_EnergyCostModifer *
                                   LegendsEconomyPatch.Reduction(LevelSystem.Instance.getParameter(Parameter.Agility));

    private static bool Input(Player player)
    {
        if (player != Player.m_localPlayer || !player.IsBlocking()) return true;
        if (VL_Utility.Ability1_Input_Down)
        {
            if (player.GetSEMan().GetStatusEffect(ArmorHash) is PerspexReactiveArmor { Charges: > 0 } armor)
                Release(player, armor);
            else Activate(player);
            return false;
        }
        // Dekas releases its own version of the armor with Block + Ability 3.
        return !VL_Utility.Ability3_Input_Down;
    }

    private static void Activate(Player player)
    {
        var effects = player.GetSEMan();
        if (effects.HaveStatusEffect(CooldownHash))
        {
            player.Message(MessageHud.MessageType.TopLeft, "Reactive Armor is not ready.");
            return;
        }
        var cost = Cost();
        if (player.GetStamina() < cost)
        {
            player.Message(MessageHud.MessageType.TopLeft, $"Need {cost:0.#} stamina for Reactive Armor.");
            return;
        }
        if (ObjectDB.instance != null) Register(ObjectDB.instance);
        player.UseStamina(cost);
        var cooldown = ScriptableObject.CreateInstance<PerspexReactiveCooldown>();
        cooldown.m_ttl = Cooldown() * 6f;
        effects.AddStatusEffect(cooldown);
        if (effects.HaveStatusEffect(ArmorHash)) effects.RemoveStatusEffect(ArmorHash, false);
        effects.AddStatusEffect(ScriptableObject.CreateInstance<PerspexReactiveArmor>());
        ValheimLegends.ValheimLegends.shouldUseGuardianPower = false;
        Effect(player, "fx_VL_ParticleLightburst");
        player.RaiseSkill(ValheimLegends.ValheimLegends.AbjurationSkill, VL_Utility.GetLightSkillGain * 3f);
    }

    private static void Release(Player player, PerspexReactiveArmor armor)
    {
        var effects = player.GetSEMan();
        effects.RemoveStatusEffect(ArmorHash, false);
        var cooldown = effects.GetStatusEffect(CooldownHash);
        if (cooldown != null)
            cooldown.m_ttl = Mathf.Max(Cooldown() * 3f,
                cooldown.m_ttl - Cooldown() * 3f * armor.Charges / armor.MaxCharges);
        ValheimLegends.ValheimLegends.shouldUseGuardianPower = false;
        Effect(player, "fx_VL_Lightburst");
        Discharge(player, armor);
    }

    // Each of the nearest enemies takes the whole stored damage and is then staggered.
    private static void Discharge(Player player, PerspexReactiveArmor armor)
    {
        var damage = armor.ReleaseDamage;
        armor.Absorbed = 0f;
        if (damage <= 0f) return;
        var origin = player.transform.position;
        var targets = Character.GetAllCharacters()
            .Where(target => target != null && !target.IsDead() && BaseAI.IsEnemy(player, target) &&
                             Vector3.Distance(origin, target.transform.position) <= 6f &&
                             VL_Utility.LOS_IsValid(target, origin, player.GetCenterPoint()))
            .OrderBy(target => Vector3.Distance(origin, target.transform.position))
            .Take(armor.MaxCharges).ToList();
        foreach (var target in targets)
        {
            var direction = target.transform.position - origin;
            var hit = new HitData();
            hit.m_damage.m_lightning = damage;
            hit.m_point = target.GetCenterPoint();
            hit.m_dir = direction.normalized;
            hit.m_skill = ValheimLegends.ValheimLegends.AbjurationSkill;
            hit.SetAttacker(player);
            Effect(target, "fx_VL_ForwardLightningShock");
            target.Damage(hit);
            if (target != null && !target.IsDead()) target.Stagger(direction);
        }
    }

    private static void Absorb(Character __instance, HitData hit)
    {
        if (__instance is not Player player || player != Player.m_localPlayer || hit == null ||
            player.GetSEMan().GetStatusEffect(ArmorHash) is not PerspexReactiveArmor armor ||
            armor.Charges <= 0 || !LegendsAllyPatch.WillLand(player, hit)) return;
        var damage = hit.m_damage.GetTotalDamage();
        if (damage <= 0f) return;
        var cost = damage * 2f * armor.StaminaModifier *
                   (1f - LevelSystem.Instance.getStaminaReduction() / 100f);
        if (cost <= 0f) return;
        var available = player.GetStamina();
        var covered = Mathf.Clamp01(available / cost);
        player.UseStamina(Mathf.Min(available, cost));
        hit.ApplyModifier(1f - covered);
        armor.Absorbed += damage * covered;
        if (!hit.m_ranged && hit.GetAttacker() is Character attacker)
        {
            attacker.Stagger(-hit.m_dir);
            Effect(attacker, "fx_VL_ForwardLightningShock");
            Effect(attacker, "fx_VL_ParticleLightSuction");
        }
        player.RaiseSkill(ValheimLegends.ValheimLegends.AbjurationSkill,
            VL_Utility.GetWarpSkillGain * 0.25f);
        armor.Charges = covered >= 1f ? armor.Charges - 1 : 0;
        Effect(player, "fx_VL_ParticleLightburst");
        if (armor.Charges > 0) return;
        Effect(player, "fx_VL_ParticleLightSuction");
        Effect(player, "fx_VL_Lightburst");
        player.GetSEMan().RemoveStatusEffect(ArmorHash, false);
        var cooldown = player.GetSEMan().GetStatusEffect(CooldownHash);
        if (cooldown != null) cooldown.m_ttl = Mathf.Min(cooldown.m_ttl, Cooldown() * 3f);
        Discharge(player, armor);
    }

    private static void Effect(Character target, string prefabName)
    {
        var prefab = ZNetScene.instance?.GetPrefab(prefabName);
        if (prefab != null) UnityEngine.Object.Instantiate(prefab, target.GetCenterPoint(), Quaternion.identity);
    }
}

internal sealed class PerspexReactiveArmor : StatusEffect
{
    internal int Charges = 3;
    internal int MaxCharges = 3;
    internal float StaminaModifier = 1f;
    internal float Absorbed;
    private float releaseShare = 0.4f;

    internal float ReleaseDamage => Absorbed * releaseShare * VL_GlobalConfigs.g_DamageModifer;

    public PerspexReactiveArmor()
    {
        name = "SE_VL_Reactivearmor";
        m_name = "Reactive Armor";
        m_tooltip = "Absorbs hits using stamina and stores part of their damage. Released or broken, it strikes the nearest enemies with it.";
        m_icon = MageVisuals.Icon("StaffShield");
    }

    public override void Setup(Character character)
    {
        m_startEffects = LegendsShieldBubble.Effects(LegendsShieldBubble.White);
        base.Setup(character);
        var skill = character.GetSkills().GetSkillLevel(ValheimLegends.ValheimLegends.AbjurationSkill);
        MaxCharges = 3 + Mathf.RoundToInt(Mathf.Sqrt(2f * LegendsAttributes.Power(skill, Parameter.Body)));
        Charges = MaxCharges;
        StaminaModifier = 1f - LegendsAttributes.Power(skill, Parameter.Agility) / 300f;
        releaseShare = 0.4f + 0.6f * LegendsAttributes.Share(skill, Parameter.Body);
    }

    // Charges left and the damage a release would deal now.
    public override string GetIconText() => $"{Charges} | {Mathf.RoundToInt(ReleaseDamage)}";

    public override void UpdateStatusEffect(float dt)
    {
        if (m_icon == null) m_icon = MageVisuals.Icon("StaffShield");
        if (LegendsShieldBubble.Lost(m_startEffectInstances, m_character)) TriggerStartEffects();
        m_ttl = Charges;
        m_time = 0f;
        base.UpdateStatusEffect(dt);
    }

    public override bool CanAdd(Character character) => character is Player &&
        ValheimLegends.ValheimLegends.vl_player?.vl_class == ValheimLegends.ValheimLegends.PlayerClass.Metavoker;

    public override bool IsDone() => Charges <= 0 ||
        ValheimLegends.ValheimLegends.vl_player?.vl_class != ValheimLegends.ValheimLegends.PlayerClass.Metavoker;
}

internal sealed class PerspexReactiveCooldown : StatusEffect
{
    public PerspexReactiveCooldown()
    {
        name = "SE_VL_CDReactivearmor";
        m_name = "Reactive Armor Cooldown";
        m_tooltip = "Reactive Armor is recovering.";
        m_icon = MageVisuals.Icon("StaffShield");
    }

    public override void UpdateStatusEffect(float dt)
    {
        if (m_icon == null) m_icon = MageVisuals.Icon("StaffShield");
        base.UpdateStatusEffect(dt);
    }
}
