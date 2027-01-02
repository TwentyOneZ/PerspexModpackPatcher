using System;
using EpicMMOSystem;
using HarmonyLib;
using UnityEngine;
using ValheimLegends;

namespace PerspexModpackPatcher;

internal static class LegendsFenringPatch
{
    internal const string FormName = "SE_VL_DruidFenringForm";
    private const string CooldownName = "SE_VL_Shapeshift_CD";
    private static readonly int FormHash = FormName.GetStableHashCode();
    private static readonly int CooldownHash = CooldownName.GetStableHashCode();
    private static readonly int[] AbilityCooldowns =
    {
        "SE_VL_Ability1_CD".GetStableHashCode(), "SE_VL_Ability2_CD".GetStableHashCode(),
        "SE_VL_Ability3_CD".GetStableHashCode()
    };
    private static readonly float[,] readyAt = new float[2, 3]; // [0 = Druid, 1 = Fenring, slot]
    private static Player cooldownOwner;
    private static bool canDoubleJump = true;

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(ObjectDB), "Awake"),
            postfix: new HarmonyMethod(typeof(LegendsFenringPatch), nameof(Register)));
        var copy = AccessTools.Method(typeof(ObjectDB), "CopyOtherDB");
        if (copy != null) harmony.Patch(copy, postfix: new HarmonyMethod(typeof(LegendsFenringPatch), nameof(Register)));
        if (ObjectDB.instance != null) Register(ObjectDB.instance);
        harmony.Patch(AccessTools.Method(typeof(Class_Druid), "Process_Input"),
            prefix: new HarmonyMethod(typeof(LegendsFenringPatch), nameof(Input)) { priority = Priority.First });
        var update = AccessTools.Method(typeof(ValheimLegends.ValheimLegends)
            .GetNestedType("AbilityInput_Postfix", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic), "Postfix");
        if (update == null) throw new MissingMethodException("Dekas 0.7.10 ability update missing");
        harmony.Patch(update, postfix: new HarmonyMethod(typeof(LegendsFenringPatch), nameof(FinishDash)));
        harmony.Patch(AccessTools.Method(typeof(Character), nameof(Character.Damage), new[] { typeof(HitData) }),
            prefix: new HarmonyMethod(typeof(LegendsFenringPatch), nameof(UnarmedDamage)));
        harmony.Patch(AccessTools.Method(typeof(ItemDrop.ItemData), "GetBaseBlockPower", new[] { typeof(int) }),
            postfix: new HarmonyMethod(typeof(LegendsFenringPatch), nameof(UnarmedBlock)));
        harmony.Patch(AccessTools.Method(typeof(ValheimLegends.ValheimLegends), "NameCooldowns"),
            postfix: new HarmonyMethod(typeof(LegendsFenringPatch), nameof(NameAbilities)));
    }

    private static void Register(ObjectDB __instance)
    {
        if (__instance.m_StatusEffects == null) return;
        if (!__instance.m_StatusEffects.Exists(effect => effect != null && effect.name == FormName))
            __instance.m_StatusEffects.Add(ScriptableObject.CreateInstance<PerspexFenringForm>());
        if (!__instance.m_StatusEffects.Exists(effect => effect != null && effect.name == CooldownName))
            __instance.m_StatusEffects.Add(ScriptableObject.CreateInstance<PerspexShapeshiftCooldown>());
    }

    private static bool Input(Player player)
    {
        if (player != Player.m_localPlayer || ValheimLegends.ValheimLegends.vl_player?.vl_class !=
            ValheimLegends.ValheimLegends.PlayerClass.Druid) return true;
        var effects = player.GetSEMan();
        var transformed = effects.HaveStatusEffect(FormHash);
        if (!transformed && !(player.IsBlocking() && VL_Utility.Ability2_Input_Down)) return true;
        if (!transformed)
        {
            ChangeForm(player);
            return false;
        }
        if (player.IsOnGround()) canDoubleJump = true;
        if (ZInput.GetButtonDown("Jump") && !player.IsOnGround() && canDoubleJump && !player.IsDead() &&
            !player.InAttack() && !player.IsEncumbered() && !player.InDodge() && !player.IsKnockedBack())
        {
            var body = Traverse.Create(player).Field("m_body").GetValue<Rigidbody>();
            if (body != null)
            {
                var velocity = player.GetVelocity();
                velocity.y = 0f;
                body.linearVelocity = velocity * 2f + Vector3.up * 8f;
                canDoubleJump = false;
                var animation = Traverse.Create(player).Field("m_zanim").GetValue<ZSyncAnimation>();
                animation?.SetTrigger("jump");
            }
        }
        if (VL_Utility.Ability2_Input_Down && player.IsBlocking()) ChangeForm(player);
        else if (VL_Utility.Ability1_Input_Down) Class_Ranger.Process_Input(player);
        else if (VL_Utility.Ability2_Input_Down) Class_Valkyrie.Process_Input(player);
        else if (VL_Utility.Ability3_Input_Down) Class_Berserker.Process_Input(player, ref unusedAltitude);
        return false;
    }

    private static float unusedAltitude;

    private static void FinishDash(Player __0, ref float __1, ref Rigidbody __2)
    {
        if (__0 != Player.m_localPlayer || __0.GetSEMan() == null || !__0.GetSEMan().HaveStatusEffect(FormHash) ||
            !ValheimLegends.ValheimLegends.isChargingDash || ValheimLegends.ValheimLegends.dashCounter < 12) return;
        ValheimLegends.ValheimLegends.isChargingDash = false;
        Class_Berserker.Execute_Dash(__0, ref __1, ref __2);
    }

    private static void UnarmedDamage(HitData hit)
    {
        if (hit == null || hit.m_damage.m_blunt <= 0f || hit.GetAttacker() is not Player player ||
            player != Player.m_localPlayer || !player.GetSEMan().HaveStatusEffect(FormHash)) return;
        var weapon = player.GetCurrentWeapon();
        if (weapon?.m_shared?.m_name != "Unarmed" || player.GetInventory().ContainsItem(weapon)) return;
        var level = LevelSystem.Instance;
        var unarmed = player.GetSkills().GetSkillLevel(Skills.SkillType.Unarmed);
        var discipline = player.GetSkills().GetSkillLevel(ValheimLegends.ValheimLegends.DisciplineSkill);
        var baseDamage = (4f + 0.9f * level.getLevel()) *
            (0.75f + 0.005f * Mathf.Clamp(unarmed, 0f, 100f)) *
            (0.75f + 0.005f * Mathf.Clamp(discipline, 0f, 100f)) *
            (1f + level.getAddPhysicDamage() / 100f);
        hit.m_damage = new HitData.DamageTypes { m_blunt = baseDamage * 0.4f, m_slash = baseDamage * 0.4f };
        player.RaiseSkill(ValheimLegends.ValheimLegends.DisciplineSkill,
            0.001f * VL_GlobalConfigs.g_SkillGainModifer * (1f + level.getAddMagicDamage() / 16f));
    }

    private static void UnarmedBlock(ItemDrop.ItemData __instance, ref float __result)
    {
        var player = Player.m_localPlayer;
        if (player == null || __instance?.m_shared?.m_name != "Unarmed" ||
            ValheimLegends.ValheimLegends.vl_player?.vl_class != ValheimLegends.ValheimLegends.PlayerClass.Druid ||
            !player.GetSEMan().HaveStatusEffect(FormHash)) return;
        var level = LevelSystem.Instance;
        var skill = player.GetSkills().GetSkillLevel(ValheimLegends.ValheimLegends.DisciplineSkill);
        __result += skill * (1f + Mathf.Clamp(level.getAddPhysicDamage() / 40f +
                                            level.getAddAttackSpeed() / 40f, 0f, 0.5f)) *
                    VL_GlobalConfigs.c_monkBonusBlock * 0.25f;
    }

    private static void NameAbilities()
    {
        if (Player.m_localPlayer?.GetSEMan()?.HaveStatusEffect(FormHash) != true) return;
        ValheimLegends.ValheimLegends.Ability1_Name = "Shadow";
        ValheimLegends.ValheimLegends.Ability2_Name = "Stagger";
        ValheimLegends.ValheimLegends.Ability3_Name = "Dash";
    }

    // Both forms share Legends' three ability slots. Each form keeps its own cooldowns, which go on while it is away.
    // Called after NameCooldowns, because a cooldown takes the ability's name when it is created.
    private static void SwapCooldowns(Player player, int leaving)
    {
        if (cooldownOwner != player)
        {
            cooldownOwner = player;
            Array.Clear(readyAt, 0, readyAt.Length);
        }
        var effects = player.GetSEMan();
        for (var slot = 0; slot < 3; slot++)
        {
            var hash = AbilityCooldowns[slot];
            readyAt[leaving, slot] = 0f;
            if (effects.GetStatusEffect(hash) is { } active)
            {
                readyAt[leaving, slot] = Time.time + active.GetRemaningTime();
                effects.RemoveStatusEffect(hash, true);
            }
            var remaining = readyAt[1 - leaving, slot] - Time.time;
            if (remaining <= 0f) continue;
            StatusEffect cooldown = slot switch
            {
                0 => ScriptableObject.CreateInstance<SE_Ability1_CD>(),
                1 => ScriptableObject.CreateInstance<SE_Ability2_CD>(),
                _ => ScriptableObject.CreateInstance<SE_Ability3_CD>()
            };
            cooldown.m_ttl = remaining;
            effects.AddStatusEffect(cooldown);
        }
    }

    // The form lasts until the player leaves it. Its cooldown starts on leaving.
    private static void ChangeForm(Player player)
    {
        if (ObjectDB.instance != null) Register(ObjectDB.instance);
        var effects = player.GetSEMan();
        var transformed = effects.HaveStatusEffect(FormHash);
        if (transformed)
        {
            effects.RemoveStatusEffect(FormHash, false);
            ValheimLegends.ValheimLegends.isChargingDash = false;
            canDoubleJump = true;
            var cooldown = ScriptableObject.CreateInstance<PerspexShapeshiftCooldown>();
            cooldown.m_ttl = 10f * VL_GlobalConfigs.g_CooldownModifer *
                             LegendsEconomyPatch.Reduction(LevelSystem.Instance.getParameter(Parameter.Intellect));
            effects.AddStatusEffect(cooldown);
        }
        else
        {
            if (effects.HaveStatusEffect(CooldownHash))
            {
                player.Message(MessageHud.MessageType.TopLeft, "Can't shapeshift again yet.");
                return;
            }
            var cost = VL_Utility.GetDefenderCost;
            if (player.GetStamina() < cost)
            {
                player.Message(MessageHud.MessageType.TopLeft, $"Not enough stamina: ({player.GetStamina():0.#}/{cost:0.#})");
                return;
            }
            player.UseStamina(cost);
            effects.AddStatusEffect(ScriptableObject.CreateInstance<PerspexFenringForm>());
        }
        ValheimLegends.ValheimLegends.NameCooldowns();
        SwapCooldowns(player, transformed ? 1 : 0);
        var icons = ValheimLegends.ValheimLegends.abilitiesStatus;
        if (icons != null)
        {
            foreach (var icon in icons)
                if (icon != null) UnityEngine.Object.Destroy(icon.gameObject);
            icons.Clear();
        }
        ValheimLegends.ValheimLegends.shouldUseGuardianPower = false;
        var animation = Traverse.Create(player).Field("m_zanim").GetValue<ZSyncAnimation>();
        animation?.SetTrigger("gpower");
        var prefab = ZNetScene.instance?.GetPrefab("vfx_odin_despawn");
        if (prefab != null) UnityEngine.Object.Instantiate(prefab, player.transform.position, Quaternion.identity);
        prefab = ZNetScene.instance?.GetPrefab("sfx_wraith_death");
        if (prefab != null) UnityEngine.Object.Instantiate(prefab, player.transform.position, Quaternion.identity);
    }
}

internal sealed class PerspexShapeshiftCooldown : StatusEffect
{
    public PerspexShapeshiftCooldown()
    {
        name = "SE_VL_Shapeshift_CD";
        m_name = "Shapeshift Cooldown";
        var item = ZNetScene.instance?.GetPrefab("TrophyFenring")?.GetComponent<ItemDrop>();
        if (item != null) m_icon = item.m_itemData.GetIcon();
    }
}

internal sealed class PerspexFenringForm : StatusEffect
{
    private static readonly int Helmet = "HelmetCultist".GetStableHashCode();
    private static readonly int Chest = "ArmorCultistChest".GetStableHashCode();
    private static readonly int Legs = "ArmorCultistLegs".GetStableHashCode();
    private static readonly int Shoulder = "CapeCultist".GetStableHashCode();
    private static readonly AccessTools.FieldRef<Player, float> EitrRegenTimer =
        AccessTools.FieldRefAccess<Player, float>("m_eitrRegenTimer");
    private float healTimer;
    private float visualTimer;
    private bool visualApplied;

    public PerspexFenringForm()
    {
        name = LegendsFenringPatch.FormName;
        m_name = "Shapeshift: Fenring";
        m_tooltip = "Increased movement, health and stamina regeneration. Reduced fall damage. Eitr does not regenerate.";
        var item = ZNetScene.instance?.GetPrefab("TrophyFenring")?.GetComponent<ItemDrop>();
        if (item != null) m_icon = item.m_itemData.GetIcon();
    }

    public override void Setup(Character character)
    {
        base.Setup(character);
        if (m_icon == null)
        {
            var item = ZNetScene.instance?.GetPrefab("TrophyFenring")?.GetComponent<ItemDrop>();
            if (item != null) m_icon = item.m_itemData.GetIcon();
        }
        ApplyVisual();
    }

    public override void UpdateStatusEffect(float dt)
    {
        if (m_character is not Player player) return;
        var level = LevelSystem.Instance;
        var skill = player.GetSkills().GetSkillLevel(ValheimLegends.ValheimLegends.AlterationSkill);
        var power = skill * (1f + Mathf.Clamp(level.getAddCriticalChance() / 40f + level.getAddMagicDamage() / 80f, 0f, 0.5f));
        healTimer -= dt;
        if (healTimer <= 0f)
        {
            healTimer = 5f;
            var strength = 3f + 0.3f * (level.getLevel() * 5f / 6f * (1f + power / 150f));
            player.Heal(strength * (1f - player.GetHealthPercentage()));
            player.AddStamina(strength * (1f - player.GetStaminaPercentage()));
        }
        // Eitr does not come back in this form. A zero in ModifyEitrRegen is not enough: armor and Intellect are added later.
        EitrRegenTimer(player) = player.m_eitrRegenDelay;
        visualTimer -= dt;
        if (visualTimer <= 0f) { visualTimer = 0.2f; ApplyVisual(); }
        base.UpdateStatusEffect(dt);
    }

    public override void ModifySpeed(float baseSpeed, ref float speed, Character character, Vector3 dir)
    {
        speed *= 1.1f;
        base.ModifySpeed(baseSpeed, ref speed, character, dir);
    }

    public override bool CanAdd(Character character) => character is Player &&
        ValheimLegends.ValheimLegends.vl_player?.vl_class == ValheimLegends.ValheimLegends.PlayerClass.Druid;

    public override bool IsDone() => base.IsDone() || ValheimLegends.ValheimLegends.vl_player?.vl_class !=
        ValheimLegends.ValheimLegends.PlayerClass.Druid;

    public override void Stop()
    {
        RestoreVisual();
        base.Stop();
    }

    public override void OnDestroy()
    {
        RestoreVisual();
        base.OnDestroy();
    }

    private void RestoreVisual()
    {
        if (!visualApplied || m_character is not Player player) return;
        visualApplied = false;
        var equipment = player.GetComponent<VisEquipment>();
        if (equipment == null || player.GetComponent<ZNetView>()?.IsOwner() != true) return;

        var item = AccessTools.Field(typeof(Humanoid), "m_rightItem")?.GetValue(player) as ItemDrop.ItemData
                   ?? AccessTools.Field(typeof(Humanoid), "m_leftItem")?.GetValue(player) as ItemDrop.ItemData
                   ?? player.GetInventory()?.GetAllItems().Find(candidate => candidate?.m_equipped == true);
        if (item != null)
        {
            player.UnequipItem(item, true);
            player.EquipItem(item, true);
        }
        AccessTools.Method(typeof(Humanoid), "SetupVisEquipment", new[] { typeof(VisEquipment), typeof(bool) })
            ?.Invoke(player, new object[] { equipment, false });
    }

    private void ApplyVisual()
    {
        if (m_character is not Player player || player.GetComponent<ZNetView>()?.IsOwner() != true) return;
        var equipment = player.GetComponent<VisEquipment>();
        if (equipment == null) return;
        equipment.SetHelmetItem(Helmet);
        equipment.SetChestItem(Chest);
        equipment.SetLegItem(Legs);
        equipment.SetShoulderItem(Shoulder, 0, 1);
        visualApplied = true;
    }
}
