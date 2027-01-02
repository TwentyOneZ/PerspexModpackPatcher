using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace PerspexModpackPatcher;

// Colors the transmuted items purple, like the transmuted books: icon, item on the ground, on stands, in the hands, on
// the back and on the body. Which slots of a player or armor stand are transmuted is one number in its network data,
// with a bit for each VisSlot, so everyone with this patcher sees it.
internal static class TransmutationVisuals
{
    private const string ZdoSlots = "Perspex_TransmutedSlots";
    private const string ZdoStand = "Perspex_TransmutedStand";
    private const int QuiverBit = 1 << 20;
    private static readonly Color Tint = new(0.85f, 0.4f, 2.2f, 1f); // the one of the books' materials
    private static readonly int Slots = ZdoSlots.GetStableHashCode();
    private static readonly int Stand = ZdoStand.GetStableHashCode();
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int ChestTexture = Shader.PropertyToID("_ChestTex");
    private static readonly int LegsTexture = Shader.PropertyToID("_LegsTex");

    private sealed class SlotView
    {
        internal int Bit;
        internal FieldInfo Instance, Hash;
        internal int Texture; // painted on the body, 0 if none
    }

    private sealed class Seen
    {
        internal int Local, Shown;
        internal readonly Dictionary<int, object> Colored = new();
    }

    private static readonly List<SlotView> Views = new();
    private static readonly ConditionalWeakTable<VisEquipment, Seen> Characters = new();
    private static readonly Dictionary<Sprite, Sprite> Sprites = new();
    private static readonly Dictionary<Texture, Texture2D> Textures = new();
    private static readonly Dictionary<Material, Material> Materials = new();
    private static readonly ConditionalWeakTable<GameObject, object> ColoredStands = new();

    private static AccessTools.FieldRef<VisEquipment, ZNetView> view;
    private static AccessTools.FieldRef<VisEquipment, SkinnedMeshRenderer> body;
    private static readonly Dictionary<string, AccessTools.FieldRef<Humanoid, ItemDrop.ItemData>> worn = new();
    private static MethodInfo equippedQuiver;
    private static FieldInfo quiverInstance;
    private static bool headless;

    internal static void Install(Harmony harmony)
    {
        headless = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
        view = AccessTools.FieldRefAccess<VisEquipment, ZNetView>("m_nview");
        body = AccessTools.FieldRefAccess<VisEquipment, SkinnedMeshRenderer>("m_bodyModel");
        foreach (var field in new[] { "m_leftItem", "m_rightItem", "m_hiddenLeftItem", "m_hiddenRightItem", "m_chestItem", "m_legItem", "m_helmetItem", "m_shoulderItem" })
            worn[field] = AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>(field);
        View(VisSlot.HandLeft, "m_leftItemInstance", "m_currentLeftItemHash");
        View(VisSlot.HandRight, "m_rightItemInstance", "m_currentRightItemHash");
        View(VisSlot.BackLeft, "m_leftBackItemInstance", "m_currentLeftBackItemHash");
        View(VisSlot.BackRight, "m_rightBackItemInstance", "m_currentRightBackItemHash");
        View(VisSlot.Chest, "m_chestItemInstances", "m_currentChestItemHash", ChestTexture);
        View(VisSlot.Legs, "m_legItemInstances", "m_currentLegItemHash", LegsTexture);
        View(VisSlot.Helmet, "m_helmetItemInstance", "m_currentHelmetItemHash");
        View(VisSlot.Shoulder, "m_shoulderItemInstances", "m_currentShoulderItemHash");

        HarmonyMethod Early(string name) => new(typeof(TransmutationVisuals), name) { priority = Priority.First };
        HarmonyMethod Late(string name) => new(typeof(TransmutationVisuals), name) { priority = Priority.Last };
        harmony.Patch(AccessTools.Method(typeof(Humanoid), "SetupVisEquipment"), postfix: Late(nameof(AfterSetup)));
        harmony.Patch(AccessTools.Method(typeof(ArmorStand), "UpdateAttach"),
            prefix: Early(nameof(BeforeArmorStand)), postfix: Late(nameof(AfterArmorStand)));
        harmony.Patch(AccessTools.Method(typeof(ItemStand), "UpdateAttach"),
            prefix: Early(nameof(BeforeItemStand)), postfix: Late(nameof(AfterItemStand)));
        // Quivers are worn in slots of Bows Before Hoes.
        equippedQuiver = AccessTools.Method(FindType("BowsBeforeHoes", "Functions"), "GetEquippedQuiver");
        if (headless) return;

        harmony.Patch(AccessTools.Method(typeof(VisEquipment), "UpdateEquipmentVisuals"),
            prefix: Early(nameof(BeforeVisuals)), postfix: Late(nameof(AfterVisuals)));
        harmony.Patch(AccessTools.Method(typeof(ItemDrop), "Start"), postfix: Late(nameof(AfterItemStart)));
        harmony.Patch(AccessTools.Method(typeof(ItemStand), "UpdateVisual"), postfix: Late(nameof(AfterStandVisual)));
        var quiver = FindType("BowsBeforeHoes", "QuiverVisual");
        quiverInstance = quiver == null ? null : AccessTools.Field(quiver, "m_instance");
        var update = quiver == null ? null : AccessTools.Method(quiver, "UpdateQuiverVisual");
        if (quiverInstance != null && update != null) harmony.Patch(update, postfix: Late(nameof(AfterQuiver)));
    }

    private static Type FindType(string assembly, string name)
    {
        foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies())
            if (loaded.GetName().Name == assembly)
                foreach (var type in AccessTools.GetTypesFromAssembly(loaded))
                    if (type.Name == name) return type;
        return null;
    }

    private static void View(VisSlot slot, string instance, string hash, int texture = 0)
    {
        var found = new SlotView
        {
            Bit = 1 << (int)slot, Texture = texture,
            Instance = AccessTools.Field(typeof(VisEquipment), instance), Hash = AccessTools.Field(typeof(VisEquipment), hash)
        };
        if (found.Instance == null || found.Hash == null) throw new MissingFieldException("VisEquipment", instance);
        Views.Add(found);
    }

    // --- Who wears what ---

    private static void AfterSetup(Humanoid __instance, VisEquipment visEq, bool isRagdoll)
    {
        if (__instance is not Player || !visEq) return;
        int Bit(VisSlot slot, string field) =>
            TransmutationPatch.IsMarked(worn[field](__instance)) ? 1 << (int)slot : 0;
        var slots = Bit(VisSlot.Chest, "m_chestItem") | Bit(VisSlot.Legs, "m_legItem") |
            Bit(VisSlot.Helmet, "m_helmetItem") | Bit(VisSlot.Shoulder, "m_shoulderItem");
        if (!isRagdoll)
        {
            slots |= Bit(VisSlot.HandLeft, "m_leftItem") | Bit(VisSlot.HandRight, "m_rightItem") |
                Bit(VisSlot.BackLeft, "m_hiddenLeftItem") | Bit(VisSlot.BackRight, "m_hiddenRightItem");
            if (equippedQuiver != null && TransmutationPatch.IsMarked(equippedQuiver.Invoke(null, new object[] { __instance }) as ItemDrop.ItemData))
                slots |= QuiverBit;
        }
        Characters.GetOrCreateValue(visEq).Local = slots;
        Store(view(visEq), Slots, slots);
    }

    private static void Store(ZNetView network, int key, int value)
    {
        var data = network ? network.GetZDO() : null;
        if (data != null && network.IsOwner() && data.GetInt(key) != value) data.Set(key, value);
    }

    private static int SlotsOf(VisEquipment character, Seen seen)
    {
        var network = view(character);
        var data = network ? network.GetZDO() : null;
        return data?.GetInt(Slots) ?? seen.Local; // the character of the main menu has no network data
    }

    private static void BeforeArmorStand(ItemDrop.ItemData ___m_queuedItem, int ___m_queuedSlot, out (ItemDrop.ItemData Item, int Slot) __state) =>
        __state = (___m_queuedItem, ___m_queuedSlot);

    private static void AfterArmorStand(ArmorStand __instance, ZNetView ___m_nview, VisEquipment ___m_visEquipment,
        (ItemDrop.ItemData Item, int Slot) __state)
    {
        if (!WasPlaced(__state.Item) || !___m_visEquipment) return;
        var bit = 1 << (int)__instance.m_slots[__state.Slot].m_slot;
        var network = view(___m_visEquipment) ? view(___m_visEquipment) : ___m_nview;
        var data = network ? network.GetZDO() : null;
        if (data == null) return;
        var slots = data.GetInt(Slots);
        Store(network, Slots, TransmutationPatch.IsMarked(__state.Item) ? slots | bit : slots & ~bit);
    }

    private static void BeforeItemStand(ItemDrop.ItemData ___m_queuedItem, out ItemDrop.ItemData __state) => __state = ___m_queuedItem;

    private static void AfterItemStand(ZNetView ___m_nview, ItemDrop.ItemData __state)
    {
        if (WasPlaced(__state)) Store(___m_nview, Stand, TransmutationPatch.IsMarked(__state) ? 1 : 0);
    }

    private static bool WasPlaced(ItemDrop.ItemData item) =>
        item != null && Player.m_localPlayer && !Player.m_localPlayer.GetInventory().ContainsItem(item);

    // --- Colors ---

    private static void BeforeVisuals(VisEquipment __instance)
    {
        if (!__instance.m_isPlayer) return;
        var seen = Characters.GetOrCreateValue(__instance);
        var slots = SlotsOf(__instance, seen);
        var different = slots ^ seen.Shown;
        if (different == 0) return;
        // The game builds these slots again, in their original color.
        foreach (var slot in Views)
            if ((different & slot.Bit) != 0) slot.Hash.SetValue(__instance, -1);
        seen.Shown = slots;
    }

    private static void AfterVisuals(VisEquipment __instance)
    {
        if (!__instance.m_isPlayer || !Characters.TryGetValue(__instance, out var seen) || seen.Shown == 0) return;
        foreach (var slot in Views)
        {
            if ((seen.Shown & slot.Bit) == 0) continue;
            var shown = slot.Instance.GetValue(__instance);
            if (shown == null || seen.Colored.TryGetValue(slot.Bit, out var colored) && ReferenceEquals(colored, shown)) continue;
            seen.Colored[slot.Bit] = shown;
            if (shown is GameObject single) Color(single);
            else if (shown is List<GameObject> several) foreach (var part in several) Color(part);
            if (slot.Texture != 0) ColorBody(body(__instance), slot.Texture);
        }
    }

    private static void AfterQuiver(Component __instance)
    {
        var character = __instance.GetComponent<VisEquipment>();
        if (!character || !Characters.TryGetValue(character, out var seen) || (seen.Shown & QuiverBit) == 0) return;
        if (quiverInstance.GetValue(__instance) is not GameObject shown || !shown) return;
        if (seen.Colored.TryGetValue(QuiverBit, out var colored) && ReferenceEquals(colored, shown)) return;
        seen.Colored[QuiverBit] = shown;
        Color(shown);
    }

    private static void AfterItemStart(ItemDrop __instance)
    {
        if (!TransmutationPatch.IsMarked(__instance.m_itemData)) return;
        TransmutationPatch.Apply(__instance.m_itemData);
        Color(__instance.gameObject);
    }

    private static void AfterStandVisual(ZNetView ___m_nview, GameObject ___m_visualItem)
    {
        if (!___m_visualItem || !___m_nview || ___m_nview.GetZDO()?.GetInt(Stand) != 1 ||
            ColoredStands.TryGetValue(___m_visualItem, out _)) return;
        ColoredStands.Add(___m_visualItem, null);
        Color(___m_visualItem);
    }

    private static void Color(GameObject shown)
    {
        if (!shown) return;
        foreach (var renderer in shown.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer is not MeshRenderer and not SkinnedMeshRenderer) continue;
            var materials = renderer.sharedMaterials;
            for (var i = 0; i < materials.Length; i++) materials[i] = Colored(materials[i]);
            renderer.sharedMaterials = materials;
        }
    }

    private static Material Colored(Material material)
    {
        if (!material || !material.HasProperty(ColorId)) return material;
        if (Materials.TryGetValue(material, out var colored) && colored) return colored;
        colored = new Material(material);
        var color = material.GetColor(ColorId);
        colored.SetColor(ColorId, new Color(color.r * Tint.r, color.g * Tint.g, color.b * Tint.b, color.a));
        // A variant of a shield has a material of its own for each copy: not worth keeping.
        if (!material.name.EndsWith("(Instance)", StringComparison.Ordinal)) Materials[material] = colored;
        return colored;
    }

    private static void ColorBody(SkinnedMeshRenderer model, int property)
    {
        if (!model || !model.material.HasProperty(property)) return;
        var painted = model.material.GetTexture(property);
        if (!painted) return;
        if (!Textures.TryGetValue(painted, out var colored) || !colored)
            Textures[painted] = colored = Copy(painted, new Rect(0f, 0f, 1f, 1f), painted.width, painted.height, true);
        model.material.SetTexture(property, colored);
    }

    internal static Sprite[] Icons(Sprite[] icons) => icons == null ? null : Array.ConvertAll(icons, Icon);

    internal static Sprite Icon(Sprite icon)
    {
        if (headless || !icon || !icon.texture) return icon;
        if (Sprites.TryGetValue(icon, out var colored) && colored) return colored;
        try
        {
            var area = icon.textureRect;
            var texture = Copy(icon.texture, new Rect(area.x / icon.texture.width, area.y / icon.texture.height,
                area.width / icon.texture.width, area.height / icon.texture.height), (int)area.width, (int)area.height, false);
            colored = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), icon.pixelsPerUnit);
            colored.name = icon.name;
            Sprites[colored] = colored; // already purple
        }
        catch (Exception error)
        {
            Debug.LogWarning("[Perspex] Could not color the icon " + icon.name + ": " + error.Message);
            colored = icon;
        }
        return Sprites[icon] = colored;
    }

    // The game's textures cannot be read directly, only drawn.
    private static Texture2D Copy(Texture source, Rect area, int width, int height, bool mipmaps)
    {
        var target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var previous = RenderTexture.active;
        try
        {
            Graphics.Blit(source, target, area.size, area.position);
            RenderTexture.active = target;
            var copy = new Texture2D(width, height, TextureFormat.RGBA32, mipmaps)
                { name = source.name + "_Transmuted", wrapMode = source.wrapMode, filterMode = source.filterMode };
            copy.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
            var pixels = copy.GetPixels32();
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i].r = (byte)(pixels[i].r * Tint.r);
                pixels[i].g = (byte)(pixels[i].g * Tint.g);
                pixels[i].b = (byte)Math.Min(255f, pixels[i].b * Tint.b);
            }
            copy.SetPixels32(pixels);
            copy.Apply(mipmaps, true);
            return copy;
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
        }
    }
}
