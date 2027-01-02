using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace PerspexModpackPatcher;

internal static class LegendsMuninPatch
{
    private static readonly Dictionary<string, string> Texts = new()
    {
        ["VL_Offerings"] =
            "You can inherit legendary powers by offering these configured gemstones:\n" +
            "\n" +
            "<color=#8CE07A>Berserker</color> - <color=yellow>Spinel Gemstone</color>\n" +
            "<color=#8CE07A>Druid</color> - <color=yellow>Emerald Gemstone</color>\n" +
            "<color=#8CE07A>Duelist</color> - <color=yellow>Jade Gemstone</color>\n" +
            "<color=#8CE07A>Enchanter</color> - <color=yellow>Garnet Gemstone</color>\n" +
            "<color=#8CE07A>Mage</color> - <color=yellow>Ruby Gemstone</color>\n" +
            "<color=#8CE07A>Metavoker</color> - <color=yellow>Diamond Gemstone</color>\n" +
            "<color=#8CE07A>Monk</color> - <color=yellow>Amethyst Gemstone</color>\n" +
            "<color=#8CE07A>Priest</color> - <color=yellow>Topaz Gemstone</color>\n" +
            "<color=#8CE07A>Ranger</color> - <color=yellow>Sulfur Gemstone</color>\n" +
            "<color=#8CE07A>Rogue</color> - <color=yellow>Onyx Gemstone</color>\n" +
            "<color=#8CE07A>Shaman</color> - <color=yellow>Humite Gemstone</color>\n" +
            "<color=#8CE07A>Valkyrie</color> - <color=yellow>Sapphire Gemstone</color>",
        ["VL_Mage"] =
            "<color=orange>MAGE</color>\n" +
            "Offering: <color=yellow>Ruby Gemstone</color>\n" +
            "Evocation improves offensive spells and the maximum charges of every affinity.\n" +
            "\n" +
            "<color=orange>FIRE</color>\n" +
            "<color=#8CE07A>Fireball</color>\n" +
            "Deals 0.8 x RP fire damage.\n" +
            "<color=#7FC8FF>10 stamina + 1 Fire Charge | 2s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Flame Nova</color>\n" +
            "An area blast.\n" +
            "<color=#7FC8FF>10 stamina + 3 Fire Charges | 40s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Meteor</color>\n" +
            "Deals 2.0 x RP per meteor.\n" +
            "<color=#7FC8FF>15 stamina to start plus 15 stamina per second while held and rising Fire Charge cost per meteor | Cooldown scales with meteors</color>\n" +
            "\n" +
            "<color=orange>FROST</color>\n" +
            "<color=#8CE07A>Ice Shard</color>\n" +
            "Deals 0.4 x RP split pierce/frost, tripled against Frozen targets.\n" +
            "<color=#7FC8FF>10 stamina + 1 Frost Charge | 0.5s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Frost Nova</color>\n" +
            "An area freeze and push.\n" +
            "<color=#7FC8FF>10 stamina + 3 Frost Charges | 20s cooldown</color>\n" +
            "Bosses thaw in half the time.\n" +
            "\n" +
            "<color=#8CE07A>Blizzard</color>\n" +
            "Rains frost shards that deal 0.2 x RP to every enemy near the impact, up to twice per second.\n" +
            "<color=#7FC8FF>No direct stamina, 1 Frost Charge per second | Cooldown scales with channel time</color>\n" +
            "\n" +
            "<color=orange>ARCANE</color>\n" +
            "<color=#8CE07A>Elemental Mastery and Arcane Intellect</color>\n" +
            "Toggles paid in Arcane Charges, with no direct activation stamina.\n" +
            "Arcane Intellect can convert Eitr costs to stamina.\n" +
            "\n" +
            "<color=#8CE07A>Eitr Shield</color>\n" +
            "Absorbs hits using Eitr and Arcane Charges; stamina may be used if Arcane Intellect redirects Eitr costs.\n" +
            "\n" +
            "<color=orange>CHARGES</color>\n" +
            "<color=#8CE07A>Affinities</color>\n" +
            "<color=yellow>Block + Ability 1, 2 or 3</color> selects Arcane, Frost or Fire.\n" +
            "- Repeating it on the selected affinity spends 80% of maximum stamina (at least 50) for 1 charge.\n" +
            "- The maximum is 10 charges, up to 30 with Evocation.\n" +
            "- The selected affinity recharges faster, and resting is faster still.\n" +
            "\n" +
            "<color=#8CE07A>Meditation</color>\n" +
            "<color=yellow>Sit and hold Ability 1, 2 or 3</color> to gain 1 charge of that affinity per second for 10 stamina per second.\n" +
            "It cannot start with alerted enemies nearby.\n" +
            "\n" +
            "<color=orange>PASSIVES</color>\n" +
            "<color=#8CE07A>Spell critical (5% plus critical chance)</color>\n" +
            "Fire deals more damage; Arcane recharges an affinity or spends 1 Arcane Charge for a stronger hit.\n" +
            "\n" +
            "<color=#8CE07A>Thunderstone</color>\n" +
            "Using a Thunderstone clears the cooldowns and restores charges of every affinity.\n" +
            "\n" +
            "<color=orange>ATTRIBUTES</color>\n" +
            "<color=#8CE07A>Specializing</color> strengthens frost spells and criticals; <color=#8CE07A>Intellect</color> widens fire spells and lowers the Eitr cost of arcane ones.\n" +
            "An ability that names a class skill and an attribute is at its best with both at 100; each counts for half.\n" +
            "<color=#8CE07A>Dexterity</color> reduces ability stamina costs and <color=#8CE07A>Intellect</color> reduces ability cooldowns, both by up to 50% at 100 points.",
        ["VL_Berserker"] =
            "<color=orange>BERSERKER</color>\n" +
            "Offering: <color=yellow>Spinel Gemstone</color>\n" +
            "\n" +
            "<color=orange>ABILITIES</color>\n" +
            "<color=#8CE07A>Execute</color> <color=#A8A8A8>- Discipline, Specializing</color>\n" +
            "The next weapon hits deal 1.25 x to 2 x damage and stagger more; damage is doubled again against targets below 20% health.\n" +
            "<color=#7FC8FF>10 stamina | 60s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Berserk</color> <color=#A8A8A8>- Alteration, Vigour</color>\n" +
            "Trades health for movement speed and 1.15 x to 1.3 x melee damage; restores stamina on hits; ends at low health.\n" +
            "<color=#7FC8FF>0 stamina | 60s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Dash</color> <color=#A8A8A8>- Discipline, Specializing</color>\n" +
            "Strikes every enemy in the path for 0.75 x to 1.25 x weapon damage; uses one Execute charge per enemy if Execute is active.\n" +
            "<color=#7FC8FF>15 stamina | 10s cooldown</color>\n" +
            "\n" +
            "<color=orange>PASSIVES</color>\n" +
            "<color=#8CE07A>Rage</color> <color=#A8A8A8>- Vigour</color>\n" +
            "The lower your health, the more damage you deal: up to 25% more, or 50% with 100 Vigour.\n" +
            "The bonuses of Execute, Berserk and Rage add up instead of multiplying each other.\n" +
            "\n" +
            "<color=#8CE07A>Heavy Hands</color>\n" +
            "Two-handed weapon attacks cost 30% less stamina. So do dual-wield attacks.\n" +
            "Torch pairs do not count.\n" +
            "\n" +
            "<color=orange>REPAIR</color>\n" +
            "<color=yellow>Sit and press Dash</color> to repair an equipped one- or two-handed weapon.\n" +
            "It goes on by itself until the item is whole; stand up or press it again to stop.\n" +
            "With yours whole, press it again to repair the same kind of item equipped by the nearest party member within 10 m who needs it: one member per press, at your cost.\n" +
            "Needs the Rested effect and 15s without dealing or taking damage, with no enemy noticing you.\n" +
            "Each second of Rested spent, plus 3 stamina, restores 0.5 durability, up to 2.5 at Discipline 100. Dexterity lowers this stamina cost by up to 30%.\n" +
            "It has no cooldown. Rested is not renewed by a fire during the repair.\n" +
            "\n" +
            "<color=orange>ATTRIBUTES</color>\n" +
            "An ability that names a class skill and an attribute is at its best with both at 100; each counts for half.\n" +
            "<color=#8CE07A>Dexterity</color> reduces ability stamina costs and <color=#8CE07A>Intellect</color> reduces ability cooldowns, both by up to 50% at 100 points.",
        ["VL_Druid"] =
            "<color=orange>DRUID</color>\n" +
            "Offering: <color=yellow>Emerald Gemstone</color>\n" +
            "\n" +
            "<color=orange>ABILITIES</color>\n" +
            "<color=#8CE07A>Regeneration</color> <color=#A8A8A8>- Alteration, Endurance</color>\n" +
            "Nearby healing over time.\n" +
            "<color=#7FC8FF>15 stamina | 60s cooldown</color>\n" +
            "- <color=yellow>Block + Regeneration</color> crafts a Spirit Binding Vial from 1 Ancient Seed.\n" +
            "- The vial has its own 600s cooldown, shown as Spirit Vial Cooldown, reduced by Intellect and Alteration to 150s. It does not block your abilities.\n" +
            "- Resurrecting a fallen group member uses a vial. Without one, you spend 420s of your Rested effect instead, with no material and no cooldown.\n" +
            "- Intellect and Alteration lower this Rested cost by up to 30% each, to 168s with both at 100.\n" +
            "\n" +
            "<color=#8CE07A>Vines/Roots</color> <color=#A8A8A8>- Conjuration, Endurance</color>\n" +
            "Channeled piercing vines.\n" +
            "<color=#7FC8FF>20 stamina to start plus 20 stamina per second per vine created | 20s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Root Defender</color> <color=#A8A8A8>- Conjuration</color>\n" +
            "Summons defenders and Drusquitos; staying within 5m of where you cast it returns 3 to 6 stamina per second.\n" +
            "<color=#7FC8FF>30 stamina | 120s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Fenring form</color>\n" +
            "<color=yellow>Block + Root Defender</color> transforms you for 30 stamina, and again returns you to normal.\n" +
            "- The abilities become Shadow Stalk, Stagger and Dash.\n" +
            "- You move 10% faster, recover health and stamina, can jump again in the air, and your fists deal blunt and slash damage and block better with Discipline.\n" +
            "- You take 40% less fall damage, up to 80% less at 100 Dexterity.\n" +
            "- It lasts until you leave it, has a 10s cooldown after that, and uses no Eitr. Eitr does not regenerate in this form.\n" +
            "- Each form has its own ability cooldowns, and they keep recharging while you are in the other one.\n" +
            "\n" +
            "<color=orange>PASSIVES</color>\n" +
            "<color=#8CE07A>Seeds</color>\n" +
            "Eating Ancient Seeds, Birch Seeds, Pine Cones, Fir Cones and other seeds restores stamina and Eitr over time.\n" +
            "\n" +
            "<color=orange>ATTRIBUTES</color>\n" +
            "<color=#8CE07A>Dexterity</color> reduces ability stamina costs and <color=#8CE07A>Intellect</color> reduces ability cooldowns, both by up to 50% at 100 points.",
        ["VL_Metavoker"] =
            "<color=orange>METAVOKER</color>\n" +
            "Offering: <color=yellow>Diamond Gemstone</color>\n" +
            "\n" +
            "<color=orange>ABILITIES</color>\n" +
            "<color=#8CE07A>Force Wave</color> <color=#A8A8A8>- Evocation, Dexterity</color>\n" +
            "<color=yellow>Block + attack</color> knocks back enemies.\n" +
            "<color=#7FC8FF>15 stamina | 20s cooldown shared with Replica</color>\n" +
            "\n" +
            "<color=#8CE07A>Light / Release</color> <color=#A8A8A8>- Illusion, Dexterity</color>\n" +
            "Summons or launches a light.\n" +
            "<color=#7FC8FF>15 stamina | 20s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Warp</color> <color=#A8A8A8>- Evocation, Dexterity</color>\n" +
            "Teleport farther while held.\n" +
            "The crosshair turns blue when you can reach the point in sight.\n" +
            "<color=#7FC8FF>15 stamina to start plus 15 stamina per second | 6s cooldown</color>\n" +
            "Excess distance adds to the lightning damage around the arrival point, up to double; if no enemy is hit, it returns up to half of the stamina spent.\n" +
            "\n" +
            "<color=#8CE07A>Replica</color> <color=#A8A8A8>- Illusion, Endurance</color>\n" +
            "Summons illusions of nearby enemies.\n" +
            "<color=#7FC8FF>25 stamina | 30s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Translocation</color> <color=#A8A8A8>- Evocation</color>\n" +
            "<color=yellow>Block + Replica</color> selects an online player.\n" +
            "<color=#7FC8FF>Costs 25 stamina, reduced by Dexterity, and 420s of Rested, reduced by Intellect and Evocation to 168s, on success | No cooldown</color>\n" +
            "- Go To moves you to them; Summon brings them to you.\n" +
            "- The other player must accept.\n" +
            "- Without enough Rested, one Thunderstone pays for it and is consumed only on success.\n" +
            "- Cannot start in combat; portal item restrictions apply.\n" +
            "\n" +
            "<color=#8CE07A>Reactive Armor</color> <color=#A8A8A8>- Abjuration, Endurance, Dexterity</color>\n" +
            "<color=yellow>Block + Light</color> raises a shield with 3 or more charges.\n" +
            "<color=#7FC8FF>20 stamina | 120s cooldown</color>\n" +
            "- Each hit spends a charge and stamina instead of health, and staggers melee attackers.\n" +
            "- Abjuration adds charges with Endurance and lowers the stamina spent with Dexterity.\n" +
            "- The armor stores 40% to 100% of the damage it absorbs, growing with Abjuration and Endurance.\n" +
            "- <color=yellow>Block + Light</color> again, or losing the last charge, strikes the nearest enemies within 6m, up to the maximum number of charges: each takes all the stored damage as lightning and is staggered.\n" +
            "- Releasing spends every charge, even with no enemy near. The more charges left, the shorter the cooldown.\n" +
            "\n" +
            "<color=#8CE07A>Safe Fall</color>\n" +
            "<color=yellow>Hold jump</color> in the air to fall slowly; it consumes 18 stamina per second.\n" +
            "\n" +
            "<color=orange>ATTRIBUTES</color>\n" +
            "An ability that names a class skill and an attribute is at its best with both at 100; each counts for half.\n" +
            "<color=#8CE07A>Dexterity</color> reduces ability stamina costs and <color=#8CE07A>Intellect</color> reduces ability cooldowns, both by up to 50% at 100 points.",
        ["VL_Duelist"] =
            "<color=orange>DUELIST</color>\n" +
            "Offering: <color=yellow>Jade Gemstone</color>\n" +
            "\n" +
            "<color=orange>ABILITIES</color>\n" +
            "<color=#8CE07A>Seismic Slash</color> <color=#A8A8A8>- Discipline, Specializing</color>\n" +
            "Weapon-based area attack.\n" +
            "<color=#7FC8FF>20 stamina | 30s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Riposte</color> <color=#A8A8A8>- Discipline, Specializing, Dexterity</color>\n" +
            "Timed counter with a weapon and no shield.\n" +
            "<color=#7FC8FF>15 stamina | 6s cooldown</color>\n" +
            "A ranged counter moves behind the attacker.\n" +
            "\n" +
            "<color=#8CE07A>Coin Shot / Quick Shot</color> <color=#A8A8A8>- Discipline, Specializing</color>\n" +
            "<color=#7FC8FF>15 stamina and 1 coin per use | 10s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Challenge</color>\n" +
            "<color=yellow>Block + Coin Shot</color> on a creature within 70m stakes coins, more for creatures with more health.\n" +
            "<color=#7FC8FF>15 stamina | 30s cooldown</color>\n" +
            "- In a Duel to the Death, the creature must die.\n" +
            "- In a Duel of Mastery, hit it in melee while it is staggered.\n" +
            "- Winning pays about twice the stake or more and clears the cooldown.\n" +
            "- Each creature can be challenged once.\n" +
            "\n" +
            "<color=orange>PASSIVES</color>\n" +
            "<color=#8CE07A>Precision</color>\n" +
            "With a one-handed sword, knife, axe or spear and an empty off-hand, melee hits have 5% plus your critical chance to deal half the weapon's backstab bonus as a critical.\n" +
            "\n" +
            "<color=#8CE07A>Parry</color>\n" +
            "Discipline and Dexterity raise your parry strength without a shield, and much more while Riposte is active.\n" +
            "\n" +
            "<color=orange>REPAIR</color>\n" +
            "<color=yellow>Sit and press Seismic Slash</color> to repair an equipped one-handed blade.\n" +
            "It goes on by itself until the item is whole; stand up or press it again to stop.\n" +
            "With yours whole, press it again to repair the same kind of item equipped by the nearest party member within 10 m who needs it: one member per press, at your cost.\n" +
            "Needs the Rested effect and 15s without dealing or taking damage, with no enemy noticing you.\n" +
            "Each second of Rested spent, plus 3 stamina, restores 0.5 durability, up to 2.5 at Discipline 100. Dexterity lowers this stamina cost by up to 30%.\n" +
            "It has no cooldown. Rested is not renewed by a fire during the repair.\n" +
            "\n" +
            "<color=orange>ATTRIBUTES</color>\n" +
            "An ability that names a class skill and an attribute is at its best with both at 100; each counts for half.\n" +
            "<color=#8CE07A>Dexterity</color> reduces ability stamina costs and <color=#8CE07A>Intellect</color> reduces ability cooldowns, both by up to 50% at 100 points.",
        ["VL_Rogue"] =
            "<color=orange>ROGUE</color>\n" +
            "Offering: <color=yellow>Onyx Gemstone</color>\n" +
            "\n" +
            "<color=orange>ABILITIES</color>\n" +
            "<color=#8CE07A>Poison Bomb</color> <color=#A8A8A8>- Alteration, Specializing</color>\n" +
            "Area poison.\n" +
            "<color=#7FC8FF>40 stamina | 30s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Smoke Bomb</color> <color=#A8A8A8>- Illusion</color>\n" +
            "Use Poison Bomb while crouching to make enemies lose track of you.\n" +
            "<color=#7FC8FF>10 stamina | Same cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Backstab</color> <color=#A8A8A8>- Discipline, Specializing</color>\n" +
            "Moves behind the creature you aim at and strikes with your weapon.\n" +
            "<color=#7FC8FF>25 stamina | 20s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Fade</color> <color=#A8A8A8>- Illusion</color>\n" +
            "Marks your position; use it again during the cooldown to return there from up to 50m.\n" +
            "<color=#7FC8FF>10 stamina | 15s cooldown</color>\n" +
            "The first return of each mark gives 1 trick charge.\n" +
            "\n" +
            "<color=#8CE07A>Trick charges</color>\n" +
            "You gain 1 every 20s.\n" +
            "- The maximum is 1, up to 16 with Discipline and Dexterity.\n" +
            "They pay for the three tricks below, which cost no stamina:\n" +
            "\n" +
            "<color=#8CE07A>Pickpocket</color>\n" +
            "Your first melee hit on a creature always steals coins if you have a charge.\n" +
            "- Fight unarmed, with fist weapons, or with a single one-handed weapon and an empty off-hand.\n" +
            "- Creatures with more health carry more coins, and critical chance improves the amount.\n" +
            "- Robbing a creature that is already alerted gives a third less.\n" +
            "- Each creature can be robbed once.\n" +
            "\n" +
            "<color=#8CE07A>Throwing Dagger</color> <color=#A8A8A8>- Discipline, Dexterity</color>\n" +
            "<color=yellow>Block + attack</color>.\n" +
            "\n" +
            "<color=#8CE07A>Double jump</color>\n" +
            "Jump again in the air.\n" +
            "\n" +
            "<color=orange>PASSIVES</color>\n" +
            "<color=#8CE07A>Venom</color> <color=#A8A8A8>- Alteration, Specializing</color>\n" +
            "Hits with one or two knives add poison damage, which grows with your level, Alteration and Specializing and adds up with each hit.\n" +
            "- The poison of Poison Bomb adds up too.\n" +
            "- Knives also gain up to 60% damage from level 30 to 100.\n" +
            "\n" +
            "<color=#8CE07A>Light Feet</color> <color=#A8A8A8>- Discipline, Dexterity</color>\n" +
            "You move 50% faster while sneaking, up to 200% faster with Discipline and Dexterity.\n" +
            "\n" +
            "<color=#8CE07A>Soft Landing</color>\n" +
            "You take 40% less fall damage, up to 80% less at 100 Dexterity.\n" +
            "\n" +
            "<color=#8CE07A>Dual Daggers</color>\n" +
            "Attacks with two one-handed Knives equipped cost 30% less stamina.\n" +
            "\n" +
            "<color=orange>ATTRIBUTES</color>\n" +
            "An ability that names a class skill and an attribute is at its best with both at 100; each counts for half.\n" +
            "<color=#8CE07A>Dexterity</color> reduces ability stamina costs and <color=#8CE07A>Intellect</color> reduces ability cooldowns, both by up to 50% at 100 points.",
        ["VL_Priest"] =
            "<color=orange>PRIEST</color>\n" +
            "Offering: <color=yellow>Topaz Gemstone</color>\n" +
            "\n" +
            "<color=orange>ABILITIES</color>\n" +
            "<color=#8CE07A>Heal</color> <color=#A8A8A8>- Alteration, Endurance</color>\n" +
            "Immediate nearby heal that also removes burning, poison, cold, wet and smoke from everyone, followed by one weaker pulse per second while held.\n" +
            "<color=#7FC8FF>25 stamina to start plus 25 stamina per second | 30s cooldown</color>\n" +
            "- <color=yellow>Block + Heal</color> crafts a Spirit Binding Vial from 1 Bone Fragments.\n" +
            "- The vial has its own 600s cooldown, shown as Spirit Vial Cooldown, reduced by Intellect and Alteration to 150s. It does not block your abilities.\n" +
            "- Resurrecting a fallen group member uses a vial. Without one, you spend 420s of your Rested effect instead, with no material and no cooldown.\n" +
            "- Intellect and Alteration lower this Rested cost by up to 30% each, to 168s with both at 100.\n" +
            "\n" +
            "<color=#8CE07A>Purge</color> <color=#A8A8A8>- Evocation and Alteration, Endurance</color>\n" +
            "Nearby fire/spirit damage and ally healing.\n" +
            "<color=#7FC8FF>20 stamina | 15s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Sanctify</color> <color=#A8A8A8>- Evocation, Endurance</color>\n" +
            "Area fire, spirit and blunt strike.\n" +
            "<color=#7FC8FF>20 stamina | 45s cooldown</color>\n" +
            "\n" +
            "<color=orange>PASSIVES</color>\n" +
            "<color=#8CE07A>Holy Weapon</color> <color=#A8A8A8>- Discipline, Vigour</color>\n" +
            "Hits with clubs and maces add 25% to 50% of their damage as spirit damage, growing with Discipline and Vigour.\n" +
            "It only hurts the undead and a few others.\n" +
            "\n" +
            "<color=#8CE07A>Dying Light</color> <color=#A8A8A8>- Vigour</color>\n" +
            "A fatal hit leaves you at 1 Health instead.\n" +
            "<color=#7FC8FF>900s cooldown, down to 600s with Vigour</color>\n" +
            "\n" +
            "<color=orange>ATTRIBUTES</color>\n" +
            "An ability that names a class skill and an attribute is at its best with both at 100; each counts for half.\n" +
            "<color=#8CE07A>Dexterity</color> reduces ability stamina costs and <color=#8CE07A>Intellect</color> reduces ability cooldowns, both by up to 50% at 100 points.",
        ["VL_Enchanter"] =
            "<color=orange>ENCHANTER</color>\n" +
            "Offering: <color=yellow>Garnet Gemstone</color>\n" +
            "\n" +
            "<color=orange>ABILITIES</color>\n" +
            "<color=#8CE07A>Weaken</color> <color=#A8A8A8>- Alteration, Specializing</color>\n" +
            "Enemies in the area move 20% to 30% slower and deal 15% to 30% less damage, and hitting them returns stamina.\n" +
            "<color=#7FC8FF>15 stamina | 60s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Charm</color> <color=#A8A8A8>- Illusion, Specializing</color>\n" +
            "The target fights for you for 15s to 30s.\n" +
            "<color=#7FC8FF>20 stamina | 60s cooldown</color>\n" +
            "- Hitting it ends the charm.\n" +
            "- After the time runs out it is immune for a while.\n" +
            "\n" +
            "<color=#8CE07A>Zone Charge</color> <color=#A8A8A8>- Abjuration, Endurance</color>\n" +
            "Grants you and nearby allies the buff of the current biome for 600s or more.\n" +
            "- Every ally gets it with your strength, which grows with your level, Abjuration and Endurance.\n" +
            "<color=#7FC8FF>15 stamina to start plus 15 stamina per second while held | 600s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Biome buffs</color>\n" +
            "The damage of a biome buff is at most 20% of the hit.\n" +
            "- <color=#8CE07A>Meadows</color>: Carry weight, health regeneration, healing from damage dealt.\n" +
            "- <color=#8CE07A>Black Forest</color>: Shelter anywhere, chance to crit or steal coins, reflects melee damage.\n" +
            "- <color=#8CE07A>Swamp</color>: Poison damage and resistance, keeps you dry.\n" +
            "- <color=#8CE07A>Mountain</color>: Frost damage and resistance, no cold.\n" +
            "- <color=#8CE07A>Plains</color>: Faster movement, dodges cost 20% to 60% less stamina, hits can reduce ability cooldowns.\n" +
            "- <color=#8CE07A>Ocean</color>: Spirit damage, physical resistance, stronger block, faster swimming.\n" +
            "- <color=#8CE07A>Mistlands</color>: Lightning damage and resistance, Eitr regeneration.\n" +
            "- <color=#8CE07A>Ashlands</color>: Fire damage and resistance, light.\n" +
            "- <color=#8CE07A>Deep North</color>: No slipping or deep snow slowdown; one fatal hit consumes it and leaves you at 1 Health.\n" +
            "\n" +
            "<color=#8CE07A>Zone Shock</color> <color=#A8A8A8>- Alteration, Specializing</color>\n" +
            "<color=yellow>Block + Zone Charge</color> consumes an active biome buff, even during cooldown, to release damage proportional to its remaining time.\n" +
            "With no biome buff and the ability on cooldown, it consumes a Thunderstone to clear the ability cooldowns of players within 60m.\n" +
            "\n" +
            "<color=#8CE07A>Armor enchantment</color> <color=#A8A8A8>- Abjuration, Endurance</color>\n" +
            "<color=yellow>Block + Weaken</color> cycles Flame (heals, resists magic), Ice (resists physical damage, slows attackers), Thunder (counters hits) and none.\n" +
            "\n" +
            "<color=#8CE07A>Weapon enchantment</color> <color=#A8A8A8>- Evocation, Specializing</color>\n" +
            "<color=yellow>Block + Charm</color> cycles Flame, Ice, Thunder and none.\n" +
            "- Hits add that element, up to 30% of the hit, and build a chance to burst, at most once every 6s.\n" +
            "- A burst damages enemies, restores health, Eitr or stamina to nearby allies and cuts the time left on their ability cooldowns by 10%.\n" +
            "\n" +
            "<color=orange>REPAIR</color>\n" +
            "<color=yellow>Sit and press Zone Charge</color> to repair an equipped staff.\n" +
            "It goes on by itself until the item is whole; stand up or press it again to stop.\n" +
            "With yours whole, press it again to repair the same kind of item equipped by the nearest party member within 10 m who needs it: one member per press, at your cost.\n" +
            "Needs the Rested effect and 15s without dealing or taking damage, with no enemy noticing you.\n" +
            "Each second of Rested spent, plus 3 stamina, restores 0.5 durability, up to 2.5 at Alteration 100. Dexterity lowers this stamina cost by up to 30%.\n" +
            "It has no cooldown. Rested is not renewed by a fire during the repair.\n" +
            "\n" +
            "<color=orange>ATTRIBUTES</color>\n" +
            "An ability that names a class skill and an attribute is at its best with both at 100; each counts for half.\n" +
            "<color=#8CE07A>Dexterity</color> reduces ability stamina costs and <color=#8CE07A>Intellect</color> reduces ability cooldowns, both by up to 50% at 100 points.",
        ["VL_Monk"] =
            "<color=orange>MONK</color>\n" +
            "Offering: <color=yellow>Amethyst Gemstone</color>\n" +
            "Fight unarmed.\n" +
            "\n" +
            "<color=orange>ABILITIES</color>\n" +
            "<color=#8CE07A>Chi</color>\n" +
            "Unarmed hits and full blocks give 1 Chi.\n" +
            "- The maximum is 8, up to 38 with Discipline and Dexterity.\n" +
            "- You lose 1 Chi for every 15s without gaining or spending any.\n" +
            "\n" +
            "<color=#8CE07A>Chi Strike / Meteor Punch</color> <color=#A8A8A8>- Discipline, Dexterity</color>\n" +
            "Weapon-based chi attack.\n" +
            "<color=#7FC8FF>3 Chi, no direct stamina, and it returns some stamina | 1s cooldown</color>\n" +
            "- In the air it becomes Chi Slam, an area impact that is stronger from higher up.\n" +
            "- A Chi ability gives back 1 Chi at most, no matter how many enemies it hits.\n" +
            "\n" +
            "<color=#8CE07A>Flying Kick</color> <color=#A8A8A8>- Discipline, Dexterity</color>\n" +
            "Repeated unarmed hits.\n" +
            "<color=#7FC8FF>20 stamina | 6s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Chi Blast / Psi Bolt</color> <color=#A8A8A8>- Discipline, Vigour</color>\n" +
            "A projectile that is stronger the more Chi you hold.\n" +
            "<color=#7FC8FF>At least 1 Chi, no direct stamina | 1s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Surge</color> <color=#A8A8A8>- Discipline, Vigour, Dexterity</color>\n" +
            "<color=yellow>Block + Chi Blast</color> spends Chi over time to heal you, more with Vigour, and move faster, more with Dexterity.\n" +
            "\n" +
            "<color=#8CE07A>Chi Power Up</color>\n" +
            "<color=yellow>Block + Chi Strike</color> spends 80% of maximum stamina for 1 Chi.\n" +
            "- After three uses, wait 120 seconds.\n" +
            "- It works while Chi Strike is on cooldown.\n" +
            "\n" +
            "<color=orange>PASSIVES</color>\n" +
            "<color=#8CE07A>Iron Fist</color>\n" +
            "Bare-handed damage is 80% blunt and 20% spirit and grows with your level, Unarmed and Discipline.\n" +
            "- Fist weapons hit harder than bare hands: they gain up to 40% damage from level 30 to 100, plus 30% of each hit as spirit damage, which only hurts the undead and a few others.\n" +
            "- Discipline and Dexterity also raise your unarmed block.\n" +
            "\n" +
            "<color=orange>ATTRIBUTES</color>\n" +
            "An ability that names a class skill and an attribute is at its best with both at 100; each counts for half.\n" +
            "<color=#8CE07A>Dexterity</color> reduces the Flying Kick stamina cost and <color=#8CE07A>Intellect</color> reduces ability cooldowns, both by up to 50% at 100 points.",
        ["VL_Shaman"] =
            "<color=orange>SHAMAN</color>\n" +
            "Offering: <color=yellow>Humite Gemstone</color>\n" +
            "\n" +
            "<color=orange>ABILITIES</color>\n" +
            "<color=#8CE07A>Spirit Shock / Spirit Bomb</color> <color=#A8A8A8>- Evocation, Specializing, Endurance</color>\n" +
            "Nearby lightning/spirit damage and spirit drain.\n" +
            "<color=#7FC8FF>15 stamina | 30s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Chain Healing</color> <color=#A8A8A8>- Alteration, Endurance, Specializing</color>\n" +
            "<color=yellow>Block + Spirit Shock</color> heals allies within 20m or more, players and the most wounded first, 30% less for each one after the first.\n" +
            "<color=#7FC8FF>20 stamina | 30s cooldown shared with Spirit Shock</color>\n" +
            "\n" +
            "<color=#8CE07A>Shell</color> <color=#A8A8A8>- Abjuration, Endurance</color>\n" +
            "You and your allies take 40% to 80% less elemental damage and 10% to 20% less physical damage, and add 10 to 60 spirit damage to every hit, which only hurts the undead and a few others, for 25s to 55s.\n" +
            "<color=#7FC8FF>25 stamina | 120s cooldown</color>\n" +
            "- <color=yellow>Block + Shell</color> crafts a Spirit Binding Vial from 1 Thunderstone.\n" +
            "- The vial has its own 600s cooldown, shown as Spirit Vial Cooldown, reduced by Intellect and Alteration to 150s. It does not block your abilities.\n" +
            "- Resurrecting a fallen group member uses a vial. Without one, you spend 420s of your Rested effect instead, with no material and no cooldown.\n" +
            "- Intellect and Alteration lower this Rested cost by up to 30% each, to 168s with both at 100.\n" +
            "\n" +
            "<color=#8CE07A>Enrage</color> <color=#A8A8A8>- Alteration, Endurance</color>\n" +
            "You and your allies move 20% to 45% faster and regenerate 5 to 10 stamina per second, for 16s to 36s.\n" +
            "<color=#7FC8FF>25 stamina | 60s cooldown</color>\n" +
            "- Shell also fills the stagger bar 15% to 30% less, so a block takes more hits to break.\n" +
            "- Shell and Enrage have your strength on every ally, not theirs.\n" +
            "\n" +
            "<color=#8CE07A>Water Glide</color>\n" +
            "<color=yellow>Hold jump</color> on the water to glide over it.\n" +
            "<color=#7FC8FF>18 stamina per second</color>\n" +
            "\n" +
            "<color=orange>PASSIVES</color>\n" +
            "<color=#8CE07A>Windfury</color> <color=#A8A8A8>- Evocation, Specializing</color>\n" +
            "Melee weapon hits have a 5% chance, up to 24% with Evocation and Specializing, to strike two more times for 40% to 120% of the damage each.\n" +
            "- It recharges in 6s, or at once when a creature dies within 10m or you cast Spirit Shock.\n" +
            "- Each Windfury has a 25% chance to make Spirit Shock and Chain Healing ready again.\n" +
            "- It does not work unarmed.\n" +
            "\n" +
            "<color=#8CE07A>Spirit Guide</color>\n" +
            "A creature dying within 10m returns 25 stamina and cuts the time left on your ability cooldowns by 30%, with a 10% chance to clear them all.\n" +
            "\n" +
            "<color=orange>ATTRIBUTES</color>\n" +
            "An ability that names a class skill and an attribute is at its best with both at 100; each counts for half.\n" +
            "<color=#8CE07A>Dexterity</color> reduces ability stamina costs and <color=#8CE07A>Intellect</color> reduces ability cooldowns, both by up to 50% at 100 points.",
        ["VL_Valkyrie"] =
            "<color=orange>VALKYRIE</color>\n" +
            "Offering: <color=yellow>Sapphire Gemstone</color>\n" +
            "\n" +
            "<color=orange>ABILITIES</color>\n" +
            "<color=#8CE07A>Bulwark</color> <color=#A8A8A8>- Abjuration, Endurance</color>\n" +
            "Reduces the damage you take by 25%, up to 75% with Abjuration and Endurance.\n" +
            "<color=#7FC8FF>20 stamina | 60s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Leap / Impact</color> <color=#A8A8A8>- Discipline, Vigour</color>\n" +
            "Aerial area impact, stronger from higher up.\n" +
            "<color=#7FC8FF>25 stamina | 15s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Stagger</color> <color=#A8A8A8>- Discipline, Vigour</color>\n" +
            "Stagger wave with a radius of 3m to 6m.\n" +
            "<color=#7FC8FF>15 stamina | 20s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Shield charges</color>\n" +
            "Fully blocking a hit with a shield stores 1 charge. The maximum is 8, up to 20 with Discipline and Vigour.\n" +
            "They pay for the two abilities below, which cost no stamina:\n" +
            "\n" +
            "<color=#8CE07A>Harpoon Pull</color> <color=#A8A8A8>- Discipline, Endurance</color>\n" +
            "<color=yellow>Block + attack</color> spends 1 charge.\n" +
            "\n" +
            "<color=#8CE07A>Shield Release</color> <color=#A8A8A8>- Abjuration, Strength, Vigour</color>\n" +
            "<color=yellow>Block + Leap</color> with a shield spends every charge in a wave of frost and spirit damage, stronger with more charges.\n" +
            "\n" +
            "<color=orange>REPAIR</color>\n" +
            "<color=yellow>Sit and press Leap</color> to repair an equipped shield.\n" +
            "It goes on by itself until the item is whole; stand up or press it again to stop.\n" +
            "With yours whole, press it again to repair the same kind of item equipped by the nearest party member within 10 m who needs it: one member per press, at your cost.\n" +
            "Needs the Rested effect and 15s without dealing or taking damage, with no enemy noticing you.\n" +
            "Each second of Rested spent, plus 3 stamina, restores 0.5 durability, up to 2.5 at Discipline 100. Dexterity lowers this stamina cost by up to 30%.\n" +
            "It has no cooldown. Rested is not renewed by a fire during the repair.\n" +
            "\n" +
            "<color=orange>ATTRIBUTES</color>\n" +
            "An ability that names a class skill and an attribute is at its best with both at 100; each counts for half.\n" +
            "<color=#8CE07A>Dexterity</color> reduces ability stamina costs and <color=#8CE07A>Intellect</color> reduces ability cooldowns, both by up to 50% at 100 points.",
        ["VL_Ranger"] =
            "<color=orange>RANGER</color>\n" +
            "Offering: <color=yellow>Sulfur Gemstone</color>\n" +
            "\n" +
            "<color=orange>ABILITIES</color>\n" +
            "<color=#8CE07A>Power Shot</color> <color=#A8A8A8>- Discipline, Dexterity</color>\n" +
            "The next projectiles fly twice as fast and deal 1.15 x to 1.8 x damage.\n" +
            "<color=#7FC8FF>10 stamina for the buff, while normal shots still pay their weapon stamina | 60s cooldown</color>\n" +
            "<color=yellow>Block + Power Shot</color> crafts 20 Wood Arrows from 8 Wood.\n" +
            "\n" +
            "<color=#8CE07A>Shadow Stalk</color> <color=#A8A8A8>- Discipline, Dexterity</color>\n" +
            "A burst of speed, then faster sneaking while enemies cannot sense you crouched; attacking ends it.\n" +
            "<color=#7FC8FF>15 stamina | 45s cooldown</color>\n" +
            "\n" +
            "<color=#8CE07A>Shadow Wolf</color> <color=#A8A8A8>- Conjuration, Endurance</color>\n" +
            "Summons a companion.\n" +
            "<color=#7FC8FF>30 stamina | 600s cooldown</color>\n" +
            "- It keeps the name you give it.\n" +
            "- During the cooldown, press it again to heal a wounded wolf with Neck Tail, Boar, Deer or Lox Meat, Raw Fish or Sausages, for stamina that depends on the food.\n" +
            "- <color=yellow>Block + Shadow Wolf</color> dismisses it and shortens the cooldown, more for a healthy wolf.\n" +
            "\n" +
            "<color=orange>PASSIVES</color>\n" +
            "<color=#8CE07A>Marksman</color> <color=#A8A8A8>- Dexterity</color>\n" +
            "Bow shots and thrown spears have a 5% chance, up to 25% with Dexterity, to deal the weapon's full backstab bonus as a critical.\n" +
            "\n" +
            "<color=#8CE07A>Quick Draw</color>\n" +
            "For 3s after a dodge, your shots leave as if the bow was almost fully drawn.\n" +
            "\n" +
            "<color=#8CE07A>Survivalist</color>\n" +
            "Running costs 25% less stamina and you take 25% less poison damage.\n" +
            "\n" +
            "<color=orange>REPAIR</color>\n" +
            "<color=yellow>Sit and press Power Shot</color> to repair an equipped bow or crossbow.\n" +
            "It goes on by itself until the item is whole; stand up or press it again to stop.\n" +
            "With yours whole, press it again to repair the same kind of item equipped by the nearest party member within 10 m who needs it: one member per press, at your cost.\n" +
            "Needs the Rested effect and 15s without dealing or taking damage, with no enemy noticing you.\n" +
            "Each second of Rested spent, plus 3 stamina, restores 0.5 durability, up to 2.5 at Discipline 100. Dexterity lowers this stamina cost by up to 30%.\n" +
            "It has no cooldown. Rested is not renewed by a fire during the repair.\n" +
            "\n" +
            "<color=orange>ATTRIBUTES</color>\n" +
            "An ability that names a class skill and an attribute is at its best with both at 100; each counts for half.\n" +
            "<color=#8CE07A>Dexterity</color> reduces ability stamina costs and <color=#8CE07A>Intellect</color> reduces ability cooldowns, both by up to 50% at 100 points.",
    };

    private static readonly FieldInfo KnownTexts = AccessTools.Field(typeof(Player), "m_knownTexts");

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(Player), "OnSpawned"),
            prefix: new HarmonyMethod(typeof(LegendsMuninPatch), nameof(RemoveIntroduction)),
            postfix: new HarmonyMethod(typeof(LegendsMuninPatch), nameof(AfterSpawn)) { priority = Priority.Last });
        harmony.Patch(AccessTools.Method(typeof(Player), nameof(Player.ShowTutorial)),
            prefix: new HarmonyMethod(typeof(LegendsMuninPatch), nameof(Update)));
    }

    // Dekas checks for its introduction by reference, so every spawn adds another copy.
    // Drop the previous one here; its OnSpawned postfix adds it back once.
    private static void RemoveIntroduction() =>
        Tutorial.instance?.m_texts?.RemoveAll(tutorial => tutorial?.m_name == "Valheim_Legends");

    private static void AfterSpawn(Player __instance)
    {
        Update();
        if (__instance == Player.m_localPlayer) RefreshCompendium(__instance);
    }

    // The game saves a text in the character when it is first read and never replaces it.
    private static void RefreshCompendium(Player player)
    {
        if (Tutorial.instance?.m_texts == null || KnownTexts?.GetValue(player) is not Dictionary<string, string> known) return;
        foreach (var tutorial in Tutorial.instance.m_texts)
        {
            if (tutorial?.m_label != null && Texts.TryGetValue(tutorial.m_name, out var value) &&
                known.ContainsKey(tutorial.m_label))
                known[tutorial.m_label] = value;
        }
    }

    private static void Update()
    {
        if (Tutorial.instance?.m_texts == null) return;
        foreach (var tutorial in Tutorial.instance.m_texts)
        {
            if (tutorial != null && Texts.TryGetValue(tutorial.m_name, out var value))
                tutorial.m_text = value;
        }
    }
}
