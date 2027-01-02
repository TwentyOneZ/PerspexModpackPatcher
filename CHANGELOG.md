# Changelog

## 0.2.56 — 2027-01-02

- Item levels (`ItemLevelPatch.cs`): the last level of an item made or upgraded at a workbench, forge, black forge or galdr table is now the highest one that station allows with every extension and the two levels of Blacksmithing: station + 2 - station level of the recipe + 1. Extensions are counted from the build menus. The limits some mods put on the station level of their items no longer apply. The elemental wands and items of other stations keep their last level. The four extensions that the Magic Crystal Table mod adds to the black forge and the galdr table can no longer be built, so those stations stop at 6 and 5.
- Backpacks and quivers (`GearSlotsPatch.cs`): slots and carry weight now come from tables by level and replace `Backpack Size` and `Carry Bonus` of AdventureBackpacks for its eight backpacks. Sizes that do not fill a rectangle hide the cells past the last slot (`BackpackSlots.cs`). Backpacks with more items than slots keep them in extra cells that only give items out; the mod would drop them, and the game would delete those in removed columns when loading.
- Repair (`RepairPatch.cs`): the price per point of durability now follows the upgrades. An item upgraded to the damage, armor or block power of a later biome pays the price of that biome times the square root of its gain, so it always costs more per point than an equally strong item of that biome. Capes, leather and other items that gain their whole first value per level only go up to double, at their last level.
- Perforation (`PerforationPatch.cs`, Humite on knives): the bleed is now 4 / 8 / 12% (was 2 / 4 / 6%) of the damage really dealt, with the sneak attack, staggered target, critical hit and resistances. Jewelcrafting measured the hit before all of them. The bleed also counts as damage of the player who caused it. It is still split in four ticks over 2 seconds. The owner of the target applies it, so everyone needs this version.

## 0.2.55 — 2027-01-01

- Transmutation (`TransmutationPatch.cs`): only weapons, shields and armor with a movement penalty can be transmuted, and the penalty is half for everyone: the extra reduction for a wearer who knows Alchemy is gone. Quivers are out, like backpacks, books, jewelry, torches and lanterns. The mark of earlier versions does nothing on an item that no longer qualifies.
- Magic books: the three transmuted versions can no longer be made. Their prefabs stay, so that no saved book is lost, with the name, look, penalties and Intellect requirement of the originals.
- Transmuted items (`TransmutationVisuals.cs`): the purple is now a light tint over the original colors. New setting `Transmutation/ColorStrength`, from 0 (original) to 1 (as before), 0.1 by default. It only changes what that player sees.
- Transmute tab (`TransmutationTab.cs`): the tab no longer shows the name of the upgrade tab, which the game kept writing over ours, and the VNEI tab no longer covers it. Transmuting an item now has a purple effect on the player and the table and a sound, which other players also see and hear.
- Class repairs (`LegendsClassRepairPatch.cs`): with the player's own equipment whole, using the ability again repairs the equipment of the nearest party member within 10 m who needs it. The repair stops after each player, so every member takes a new press. It has the same type limits and cost, paid by the one who repairs. The member's game applies the repair and answers with the points used, so both need this version. Members in combat are skipped. Items put away on the back now count as equipped, and the Duelist can repair a blade with a shield in the other hand.
- Portals (`ExplorationPatch.cs`): players without Exploration can choose a destination again. The rule that keeps the large map for explorers also closed the map that Target Portal opens, which canceled the teleport. The map closes again once they choose or leave the portal.
- Alchemist (`AlchemyDeathPatch.cs`): death no longer takes Alchemy. PotionsPlus took 5% of the level and the progress to the next one, with no setting to change it; the other professions already lost nothing.
- Sail image (`SailUrlPatch.cs`): the key works again. Valheim 1.0 renamed the sail of every ship and VikingSails 1.1.5 no longer found it, so the key did nothing, the hint at the helm was missing and the log got two errors per second for each ship nearby. Sail patterns from Balrond's Shipyard are kept while no image is set.
- Creature drops (`CoinDropPatch.cs`): coins are no longer cut to 100 per drop, so creatures and bosses set to give more now do. Other items keep the limit.
- Repair (`RepairPatch.cs`): the coin cost no longer follows the coins to craft the item. Each point of durability repaired has a price by biome, from 0.075 in the Meadows to 3 in the Deep North; armor, capes and accessories pay a fifth of it. The biome is told by the coins to craft the item, and items crafted without coins are still free. New settings `Repair/CoinsPerDurability`, `ArmorPriceShare` and `PriceMultiplier` replace `CoinMultiplier`.

## 0.2.54 — 2027-01-01

- Alchemist (`TransmutationPatch.cs`, `TransmutationVisuals.cs`, `TransmutationTab.cs`): in a new Transmute tab of the Alchemy Table, an alchemist transmutes any weapon, shield, armor or quiver, at any level. The item keeps its prefab and saved data and gets a mark, so its set, gems, requirements and upgrades are unchanged. It weighs half, has half the movement penalty (up to 75% less for a wearer with Alchemy 100) and is purple for everyone with this version. It takes Alchemy 1 to 70 by material, 4 times the coins to craft the item and two materials of the biome. Every transmutation trains Alchemy, as much as 10 potions. The three magic books keep their own transmuted versions, now made in the same tab instead of the Scribe Table, without the extra copies and experience that PotionsPlus gives at its table.
- Elemental wands (`AlchemistMagicPatch.cs`): making and upgrading them no longer requires or trains Alchemy.
- Transmuted books and items of Odin (`AlchemistMagicPatch.cs`): making one always counts as 10 potions of Alchemy. The 50 potions for the first time of each item and of each upgrade are gone, so upgrades no longer train it.
- Metavoker (`LegendsWarpSignal.cs`): while Warp charges, the crosshair turns light blue, with a short pulse, once the charge reaches the point in sight. It uses the same ray and reach as the release, checked at most 10 times per second and only while charging.
- Shield bubbles (`LegendsShieldBubble.cs`): while one of these is active, the character is inside the bubble of the Staff of Protection: white for Reactive Armor, purple for Eitr Shield, blue for Bulwark and green for Shell, on the Shaman and every player who receives it (not on tamed creatures). Each color is a network prefab, so the other players see it too.
- Druid (`LegendsFenringPatch.cs`): the Fenring form lasts until the player leaves it and no longer consumes Eitr. The 180s cooldown for running out of Eitr is gone; the cooldown is 10s and starts on leaving (it was 30s from entering). Each form keeps its own ability cooldowns, which go on while the other is active. Eitr does not regenerate in the form, now also with regeneration from armor and Intellect, which used to get through.
- Shaman (`LegendsShamanStatusPatch.cs`): Shell also reduces blunt, pierce and slash damage by a quarter of its elemental reduction, 10% to 20%, for everyone who receives it. Like the elemental part, it applies before blocking and armor. It also lowers the stagger received by 15% to 30%, so a block takes more hits to break; the stamina spent on blocking is unchanged.
- Tidy Chests (`TidyChestsPatch.cs`): the Stash button no longer holds back an item only because it lies in a restock slot marked for a different item.

## 0.2.53 — 2027-01-01

- Metavoker (`LegendsReactiveArmorPatch.cs`): Reactive Armor stores 40% to 100% of the damage it absorbs, growing with Abjuration and Endurance. Block + Light again, or losing the last charge, deals all of it as lightning to each of the nearest enemies within 6 m (at most the maximum number of charges) and staggers them. Block + Warp no longer releases it. The status icon shows the charges and the stored damage.
- AutomaticFuel (`AutomaticFuelPatch.cs`): fires, torches and braziers turned OFF with its key are no longer refilled: the key and the refill used different settings.
- VikingSails (`SailUrlPatch.cs`): the hull of a ship no longer asks for the sail's URL. The player who steers sets it with a key (`Ships/SailImageKey`, Page Down), shown when aiming at the helm. For players in the water or outside the ship, aiming at the hull now works as the ladder when it is within reach.
- Repair (`RepairPatch.cs`): the coin cost no longer adds the coins of every upgrade. A full repair costs `CoinMultiplier` (still 0.5) of the coins to craft the item, times the durability at its level divided by the durability at level 1, so each point of durability costs the same at every level. The blacksmith's durability bonus does not raise the price.
- Wards (`ShipAlertPatch.cs`): when a creature hits or destroys a ship inside an active ward, the ward's owner and its permitted players see it on the screen wherever they are, at most once every 30 seconds per ship (the destruction is always shown). ValheimRAFT vehicles count as one ship. Damage is unchanged.
- Rogue and Duelist (`LegendsRogueSnatchPatch.cs`, `LegendsDuelistChallengePatch.cs`): Pickpocket and winning a duel now show flying coins with their sound on the creature, as the duel challenge does. The large version is used when the coins are at least the player's level.
- Tidy Chests (`TidyChestsPatch.cs`): the locked items and slots, the restock slots and the pinned items are now saved with the character and restored when it spawns. They were only in the mod's config file, which each modpack update replaces. A character without saved marks starts with those in the file.
- Preloader (`LegendsCompatibility.cs`): the DynamicLocations fix now also applies when another mod, such as Wire's Acoustics, makes the game load DynamicLocations early. ValheimRAFT used the unpatched copy, which threw AmbiguousMatchException and stopped the character from being saved.

## 0.2.52 — 2027-01-01

- Ammo (`QuiverAmmoRequirementsPatch.cs`): when the ammo in use is replaced, such as arrows by fishing bait, the previous ammo is now unequipped. It used to stay marked as equipped, so it was not moved to the tombstone when the player died.
- Alchemist items (`AlchemistMagicPatch.cs`): making an elemental wand, a transmuted book, Odin's Alchemy Wand, Odin's Dragon Staff or one of Odin's hats now trains Alchemy. The first time a character makes each item, or upgrades it to each level, counts as 50 potions. Making it again counts as 10, and repeating an upgrade gives nothing.
- Astral Gemcutter (`AstralGemcutterPatch.cs`): each gem it cuts, well or badly, now gives its Jewelcrafting experience to the player who added it. Its description no longer promises a chance to skip gem tiers, which it never had.
- AutomaticFuel (`AutomaticFuelPatch.cs`): it no longer puts gems in the Astral Gemcutter. It still adds the coal.
- Eitr Ring and Eitr Necklace (`EitrJewelryPatch.cs`): each now takes 2% movement speed and 5% Eitr regeneration.
- Profession experience (`ProfessionAttributesPatch.cs`): each point of an EpicMMO attribute gives 1% more experience in two professions. Strength: Mining and Blacksmithing. Dexterity: Foraging and Exploration. Intellect: Alchemy and Cooking. Endurance: Lumberjacking and Sailing. Vigour: Farming and Ranching. Specializing: Jewelcrafting and Building. The bonus is added to others, such as the Philosopher's Stone, and is shown in the professions panel and in the attribute tooltips.
- Attribute reset (`AttributeResetPatch.cs`): costs the points returned x the character's reset counter. Each paid reset adds 1 to the counter and each game day removes 1, down to 1. After a paid reset, resetting again is free for 5 minutes or until the character gains experience in a profession. Free resets do not change the counter or the 5 minutes. Messages tell the player when the free period starts and ends and when the price falls.
- Skill floors (`SkillFloorsPatch.cs`): the floor of a skill (the level that death cannot take away) now gains less experience as it rises: rate x (1 - floor / 100)^2. The modpack sets the SkillFloors rate to 0.34, so a character that never died still has a floor of about 46 when the skill reaches 100.

## 0.2.51 — 2026-12-31

- Bosses (`BossArmorPatch.cs`): a boss with two or more armor pieces in its drops always gives one random piece, plus one for each star. The chances in the Drop That config are no longer used for them. Each piece used to be rolled on its own.

## 0.2.50 — 2026-12-31

- LootBox (`LootBoxArmorPatch.cs`): the armor pieces of a box are now a single roll, so a box gives one piece at most. The sum of their chances is the chance of getting one. Each piece used to be rolled on its own. Made for LootBox 1.2.1.

## 0.2.49 — 2026-12-31

- The profession panel is now fully in Brazilian Portuguese: title, summary, buttons, descriptions and tooltips.
- Brazilian Portuguese for Computer Traps: kits, traps, tooltips, messages, the Trap Workbench and its BenchUp tab.
- Brazilian Portuguese for Balrond's Shipyard (items, pieces, crosshair texts and messages) and for the mods' categories in the build menu.
- Build menu (`HammerCategoryPatch.cs`): categories of different mods with the same name are shown as one, and the mods' categories are sorted by name.
- Queen's portal (`QueenPortalPatch.cs`): allows what the Black Marble Portal allows plus black metal, instead of everything. Stone Portal only has an all-or-none setting, so the portal gets the Advanced Portals component.
- Brazilian Portuguese for the Queen's portal and the Lesser and Supreme Translocator Crystals.
- Brazilian Portuguese for the Fisherman Joe mission Joe's Homemade Bait.
- AutomaticFuel (`AutomaticFuelPatch.cs`): torches, fires and shield generators are refueled only by the game that runs them. Requests from far away reached nobody, and Fire's Ghetto Networking kept giving the fuel back at the player's position.
- Sleep (`NightVetoPatch.cs`, `NightCountdown.cs`): once enough players are in bed, everyone sees a 10 second countdown before the night is skipped. Holding Backspace for half a second (`Sleep/StopNightKey`), or typing `/noite` in the chat, stops it for 30 seconds, up to 3 times per player each night. No window opens. The night is skipped at once when everyone who is not AFK is in bed.
- Group invitations and Translocation requests (`KeyPrompts.cs`, `GroupInvitePatch.cs`): shown as a text instead of a window, for 30 seconds. Hold Home to accept or Backspace to decline (`Requests/AcceptKey`, `Requests/DeclineKey`). Translocation used to wait 15 seconds. During the night countdown, Backspace only answers the countdown.
- The night countdown and these requests are drawn in the upper middle of the screen by `ScreenText.cs`, because WiresNotificationOverhaul moves the game's center messages to the corner.

## 0.2.48 — 2026-12-31

- Valkyrie: Shield Release hit twice every enemy standing where its two areas overlap, about 3m to 4.5m ahead. Each enemy is now hit once. Its coefficient goes from 0.5 to 0.35 per charge.
- Mage: Elemental Mastery's bonus (25% of the weapon's elemental damage) is now multiplied by the spell's own coefficient, up to 1: Fireball 0.8, Meteor 1, Ice Shard 0.4, Frost Nova 0.45, Blizzard 0.2. It was the same for every spell, so it was worth more than the Ice Shard and Blizzard hits it was added to.
- Metavoker: Translocation costs 420s of Rested, minus up to 30% from Intellect and 30% from Evocation (168s with both at 100). It was 600s, down to 300s with Intellect.
- Brazilian Portuguese for three new loading tips.

## 0.2.47 — 2026-12-31

- Class repairs (Berserker, Duelist, Enchanter, Ranger and Valkyrie): repairing no longer uses the third ability's cooldown, and that cooldown no longer blocks it. It costs Rested time and stamina: each second of Rested plus 3 stamina restores 0.5 durability, up to 2.5 at class skill 100, always in whole points. Dexterity lowers the stamina cost by up to 30%.
- One press while sitting starts the repair, and it goes on by itself each time the stamina bar fills, until the item is whole, Rested ends, the player stands up, changes the item or presses again.
- Repairing needs 15 seconds without dealing or taking damage and no enemy noticing or targeting the player.
- Resting by a fire renews Rested all the time, which would make the repair free, so the resting timer is held at zero while repairing. Class skill experience is now one gain for each minute of Rested spent.
- Metavoker: Translocation has no cooldown. A successful one costs 600s of Rested, down to 300s with Intellect, and the same stamina. Without enough Rested, one Thunderstone pays instead.
- Druid, Priest and Shaman (`LegendsResurrectionPatch.cs`): without the items the Resurrection mod asks for, they can resurrect with Rested time: 420s, minus up to 30% from Intellect and 30% from Alteration (168s with both at 100). The vial is always used first. The mod's group, distance, cast time and interruption rules still apply. The body's hover text shows the cost.
- Druid: Alteration now shortens the Spirit Binding Vial cooldown, as it does for Priest and Shaman.
- Everything paid with Rested (`RestedCost.cs`) restarts the 20s of rest by a fire, which would otherwise renew the effect at once.
- Two main attributes for each class except the Druid, which keeps its broad rules (`LegendsAttributes.cs`): Berserker Specializing and Vigour; Duelist Specializing and Dexterity; Enchanter Specializing and Endurance; Mage Specializing and Intellect; Metavoker Dexterity and Endurance; Monk Dexterity and Vigour; Priest Endurance and Vigour; Ranger Dexterity and Endurance; Rogue Dexterity and Specializing; Shaman Specializing and Endurance; Valkyrie Vigour and Endurance. The class skill and the attribute now count for half each, so the previous maximum needs both at 100.
- Lower multipliers: Dash 0.75x to 1.25x (was 1x to 1.5x; the Druid's Fenring Dash is the same ability), Execute 1.25x to 2x (was 1.6x to 2.5x, still doubled below 20% health), Berserk 1.15x to 1.3x (was up to 1.5x), Rage up to 25%, or 50% with 100 Vigour (was up to 100%).
- Effects that were fixed now start lower and grow with the class skill and the attribute: Weaken 15% to 30% less damage and 20% to 30% slower, Charm 15s to 30s, Stagger radius 3m to 6m. Dying Light's cooldown goes from 900s to 600s with Vigour.
- Shell and Enrage use the caster's skill and attribute for everyone they reach. They used each ally's own. Shell: 40% to 80% less elemental damage, 10 to 60 spirit damage, 25s to 55s. Enrage: 20% to 45% speed, 5 to 10 stamina per second, 16s to 36s.
- Zone Charge: the biome buffs also use the caster's level, Abjuration and Endurance for everyone they reach, instead of each ally's own.
- The strength of these effects travels with the game's own status effect message, so every player needs this version.
- Compendium, Brazilian Portuguese and loading tips updated.

## 0.2.46 — 2026-12-31

- Summons: the Metavoker's Replicas, the Ranger's Shadow Wolf and the Druid's Drusquitos and roots no longer drop gems or anything else. The Replicas' drop list was cleared when they were created, but Jewelcrafting adds its gems at the moment of death. Summons now have no drop component, so no mod can add loot to them, and their death no longer gives Ranching experience. The Elder's roots are unchanged.

## 0.2.45 — 2026-12-31

- Alchemist wands: Alchemy is now needed only to make and upgrade them, and Intellect only to use them. Both were needed for both. The levels are the same, and Odin's hats stay with alchemists.
- Brazilian Portuguese: translations of the new wand messages and of the new and changed loading tips.

## 0.2.44 — 2026-12-31

- Duelist: Seismic Slash damage now scales with Specializing, as its text already said and as Riposte does: from 75% with 0 points to 125% with 100. With 50 points it is the same as before. It used the weapon and Discipline only.
- Cooking 30: food leaves the cooking station by itself when it is ready. It counts for the player who put it there, who must be nearby, and keeps their quality and experience. Food of other players stays until taken, and burnt food too. AutomaticFuel's AutoPopCookedFood stays off: it releases everybody's food and names no cook.
- Mouse wheel at crafting stations: CycleChests no longer takes the open backpack for a chest, so the wheel scrolls the station's recipes instead of opening nearby chests. The arrow keys still go from the backpack to the chests, and the wheel still cycles when a chest is open.
- Alchemist magic (`AlchemistMagicPatch.cs`): the four MagicPlugin wands ask for more Alchemy and Intellect at each of their 8 levels, to upgrade and to equip; ItemRequiresSkillLevel only holds the requirement of level 1. Odins Wizard Hat gives them 20% more damage. Odins Warlock Hat makes the Staff of Healing heal 25% more: the caster marks the hit, and the healed player's game applies it.
- Build menu (`VehicleBuildMenuPatch.cs`): the ValheimRAFT pieces for custom ships and land vehicles are listed in the Hammer and in PlanBuild's plan hammer only for players who have ever held the Custom Ship or Custom Land Vehicle blueprint. Piers, rope ladder, portholes and dirt floors stay visible to everyone. Building without cost still shows everything, and the Vehicle Hammer is unchanged.
- Cartography table: everyone can read it (it needed Exploration 40) and record on it (it needed Exploration 20). The two locks were in `ExplorationPatch.cs`; the Exploration mod's own levels are already 0.
- Brazilian Portuguese: the Plan Totem is "Totem de Construção" everywhere. It had two names, and one of them read as a totem for plants.

## 0.2.43 — 2026-12-31

- Faster start: seven mods (Jewelcrafting, Marketplace, Sailing, AutomaticFuel, MountUpRestored, VikingBanners and VikingSails) searched the whole BepInEx folder and read their texts again after each of the 13 language files. They now do it for the first and the last file only. The texts are the same.

## 0.2.42 — 2026-12-31

- Brazilian Portuguese: players whose game uses that language see Valheim Legends and the patcher's own messages in Portuguese: ability names, skills, status effects, messages, raven texts and slot trophies. Class texts keep the original ability name in parentheses. Other languages still see English.
- Brazilian Portuguese: the modpack's own items, set bonuses and build pieces are translated too, as well as the names, descriptions and dialogues of the quests and skill training, and the main quest window texts.
- Brazilian Portuguese: the other mods of the modpack are translated as well, mainly Jewelcrafting and MyriadJewels gems, MagicPlugin, professions, vehicles, elevators, banners, lights, Marketplace windows, and the effects and infusions in creature names. The settings menus stay in English.
- Changing the game's language no longer turns gem names and effects into codes such as "[jc_...]" until the next start.
- Only what is shown on the screen is translated. Item, creature and effect names are unchanged in the game's data, saves and network messages.
- All classes: abilities no longer run once for every player nearby. Legends used the other player's body and altitude with your keys, so a Warp could spend its cooldown and move nobody.
- Metavoker: a Warp released above 100 FPS is no longer lost. Legends skipped frames while it charged, and the key could be released in a skipped one.
- Metavoker: a Warp that fails now says why: an obstacle, a fall, a dodge, an open window, build mode, a recent teleport, a seat or saddle, or an error.
- Compendium: a new page, "Gem synergies", lists the 33 synergies of Jewelcrafting, EpicJewels and MyriadJewels, with what each one requires and gives. It is also in Brazilian Portuguese.
- Compendium: the Valheim Legends class pages are easier to read. Each ability has its own block with a colored name, its costs and cooldown on a separate line, highlighted key combinations and one detail per line, under headings for abilities, passives, repair and attributes. The information is the same.
- EpicJewels: its Brazilian Portuguese texts, which were a machine translation with wrong meanings, are replaced. PotionsPlus had Brazilian Portuguese texts that the game never loaded, and the tiered saddles of MountUpRestored were in English; both are now translated.
- Brazilian Portuguese: ValheimRAFT's rail, station, logistics crate and power panels are translated, including states, schedules, error messages and crosshair texts, and so are the 74 loading screen tips.
- Brazilian Portuguese: corrected texts that came with EpicMMO, ExtraSlots, Seasons and Resurrection. In EpicMMO, stamina and the Endurance attribute had the same name, and so did stamina and Vigour; the attribute is now "Vitalidade", as in the class texts.
- MyriadJewels: the Bloodstone gems, Adrenal Spike, the dual wield Tourmaline gems and six synergies did nothing without two Balrond mods. They now use the game's own adrenaline and Smoothbrain DualWield, with new values:
  - Values are simple / advanced / perfect. High adrenaline is 60% or more of the trinket's maximum. Without a trinket, the adrenaline effects do nothing.
  - Manic Cycle: +8 / 14 / 20% adrenaline gained. Crest Amp: +4 / 7 / 10% damage at high adrenaline.
  - Surge Detonate: the first attack within 5 s of the trinket activating deals +30 / 45 / 60% damage. Overcharge Lean: +6 / 10 / 15% damage for 6 s after it activates. Trinket Resonance: its effect lasts 10 / 15 / 20% longer.
  - High-Water Anchor: high adrenaline decays 12 / 20 / 30% slower and damage taken is reduced by 2 / 3 / 5%.
  - Adrenal Spike: 8 / 12 / 15% chance on each attack for 1 / 1.5 / 2 adrenaline. With Warpath, the average is limited to 0.5 per attack.
  - Off-Hand Catch-Up: +5 / 9 / 14% damage with the second weapon. Paired Rhythm: +3 / 5 / 8% damage for 3 s every 4 hits. Twin Blade Aptitude keeps its values.
  - Manic Engine: +10% adrenaline gained and +15 points on Surge Detonate. Crest Sovereign: adrenaline is high from 45%, with +4% damage. Fused Pulse: +15% eitr regeneration at high adrenaline. Warpath: +0.3 adrenaline per attack. Pack & Pulse: familiars deal +20% damage for 6 s after the trinket activates. Twin Tempest: +5% damage with a pair, and Paired Rhythm lasts 5 s.
  - Opposed Hearts: the 6% damage reduction, which was permanent by mistake, now applies below 30% adrenaline. It also gives +6% damage for 6 s after the trinket activates.
- MyriadJewels: Second Wind, Clear Head, Second Lung and Orange Reservoir shortened the regeneration delay again on every update until it was almost zero, and Combat Breath and Second Lung did the same to the block cost. They now give the reduction written on the gem.
- MyriadJewels: Combat Crow summoned nothing, because its creature comes from another mod. It now summons a small volture.
- MyriadJewels: the texts of these effects describe what they do, and High-Water Anchor, Off-Hand Catch-Up and Pack & Pulse no longer show a broken name.

## 0.2.41 — 2026-12-30

- MerchantSignposts and Smoothbrain Building: the server can place merchant signposts again. Building looked for a local player, failed on the dedicated server, and every attempt left a post and a blank sign in the world.
- The server removes those repeated posts and blank signs when it loads the world. Signs built by players, and signposts that are complete, are kept.

## 0.2.40 — 2026-12-30

- Metavoker: Replicas are now allies of every player. Only the Metavoker's own game knew they were friendly, so everyone else saw hostile creatures that attacked and could be attacked.
- Metavoker: Replicas now expire on time and drop nothing even when another player's game takes control of them.
- Advanced Seed Totem: covers 12 x 12 m instead of 5 x 5 m. The normal Seed Totem keeps its 5 m radius.
- Ranching: taming and slaughter credit the Rancher with the highest skill in range instead of the closest player. Births give 25 experience within 50 m (a slaughter gives 50); eggs do not count. The chance of a higher level offspring doubles at skill 100.
- Hearthstone, Marketstone and Deathstone now say why they refuse to teleport: the restricted item, weight, water, or what is preventing the Resting effect. The rules are unchanged.
- Translocation now gives a specific reason for each failure on both sides, including why the other player could not accept. Go To with a restricted item is refused before the request is sent.
- Translocation: the player list now uses the game's own wood panel, buttons and fonts.
- Sleep: players marked as AFK by NoAFKEvents (5 minutes without moving) no longer count toward the players needed in bed. AFK players in bed still count.
- Hearthstone: a new destination is sent to the server at once, with the character. The local position files (`BepInEx/config/Hearthstone`) are no longer written or read.
- Deathstone: visits the tombstones that still exist, from the oldest to the newest, instead of the position of the last death. The server supplies the list. After visiting all of them it starts again from the oldest.
- Enchanter: a charmed creature is an ally of every player. It no longer stays tamed forever when the Enchanter leaves the area or the server during Charm.

## 0.2.39 — 2026-12-30

- Rogue and the Druid's Fenring form: fall damage is reduced by 40% + 0.4% per point of Dexterity, up to 80% at 100 points. It multiplies with other fall damage bonuses.

## 0.2.38 — 2026-12-29

- Duelist: a Duel to the Death did not pay when another player's game controlled the creature at the moment it died. That game now tells the players within 70 m, and the Duelist receives the reward. A Duel of Mastery whose creature is killed first by another player's game now clears the Challenge cooldown too.
- Duelist: duels are now kept by the creature's network id, so they survive the creature being unloaded and loaded again.
- Rogue: Pickpocket gives 2/3 of the coins when the creature is already alerted. The full amount now needs a sneak attack.
- PlantEasily is turned off in the modpack, and the server's sync policy enforces it (`advize.PlantEasily.General.ModActive`).

## 0.2.37 — 2026-12-28

- Berserker's Dash used a 1.8 weapon coefficient instead of the 1.0 in the balance table. It now deals 1x to 1.5x weapon damage with Discipline (it was 1.35x to 2.25x), before Berserk, Execute, Rage and critical hits. It costs 15 stamina instead of 25, also in the Druid's Fenring form.
- Dash spent two Execute charges per enemy and gave no bonus on the last charge. It now spends one and always gives the bonus.
- Berserk multiplied itself on every strike of the same attack. With two weapons or dual axes, the second strike received the bonus twice, and each further strike once more. Every strike now receives it once.
- Execute now deals 1.6x to 2.5x damage with Discipline (it was 1.5x to 3x) and costs 10 stamina instead of 20. The double damage against targets below 20% health is unchanged.
- Berserk now adds 15% to 50% damage with Alteration (it was 20% to 80%).
- Berserker: the bonuses of Execute, Berserk and Rage now add up instead of multiplying each other. Dash and the double damage below 20% health still multiply.
- Dual wield: a pair of weapons deals about 10% more damage than one, at any skill. The second weapon reached 153% of its damage with the DualWield skill, so a pair dealt up to 2.5 times as much. It now follows the game's skill curve, and each weapon deals 57% (axes), 59% (swords), 60% (clubs) or 65% (knives).
- Dual wield: a swing costs 1.2 times the stamina of a swing with one weapon, instead of about 23 for any weapon. Special attacks scale with the weapon. Berserkers, and Rogues with two knives, pay 30% less; their discount was 70%.
- Abilities that add the damage of both weapons count 55% of each.
- Rogue: Venom and Poison Bomb add up with each hit. The game's poison only replaces what is left, so they were worth almost nothing. Venom carries a quarter of its former damage per hit, and less with two knives.
- Rogue: knives gain up to 60% damage from level 30 to 100.
- Valkyrie: Leap's and Harpoon Pull's coefficients went from 0.75 to 1.25, and Shield Release's from 0.22 to 0.5 per charge, now 75% frost and 25% spirit instead of half each.
- Duelist: Riposte's coefficient went from 1.1 to 2, Seismic Slash's from 0.9 to 1.5 and Coin Shot's from 0.7 to 1.
- Duelist and Enchanter: Coin Shot and Weaken spent 0.5 more stamina per skill level than listed. They now spend the listed cost.
- Monk: fist weapons gain up to 40% damage from level 30 to 100, and 30% of each hit as spirit damage. They received a fixed spirit damage per hit, useless against most living creatures.
- Monk: bare-handed base damage went from 4 + 0.9 per level to 10 times the square root of the level, and its spirit share from 40% to 20%.
- Monk: Chi Slam's coefficient went from 2.5 to 1.5. Height still adds to it.
- Monk: Chi Strike, Chi Slam and Chi Blast give back 1 Chi at most. They gave 1 per enemy hit, so they were free against three or more. Flying Kick, which costs no Chi, is unchanged.
- Ranger: Power Shot deals 1.15x to 1.8x damage with Discipline and Dexterity. It started at 0.65x, so it lowered the damage until both were around 37.
- Mage: Blizzard's coefficient went from 0.10 to 0.20 per hit.
- Priest, Druid and Shaman: making a Spirit Binding Vial starts its own cooldown, shown as a "Spirit Vial Cooldown" status with the time left. It no longer puts Heal, Regeneration or Shell on a long cooldown, and can be made while they recharge. The duration is the same.
- Metavoker: a Warp that hits no enemy returns at most half of the stamina it spent. It returned 1.5 per unused metre, more than the charge cost.
- Priest: the Heal pulses followed the frame rate, so the same stamina healed twice as much at 120 FPS as at 60. There is now one pulse per second.
- Priest: Heal's first touch went from a base of 15 to 12 and its pulses from 15 to 8, about 40% less in a full channel at 60 FPS.
- Druid: Regeneration heals 25% more.
- Shaman: Shell reduces elemental damage by 40% to 80% with the caster's Abjuration, for every ally. It reached full immunity at level 60 or Abjuration 100, and negative damage above level 60.
- Shaman: Spirit Guide cuts 30% of the time left on each cooldown. It cut 30% of the full cooldown per death, so a few deaths cleared everything.
- Shaman: Windfury also recharges by itself in 6 seconds, and each of its two strikes deals 40% to 120% of the hit with Evocation (it was 30% to 92%). It has a 25% chance to clear the cooldown shared by Spirit Shock and Chain Healing.
- Shaman: Spirit Guide has a 10% chance to clear the cooldowns of all three abilities.
- Shaman: Enrage gives 5 to 10 stamina per second instead of up to 15 at level 60 and 22 at level 100. Its speed is unchanged.
- Shaman: Water Glide costs 18 stamina per second at any frame rate. It was charged per frame.
- Shaman: the two Windfury strikes shared one hit, so bonuses such as Shell's applied again on the second.
- Shaman: Chain Healing skips targets at full health and heals players first, then tames, the most wounded first. It followed the game's internal order.
- Enchanter: the Meadows buff now shows its real healing from damage dealt, instead of a fixed 5%.
- Rogue and Berserker: EpicMMO writes the player's level over the hit field that carried our marks, so they never arrived. Venom and Poison Bomb did not add up, and Execute did not double damage below 20% health. Both now work.
- Mage: Blizzard's shards could also trigger the Frost affinity's slow and freeze, for the same reason. They no longer do.
- All classes: the six Legends skills are created if the character lacks one. Abilities that read a missing skill failed halfway, so Berserk started its cooldown and did nothing.
- All classes: holding an ability key no longer counts as pressing it again and again. Legends reads one-letter hotkeys from the typed text, where the system repeats a held key. A long Warp showed "Not enough stamina to initiate Warp" with enough stamina, and abilities could start again on their own when the cooldown ended.
- Enchanter: the Ocean buff weakened blocks by up to 80%. It now strengthens them by 20% or more.
- Enchanter: with a high skill, the Plains buff made dodges free. They now cost 20% to 60% less.
- Enchanter: the stamina, Eitr and cooldown reduction of a weapon burst, and the Thunderstone, only worked on the Enchanter. They now reach the other players.
- Enchanter: weapon enchantments add at most 30% of the hit and biome buffs at most 20% (it was 50%). Bursts deal 40% less damage, restore half the stamina or Eitr, cut 10% of the time left on cooldowns and happen at most once every 6 seconds. Weaken returns about half the stamina per hit, and the Meadows buff regenerates half as much.
- Shaman: Spirit Guide missed creatures that died under another player's game. It now counts every death within 10m.
- Mage and Metavoker: Eitr Shield and Reactive Armor did nothing against creatures controlled by another player's game. They now absorb every hit.
- Metavoker: Warp grew and Safe Fall cost stamina by frame. Both now follow the clock, at the pace of 60 frames per second. Safe Fall also creates far fewer effects.
- Metavoker: a Warp aimed at the sky near the centre of the world stopped short.
- Metavoker: Light deals about 50% more damage.
- Priest: Heal removed only one effect, and only on the Priest. It now removes burning, poison, cold, wet and smoke from everyone in range.
- Priest: Holy Weapon adds 25% to 50% of the hit as spirit damage, with Discipline, instead of a fixed amount.
- Druid: Root Defenders return 3 to 6 stamina per second in total (it was up to 16.5), and no longer change how long the Elder's roots last.
- Summons (Shadow Wolf, Root Defenders, Drusquitos and Replicas) no longer gain the world's enemy damage bonus. On Hard they dealt 50% more.
- Mage: bosses stay frozen for half the time.
- Metavoker: Translocation now has a cast animation, and light effects while it waits, on departure and on arrival.
- Updated the raven texts of the Berserker, Enchanter, Monk, Ranger, Mage, Metavoker, Priest, Druid and Shaman.
- Monk: Iron Fist replaced the damage of every bare-handed Chi ability with that of a plain punch. Chi Strike, Chi Slam, Chi Blast and Flying Kick now use their own coefficients, attributes, held Chi and height over the Iron Fist damage. Fist weapons keep their damage.
- Monk: Chi Strike hit the aimed enemy twice, and gave Chi back twice. It now hits each enemy once.
- Marketplace: kill quest targets that are not humanoids, such as the Deer, now show the quest mark.
- Marketplace: a kill is credited to the player who dealt the hit. When a creature had just changed owner, the network mod resent the hit and the previous owner received the credit.

## 0.2.36 — 2026-12-28

- Reviewed the raven texts of all 12 classes against the current mechanics. They now describe the passives and secondary abilities that were missing, such as the Rogue's Pickpocket and trick charges, the Shaman's Windfury, the Priest's Dying Light and the biome buffs of the Enchanter.
- Corrected the Spirit Shock cooldown (30s, not 45s) and the attribute names, which now match the ones shown in the attributes window.
- Class texts already saved in the Compendium are updated when the character enters the world. The game kept the first version forever.

## 0.2.35 — 2026-12-28

- Opening the Professions window from the inventory now closes the inventory, which was covering it and taking its clicks.

## 0.2.34 — 2026-12-28

- Fixed the Inventory Expansion, Quick Slots and Lightweight trophies. They were consumed without unlocking anything, because their keys did not match ExtraSlots and the trader.
- Characters that already used those trophies receive the matching unlocks when they enter the world.

## 0.2.33 — 2026-12-28

- Rogue: Fade now trains Illusion instead of Evocation, and the Throwing Knife trains Discipline instead of Alteration.
- Mage: affinity charges now recharge up to the maximum shown (it could stop at 11/12). Blizzard draws far fewer particles, lights and impact effects without changing damage or hits; see `BlizzardEffectInterval`. Blizzard and Meteor end when the key was released while a menu was open. An Eitr Shield that broke for lack of charges now goes on its 20 second cooldown.
- Valkyrie: Bulwark's reduction now scales with Abjuration, from 25% up to 75%. It was always 25%.
- Monk: unarmed hits no longer remove the Chi charges above an older, lower limit.
- Enchanter: Zone Charge no longer locks until relog after a dodge or a missed key release. The Ice Weapon burst slows for 4 to 10 seconds instead of several minutes. Hitting a charmed creature no longer leaves it tamed forever.
- Druid: Shadow works in the Fenring form. It only spent stamina and cooldown before.
- Metavoker: Force Wave no longer aborts when certain projectiles are nearby.
- Shaman: Spirit Guide returns 25 stamina per nearby death instead of paying it twice.
- Freezes, slows, roots and Weaken now work on creatures controlled by another player's game, and their markers expire. Smoke Bomb and Shadow Stalk also calm those creatures.
- Weakened or charmed creatures now take damage that has no attacker, such as falls and fire.
- Fist damage starts at 1 with no Unarmed skill instead of 0. The damage at maximum skill is unchanged.
- Added party coin sharing: coins dropped by creatures are divided between Groups party members within 50 m when picked up (`ShareCreatureCoins`, `ShareRange`).

## 0.2.32 — 2026-12-28

- Registered the Valheim Legends hit effects that the mod left out, such as those of the Ice Dagger. Other players nearby logged "Missing prefab hash" continuously and lost performance.
- Fixed an ArgumentOutOfRangeException when a status effect ends itself while updating, such as the Mage's Arcane buffs running out of charges.
- Interacting with a plant that was already removed no longer throws an error.
- Creatures that stand still and ignore damage because the game controlling them stopped processing them are now taken over by the attacker after several hits without a reaction. The log names the previous owner.
- The Ranger's Shadow Wolf keeps the name its summoner gave it the next time it is summoned.
- Added Building and PlanBuild compatibility, replacing the old PlanBuild_Building.dll: placing plans gives no Building experience, and finished plans get the bonuses and experience of the builder or totem that completed them. Totem experience now also reaches other players, and demolishing a finished plan always returns its materials.

## 0.2.31 — 2026-12-28

- Fixed the frost cloud of frozen enemies staying in the world after Frost Nova and Blizzard. Clouds left by older versions are removed when they load.

## 0.2.30 — 2026-12-28

- Fixed the large map and the inventory locking each other open: opening the inventory over the map now closes the map.
- Fixed the map key not closing the large map for characters with Exploration selected but without the minimap unlocked.

## 0.2.29 — 2026-12-27

- Fixed Professions reading its destroyed panel after leaving a world, which threw every frame in the main menu when ChestHelper was installed.

## 0.2.28 — 2026-12-26

- Fixed the duplicate Enchanter Zone Shock hook that aborted the caster damage patch, so the Metavoker damage formulas and Charm attacker were never applied.
- Stopped the Legends introduction from being added to the tutorial list again on every spawn, which flooded the log.
- Preloader: fixed DynamicLocations 1.2.0 (ValheimRAFT 6.0.4) failing with AmbiguousMatchException beside Valheim10Compatibility, which kept the player from spawning.

## 0.2.27 — 2026-09-30

- Restored ItemRequiresSkillLevel checks for BowsBeforeHoes quiver ammo without requiring arrows to be in the main inventory.
- Prevented Resurrection's empty popup stack exception and restored the respawn dialog when it disappears while the player is dead.

## 0.2.26 — 2026-09-29

- Corrected dual-wield stamina: use DualWield's configured attack cost, apply the Berserker/Rogue class discount, and cap the result at the single-weapon cost. The previous bypass could charge more stamina than before.

## 0.2.25 — 2026-09-29

- Berserker dual wield attacks and Rogue dual knife attacks now use Valheim's single weapon stamina formula, bypassing DualWield's configured dual attack costs.
- Weapon-based class skills use the combined main-hand and offhand damage when dual wielding, including the Arcane elemental weapon buff.

## 0.2.24 — 2026-09-29

- Restore Fenring visuals from `StatusEffect.Stop`, which runs whenever the form is removed; restore the original trophy XP effects and animation.

## 0.2.23 — 2026-09-29

- Refresh an equipped item when Fenring Form ends so the Cultist visual is removed immediately.

## 0.2.22 — 2026-09-28

- Fixed the Harmony ObjectDB registration hook for the Deep North status. Its invalid parameter name prevented item registration and broke multiplayer login.

## 0.2.21 — 2026-09-28

- Added Deep North Zone Charge: firm footing on ice, free movement in deep snow, and Last Shelter, which consumes the buff to prevent one fatal hit.

## 0.2.20 — 2026-09-28

- Merged PerspexCharacterAuthority 1.0.7 into the gameplay DLL while preserving its BepInEx plugin GUID, config and server snapshot format. Harmony patch installation is isolated by plugin namespace.

## 0.2.19 — 2026-09-28

- Integrated the previously tested MyriadJewels sage/mint prefab search fix. Missing prefabs now cause at most one global scan per 90 frames rather than two scans on every login frame.

## 0.2.18 — 2026-09-28

- Restored PerspexCharacterAuthority as a bundled, separately built Perspex plugin. It authorizes character spawn against server snapshots and saves player data, account bindings and backups on the server.
- Adapted Legends class persistence to the published fork and patcher custom data; fresh progression now clears the class and teleport destinations.

## 0.2.17 — 2026-09-28

- Delay the Legends preloader hook until BepInEx has patched UnityEngine.CoreModule, avoiding the early assembly load that prevented the plugin chainloader from starting in a clean Gale profile.

## 0.2.16 — 2026-09-28

- Added an early in-memory compatibility pass for the published Dekas Legends 0.7.10 DLL on Valheim 1.0.15. It updates obsolete status, message and effect calls without redistributing or overwriting the original DLL.
- Updated Legends summon, charm and Spirit Drain hooks to the current status-effect signature, and load the Legends dependency before the gameplay patcher.
- Package now includes `patchers/PerspexLegendsPreloader.dll` alongside the gameplay plugin.

## 0.2.15 — 2026-09-27

- Refined Munin class and offering descriptions with readable gemstone names, including Diamond and Amethyst.

## 0.2.14 — 2026-09-27

- Register Hearthstone and Marketstone as patcher-owned consumable prefabs on every installation, with embedded icons. Their recipes remain in the modpack configuration.
- Keep optional fallback registration for Deathstone and slot trophies only.

## 0.2.13 — 2026-09-27

- Fixed the Chi Power Up ObjectDB Harmony postfix signature, which prevented ObjectDB from initializing and left the game on the loading screen.

## 0.2.12 — 2026-09-27

- Restored Monk Chi Power Up on Block + Chi Strike with an independent three-use, 120-second cooldown, 80% maximum stamina cost, one Chi charge and its original effects.
- Moved Duelist weapon repair to sitting + S. Slash and added seated repair for Ranger bows and crossbows, Berserker weapons, Valkyrie shields and Enchanter staves. Repair uses Discipline or Alteration, consumes stamina proportional to restored durability and starts the ability slot cooldown.
- Updated all class tutorials from the modified Legends descriptions, documented the new controls and replaced ten uncut-stone identifiers with gemstone names in Munin help.

## 0.2.11 — 2026-09-27

- Prevent Zone Shock from triggering after Zone Charge completes unless Block is held with a new Zone Charge press.

## 0.2.10 — 2026-09-27

- Detect Enchanter biome buffs by their stable status identifiers so Block + Zone Charge triggers Zone Shock even while Zone Charge is cooling down.

## 0.2.9 — 2026-09-27

- Restored class item crafting for Ranger arrows and Druid, Priest and Shaman resurrection vials, including materials spread across inventory stacks.
- Allowed manual Druid shapeshift cancellation during cooldown; on class changes, dismiss owned summons and reduce remaining class cooldown time to 10%.
- Matched dual weapon stamina use for Berserker and dual knives for Rogue to one weapon, restored the Reactive Armor shield staff icon and corrected Shadow Wolf damage scaling.
- Allowed Enchanter enchantment cycling during cooldown and Zone Shock consumption of an active biome buff, with damage based on the buff's remaining time. Kept Thunderstone cooldown reset available without a buff.
- Fixed the repeated Enchanter `InvalidCastException` caused by reading an integer charge counter as a float.

## 0.2.8 — 2026-09-27

- Restored Mage focus, recharge and meditation visuals and sounds; Frost Nova and Blizzard visuals; Fireball cast effects; Arcane toggle, fade and shield effects; and the original item icons for affinity, Arcane buffs and Frozen.
- Restored effects omitted from rebuilt Enchanter imbuements and procs, Reactive Armor, Fenring transformation, Duelist coin skills and Charm Immunity.

## 0.2.7 — 2026-09-27

- Removed all BowsBeforeHoes hooks, including quiver UI suppression and ammo integration, now that the modpack uses the author's Valheim 1.0 build (2.0.0).
- Removed BowsBeforeHoes from the patcher's own dependencies. The modpack depends directly on BowsBeforeHoes 2.0.0 and no longer includes BowsBeforeHoesCompat.

## 0.2.6 — 2026-09-27

- Trigger hotbar diagnostics from physical Windows key state, independently of Unity input, and record Unity focus and key states alongside ZInput and hotbar use.

## 0.2.5 — 2026-09-27

- Extended the opt-in hotbar diagnostic to record up to 64 key presses, so input can be compared before and after it stops working in the same session.
- Restored Rogue Smoke Bomb when Ability 1 is used while crouching, including its reduced stamina cost, effects, enemy target reset, cooldown and Illusion skill gain.

## 0.2.4 — 2026-09-27

- Restricted the large map to players with Exploration selected, except while sitting near a fire; the small minimap also requires selected Exploration and its configured level. Sailing and cartography tables no longer bypass this rule.
- Added an opt-in, one-shot hotbar input diagnostic. Static inspection found no patcher hook that consumes vanilla hotbar keys; the active profile enables this diagnostic to identify whether the physical key reaches ZInput and `Player.UseHotbarItem`.

## 0.2.3 — 2026-09-27

- Respected Professions' `BlockExperience` and `BlockUsage` settings instead of forcing every skill to `BlockUsage`; inactive skills in `BlockExperience` remain usable without XP.
- Moved profession levels out of skill names and into the status square above each selection button, including Jewelcrafting, Foraging and Exploration.
- Allowed Exploration map actions under `BlockExperience` while still preventing XP for an inactive profession.

## 0.2.2 — 2026-09-27

- Disabled the two incompatible BowsBeforeHoes quiver UI hooks that prevented the inventory and EpicMMO menu from opening. Quiver item storage and ammo integration remain available; visual hotkeys require a separate upstream compatibility fix.
- Enforced active profession selection for skill XP and usage, regardless of the Professions configuration, and prevented inactive Exploration from gaining chest XP.

## 0.2.1 — 2026-09-27

- Prevented the spawn loop caused by Dekas Legends `SetVLPlayer` reading an uninitialized class list; class selection now initializes from player data before the spawn hook returns.
- Initialized EpicMMO's level XP table on first use to stop repeated panel errors before its normal setup completes.
- Installed quiver exception guards against the actual BowsBeforeHoes assembly, including its player update hook, so incompatible quiver code cannot flood the log each frame.

## 0.2.0 — 2026-09-27

- Rebuilt Druid Roots channel over Dekas 0.7.10 with local projectile cadence, stamina drain, damage and movement behavior.
- Disabled fallback item registration by default because Perspex supplies the stone and trophy prefabs through WackysDatabase.
- Staged the active profile configuration without mod DLLs and scrubbed webhook credentials for the modpack draft.
- Limited the patcher's dependency manifest to the five mods it loads directly; optional integrations remain in the modpack manifest.
- Prepared the Perspex test profile with Dekas 0.7.10 and the patcher, disabling ten replaced local DLLs with restorable backups.
- Migrated Enchanter biome status formulas and their damage, regeneration, carry, movement, block and cooldown hooks over the published Legends DLL.
- Corrected Metavoker Warp's published per-update stamina drain to the local per-second cost.
- Restored the local companion scale synchronization and distance catch-up behavior over the published summon status.
- Matched companion expiry and damage effects and suppressed the published target selection tick removed by the local source.
- Matched local Chain Healing radius scaling and the Legends cooldown getter.
- Migrated Rogue and Valkyrie charge timing, Ranger and Rogue movement, Bulwark mitigation, Shadow Stalk speed, and Monk surge timing over the published status effects.
- Preserved local class gates and fixed Execute defaults for the published status effects.
- Migrated Ranger wolf health/scale, healing and dismissal during cooldown, and Shadow Stalk duration scaling.

- Rebalanced published Legends damage entry points for Berserker, Druid roots, Duelist, Enchanter, Mage, Metavoker, Monk, Priest, Rogue, Shaman and Valkyrie without bundling the original DLL.
- Added point patches for Priest and Druid healing, caster snapshot damage for four summon types, Spirit Drain RPC attribution, Execute threshold, Ranger Power Shot, Monk Surge, and selected class status effects.
- Rebuilt Duelist's Block + Ability 3 weapon sharpening and guarded its stamina calculation against zero-cost overflow.
- Rebuilt Druid Fenring form as an independent status over Dekas 0.7.10, including shapeshift input, sustain, visuals, double jump, borrowed abilities, unarmed damage and block bonuses.
- Replaced published Monk's flat unarmed damage multiplier with the local blunt/spirit formula, Chi cap, skill gain and adjusted unarmed block bonus.
- Replaced published Rogue's flat dagger multiplier with the local dagger poison bonus and skill progression.
- Moved Weaken's attacker stamina refund to the incoming damage hook, matching the local fork's timing without double refunds.
- Rebuilt Metavoker Reactive Armor with charge absorption, stamina scaling, manual release and cooldown adjustment.
- Rebuilt Mage affinity charges, focus switching and meditation, Fire and Frost abilities, Arcane buffs, Eitr Shield, focus damage passives and Thunderstone Surge over Dekas 0.7.10.
- Added Enchanter elemental weapon and armor cycles, stack procs, staff restoration and Thunderstone relief for Zone Charge.
- Added Charm Control, Shaman Windfury and Druid Rooted effects over the original Legends DLL.
- Replaced the published Enchanter random elemental touch with reconstructed imbues; added local Berserker, Priest, Ranger and Duelist damage passives.
- Added Duelist Challenge and coin-cost Quick Shot, plus Rogue Snatch rewards.
- Patched Duelist Riposte to use weapon damage, scaled parry skill and an eight-metre reach; restored its Rogue/Duelist class gate.
- Verified additional 0.7.10 IL call sites and isolated patch installation errors so one failed group does not prevent unrelated integrations from loading.
- Professions trophy purchases now consume the required amount across multiple inventory stacks; panel text no longer duplicates after refresh.
- Added a source-only Professions 1.4.7 patch for Craftsman Trophy slots, half-level relearning, and panel labels.
- Added source-only Valheim Legends cost and cooldown getter patches, followed by independent class abilities and status effects.
- Added Metavoker Translocation with remote consent and Shaman Chain Healing as independent patches over Dekas 0.7.10.
- Save the Legends class in player data and disable its separate character-file hooks; start class persistence from zero.
- Require Dekas 0.7.10 before installing Legends hooks and list the original mod dependencies in the manifest.
- Corrected the dependency audit: the profile's 0.5.3 DLL and backup differ from published Dekas 0.7.10.
- Verified patch targets and local reference getter values; an in-game client/server test remains necessary.

## 0.1.0 — 2026-09-26

- Created a clean single DLL package without redistributing other mods.
- Rebuilt teleport stones, player key trophies, repair coin costs, trophy XP and exploration rules.
- Added optional Legends HUD and class persistence, BowsBeforeHoes quiver fixes compatible with GenesisMods' preloader, and the CraftyCarts network view fix.
- Added standalone Hexium manifest, README and 256×256 icon packaging.
