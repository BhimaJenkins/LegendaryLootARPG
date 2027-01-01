# Legendary Loot and ARPG

A Diablo-style ARPG overhaul for Valheim, in four parts: affix loot, vendors and bounties, enemy scaling, and world
events. Controller friendly: every effect is a passive or a proc, with no extra keybinds. Multiplayer: required on
the server and every client; the server's settings and data files are synced to all players.

**This is a beta (0.0.x).** Expect balance changes; your feedback shapes them.

## Now with Classes!

The Warrior and the Hunter are here, with talent trees, class resources and abilities. Their trainers wait beside
the spawn stones in every world. Like the rest of the mod, the whole class UI is built for controllers as well as
mouse and keyboard. [More below](#classes).

## New: inventory overhaul

No need for another inventory mod. One more bag row for every boss you defeat, an equipment panel for your gear,
The Bag of Holding for all your crafting materials, bigger stacks and lighter items if you want them. [More below](#inventory).

![The Legendary Loot and ARPG game loop: get work from the vendors, venture forth, sell your spare gear, and craft magic gear of your own](https://raw.githubusercontent.com/BhimaJenkins/LegendaryLootARPG/main/assets/gameloop.jpg)

## New items

<img src="https://raw.githubusercontent.com/BhimaJenkins/LegendaryLootARPG/main/assets/BagofHolding_ReadME_pad.png" alt="Bag of Holding" width="224" align="left">

### THE BAG OF HOLDING
*Stop playing the inventory management mini-game and keep playing the actual game!*

(Sold by Haldor, 250g)

Do you have too many gear mods that add countless amounts of new resources? Haldor has the solution for you! The Bag of Holding holds an infinite amount of all of your crafting materials as a count so your inventory doesn't fill up after a short journey!


- Materials you pick up, or take all from a chest, go straight in, from any mod. Ores, metals and anything else that can't go through portals stay out, and so do coins and valuables (so you can still sell them).
- Workbenches, forges, building, upgrades, fuel, kilns, windmills, spinning wheels and cooking stations use what's inside, Add all (LS + X) included.
- Use it to look inside: click a material (A) to take a stack, right-click (X) to choose how many, ctrl-click for all of it. With a chest open, what you take goes into the chest. Drop materials on it to store them, or use Store all (RS). Pickups can be turned off from there (View).
- It's an item: put it in a chest, drop it, hand it to a friend, or lose it in your grave; the materials go with it. What's inside weighs nothing (take it out and it weighs as usual), with no limit on how much it holds.

<br clear="left">

---

<img src="https://raw.githubusercontent.com/BhimaJenkins/LegendaryLootARPG/main/assets/BogWitchBrew_ReadME_pad.png" alt="Bog Witch Brew" width="224" align="left">

### THE BOG WITCH BREW
*In the heat of combat and don't want to rifle through your inventory to find the right mead? Use the Bog Witch Brew and mainline those Meads!*

(Sold by the Bog Witch, 200g)

Use it to drink one of every kind of mead you carry at once. Any you can't drink right now (already active, or you're at full health) are skipped. The flask refills itself, so one lasts forever.

<br clear="left">

---

<img src="https://raw.githubusercontent.com/BhimaJenkins/LegendaryLootARPG/main/assets/Leftovers_ReadME_pad.png" alt="The Leftovers" width="224" align="left">

### THE LEFTOVERS
*Because your furry buddies deserve the good stuff!*

(Sold by Hildir, 200g)

Use it to feed your Hunter pets 2 raw foods from your bag (raw meat, fish, any food that cooks on a cooking station); they heal 40% of their health over 10 seconds. One-minute cooldown. It isn't used up.

<br clear="left">

## Loot

Enemies drop weapons, armor and trinkets with random affixes in six tiers:

| Tier | Color | Affixes |
| --- | --- | --- |
| Uncommon | Green | 1 |
| Magic | Blue | 2 |
| Rare | Yellow | 3 |
| Epic | Purple | 4 |
| Legendary | Orange | 4 (highest values) |
| Unique | Gold | 1 named power + 4 at Legendary values |

- Every drop shows a beam of light in its tier color. Crafted gear rolls too. Loot is personal for a while, so friends
  don't snatch each other's drops.
- Over 50 Uniques with named powers (Windforce, Thunderstroke, the One-Eyed King and more), each limited to the items
  it suits. Uniques have three times the durability.
- Tier odds rise with the biome and with the stars of what you kill.
- Dungeon and treasure chests can hold gear too: the first time you open one, it rolls like two enemies from its biome.

![Three Unique tooltips: Mistcloak, Thunderstroke and Galdr Focus](https://raw.githubusercontent.com/BhimaJenkins/LegendaryLootARPG/main/assets/uniques.jpg)

## Vendors, gold and bounties

![Sell your gear: sell your magic gear to any vendor, controller friendly too](https://raw.githubusercontent.com/BhimaJenkins/LegendaryLootARPG/main/assets/sellyourgear_card.png) ![Try your luck: gamble on mystery gear, or spend your coin on consumables](https://raw.githubusercontent.com/BhimaJenkins/LegendaryLootARPG/main/assets/tryyourluck_card.png)

- Sell gear to Haldor, Hildir and the Bog Witch for gold, and everything else (resources, food, plain gear) for
  silver: 1 silver each, 10 silver to a gold coin. Each sells gear of its own types (from the biomes you've
  reached and recipes you know): daily specials, a once-a-day Mystery item, a reroll, and a Unique gamble.
- A **Quests** tab at each vendor: Haldor's bounties (hunts and camps in Normal, Hard and Very Hard), Hildir's delves
  (a glowing creature near a dungeon's entrance carries what you seek; cleared dungeons fill back up) and the Bog
  Witch's trophy turn-ins. Each vendor has a set board each day.
- Two buildable vendor stalls: Boogie's Bar (meads and dishes) and Grillo's General Store (arrows, bolts, bombs).
![Boogie's Bar sells food and drinks once you know the recipes; Grillo's General Store sells the consumables you've discovered](https://raw.githubusercontent.com/BhimaJenkins/LegendaryLootARPG/main/assets/newnpcs.jpg)

## Enemy scaling

- Creatures roll 0-5 stars (capped by biome), growing tougher and larger, and get affixes from their stars on:
  effects like Quick, Armored, Rending, Leeching or Splitting, and elemental infusions with a ground aura.
- **Unique enemies**: rare gold, liquid-metal elites with a boss affix (Reflective, Mending, Summoner, Elementalist,
  Enraged, Twin, Black Hole). One appears every 20-40 minutes you spend outside bases, and 1-3 guard each dungeon.
  Better loot.
- **Bosses** roll stars too (shown on the boss bar, with their health in numbers): +20% health and +15% damage per
  star, plus boss affixes and normal affixes by stars: 0 stars 1 + 1, 1 star 1 + 2, 2 stars 2 + 2, 3 stars 2 + 3.
- More health for each extra player nearby (config).
- **Difficulty** (`5 - Enemies / Difficulty`): Normal, Hard, Very Hard or Hel.

  | Difficulty | Extra-star rolls | Fewest stars | Biome star caps | Unique enemies |
  | --- | --- | --- | --- | --- |
  | Normal | 20% each (+2% per boss) | 0 | Meadows 2, Black Forest 3, Swamp 4, then 5 | 1x |
  | Hard | 50% more likely | 0 | +1 (max 5) | 1.5x |
  | Very Hard | 50% more likely | 1 | +1 (max 5) | 2x |
  | Hel | twice as likely | 2 | +1 (max 5) | 3x |

  | Boss stars | 0★ | 1★ | 2★ | 3★ |
  | --- | --- | --- | --- | --- |
  | Normal | 75% | 19% | 6% | – |
  | Hard | 25% | 70% | 5% | – |
  | Very Hard | – | 25% | 60% | 15% |
  | Hel | – | – | 20% | 80% |

## Night

From dusk to dawn the creatures of Valheim grow stronger: 30% more damage and health. Their gear drops are better too:
higher tiers and Unique items are more likely.

## World events

Blue circles appear on the map near each player; you find out what each is when you walk in. A countdown on the map
shows when the next ones appear.

- **Horde**: survive three waves. **Champion Hunt**: slay a unique enemy and its escorts. **Ambush**: it springs when
  you step in.
- **Shrine**: touch it for 5 minutes of Fury, Swiftness or Fortune.
- **Defend**: keep the Shrine of Protection alive through three waves of raiders.
- **Boss** (rare): a weaker copy of a boss, with a rich reward chest.
- Everyone who takes part gets their own reward chest, marked with a pulsing ping on their map until it's emptied.
- **Hunted**: away from your base, something may come looking for you: a pack of the biome's creatures, or a lone
  **Apex Predator** (two stars stronger, with much better odds of a Unique). Kill them all for a reward chest. No map
  circle, no timer: you won't see it coming.

## Classes

Pick a class at its trainer and level it up to 60. Each class has its own talent tree, resource and abilities. The
Warrior, the Hunter, the Mage (both sides) and the Rogue (its Assassin side; the Swashbuckler comes later) are
playable now.

**Fully controller friendly.** Every class screen works with a controller as well as mouse and keyboard: the talent
tree (left stick to move, A to add a point, X to remove one, Y to confirm, LB for the class info page, B to close),
the trainer, pet choice, the Character Sheet and the XP bar. Your class ability is one button (RT on a controller),
and talents trigger from your normal attacks and blocks.

![The class info pages: Warrior, Hunter, Mage and Rogue](https://raw.githubusercontent.com/BhimaJenkins/LegendaryLootARPG/main/assets/classes.jpg)

- **Warrior**: a front-line fighter with big weapons or a shield wall. Weapon Master or Shieldwall. Builds **Wrath**
  in combat (it drains once the fight is over) and spends it at 50 or 100 on **Blitz**, a flurry of strikes, or
  **Unbroken**, which cuts the damage you take and keeps enemies on you.
- **Hunter**: a ranged fighter with a pet that's always at their side. Marksman or Tamer & Survivalist. Builds
  **Instinct** and spends it on **Hawkeye** (faster draws, piercing arrows) or **Call of the Wild** (your pets
  hit harder and two spirit wolves join the fight). Choose your pet at your trainer; you unlock more as you beat
  bosses. Your pet guards you: it goes for enemies near you (the one closest to you first), holds the fight while
  you're within 25 m, then comes back. It follows you into dungeons and through portals, and you can walk
  through it (it never blocks you).
- **Mage**: a spellcaster with elemental staffs (Elementalist) or blood magic and summons (Seidr). Spending Eitr,
  or health on blood magic, builds **Ether** (it drains once the fight is over), spent on **Tempest**: for 8 s your
  spells cost no Eitr and cast 30% faster, or **Army of the Dead**: your summons heal to full and hit 30% harder for
  15 s, and two skeletons rise to fight beside you. Seidr's **Blood Pact** gives you a skeleton that always fights
  beside you, growing stronger (and glowing in each boss's colour) with every boss you beat; its talents raise every
  summon you own, the game's Dead Raiser skeletons included: more health and damage, **Thrall Master** (one more
  summon), **Death's Echo** (a fallen summon bursts), **Hex**, **Soul Harvest** and **Lord of Darkness**, which
  doubles your summons for 5 minutes. Elementalist talents include an **Eitr Shield** that takes damage before
  your health (growing into a **Static Shield** that strikes back with lightning), **Attunement** (hit an enemy with
  fire then frost, or frost then fire, to shatter it), **Overload**, **Arcane Surge** and **Spell Echo**. Talents that
  go off show a pop-up over your head, with sounds and icons by the Ether bar; tune the pop-ups in `proctext.yml`.
- **Rogue**: a knife-wielding killer (Assassin) or a swashbuckling duelist (Swashbuckler, coming in a later build).
  Crits, sneak attacks, hits from behind and perfect dodges build up to 5 **combo points** (shown as five circles),
  kept until you spend them on **Shadow Dance**: you turn to shadow and vanish for 2 s + 1 s per point, and every hit
  deals double damage and gives back stamina. Assassin talents include **Ambush** (sneak attacks hit harder and
  stagger), **Bleed Out**, **Shadowstep** (a perfect dodge hides you), **Death Mark**, **Vanish** (escape when you're
  low) and **Assassinate** (a sneak attack finishes a wounded enemy). The shadow effects are tunable in `auras.yml`
  (`lla-aura` shows them on you).
- **Trainers by the spawn stones.** In every world, the class trainers stand beside the stone circle
  where you start, and the map pings them the first time each character comes by. You can also build a trainer
  for free from the hammer's Misc tab (any class you've played, or any if you have no class yet). At a trainer you
  become a class, train your next level for gold once its XP is banked, reset your talents and sell gear.
- **Talents**: two specializations per class, each a chain of class bonuses, minor talents (up to 5 points each)
  and named major talents. You get 60 talent points by level 60. Open the tree with K, with the left stick while
  your inventory grid has focus, with the talent button under your weight, or at your trainer. LB or Tab shows the
  class info page.
- **XP**: kills give XP by the creature's home biome (never above the biome it died in, except raid and event creatures) and stars (bosses give more). Everyone within 30 m of a kill
  gets the full XP. Bounties, delves and won world events give XP too. Each class keeps its own level and XP.
- The Character Sheet (top of the Compendium) shows your class, specialization and every bonus your talents give.
- Each class adds skill levels (on top of your real skill, past 100 like +skill gear) and some health, stamina or
  Eitr.
- **Armor training**: each class is trained in some armor. The Warrior wears heavy and medium armor, the Mage mage
  robes and medium armor, the Hunter and the Rogue medium armor. A helmet, chest or legs piece outside your training counts for
  half its armor (its tooltip says so). Mage armor is anything that gives Eitr regen, heavy armor slows you, medium is
  the rest; affixes don't change it (root armor counts as medium). `lla-armor` lists what you're wearing. Set in
  `classes.yml` (`armor`); `armorWeights` there sets any armor's weight by name, for modded sets that land wrong.
- Classes are on by default; turn off `6 - Classes / Enabled` to play without them (your class and XP are kept).
- `classes.yml` holds the classes, XP and levels; `talents.yml` the talent trees. Talent icons are PNGs in
  `textures/talents` (white on transparent, named by talent: `H-A.png`, `W-AM2.png`...); replace any with your own.

![The Warrior, Hunter and Rogue talent trees](https://raw.githubusercontent.com/BhimaJenkins/LegendaryLootARPG/main/assets/classtalents.jpg)

## Inventory

All of it is under `7 - Inventory` in the config, with a switch to turn the whole thing off.

- **More bag rows:** one more row for each boss defeated in the world, up to the game's maximum of 9. You can also add
  rows without killing bosses (Extra rows). Rows bought from Haldor still count.
- **Equipment panel** beside your bag, one row of four for each:
  - **Armor:** head, cape, chest and legs. What you wear sits here; drop a piece in to put it on, drag it out to take it off.
  - **Utility:** wear up to four at once (Megingjord and the Wishbone together, for example), but only one belt.
  - **Trinkets:** four slots for trinkets from other mods, one of them from vanilla Valheim, and at most two rings.
  - Hunter Legacy's quivers and Magic Supremacy's tomes are worn in their mods' own slots: one of them at a time.
  - **Food:** eat straight from here.
  - **Ammo:** bows and crossbows shoot from the first ammo slot that fits, then the next.
  - Fully controller friendly: move right from the bag's last column into the panel, and left to come back.
  - Steps aside when ExtraSlots or AzuExtendedPlayerInventory is installed.
- **The Bag of Holding** (Haldor, 250 gold): holds your crafting materials as counts. See [New items](#new-items).
- **Stack size multiplier:** up to 5x as many of an item in one stack (vanilla by default).
- **Item weight:** down to a tenth of every item's weight (vanilla by default).

## Also

- Recipe search above the crafting list. With a controller, press the right stick to type: Steam's keyboard in Big
  Picture / SteamOS, the mod's own on-screen keyboard elsewhere.

- **Add all:** hold LS (Left Shift on a keyboard) while you press Use on a kiln, smelter, furnace, windmill, spinning
  wheel, eitr refinery, campfire, torch or other fire to fill it as far as your bag allows. The charcoal kiln only
  takes plain Wood this way; other woods still go in one at a time.
- **Precise hammer removal:** the hammer highlights and removes the piece you point at, not a big invisible zone
  around a stall or the stone oven.
- The shop's own Sell button (the coin) sells only treasure, even in packs that give trophies, keys and boss items
  a sale value.

![Typing "bronz" into the recipe search with the mod's on-screen keyboard](https://raw.githubusercontent.com/BhimaJenkins/LegendaryLootARPG/main/assets/craftsearchbar.gif)

## Installing

Install with Gale, r2modman or Thunderstore Mod Manager: they also install its one dependency,
[ValheimModding-YamlDotNet](https://thunderstore.io/c/valheim/p/ValheimModding/YamlDotNet/). Installing by hand: copy
the `BhimaJenkins-LegendaryLootARPG` folder into `BepInEx/plugins/`, and install ValheimModding-YamlDotNet too.

## Configuration

- `BepInEx/config/BhimaJenkins.LegendaryLootARPG.cfg`: drop chance, Unique chance, drops from the next biome (off by
  default: gear stays in its biome), weapon/armor split, personal loot, light shafts, visuals, quests reset, enemy
  count (1x-3x), enemy multiplayer health, difficulty, the inventory features and more.
- `BepInEx/config/LegendaryLootARPG/`: the data files. Edit one on the server and it reloads straight away for everyone.
  - `affixes.yml`, `uniques.yml`, `powers.yml`: every affix and Unique, where they roll and their values.
  - `loot.yml`: drop chances, tier odds by biome, creature and material biomes, and Eitr for the early feasts.
  - `vendors.yml`: prices, what each vendor sells, and the stalls.
  - `quests.yml`: bounties, delves and trophy quests.
  - `enemies.yml`: stars, enemy affixes, unique enemies and bosses.
  - `events.yml`: world events, their creatures and rewards.
  - `classes.yml`: the classes, their starting bonuses, XP, levels and trainers.
  - `talents.yml`: the class talent trees.

A data file you haven't edited updates itself when the mod updates; one you've edited is left alone, so copy new
sections in from the defaults yourself.

### Modded weapons and magic schools

The early feasts (Meadows through Plains, and Sailor's Bounty) give some Eitr, so magic gear from other mods is usable
before the Mistlands. Change or remove them under `feastEitr` in `loot.yml`.

Items from other mods (Therzie's, WoW Weapons and so on) join the drop pool automatically. The mod sorts them by item type and skill, and places them in a biome by their recipe materials. If a mod adds a new magic school, add its skill name to `magicSkills` in `loot.yml` so its weapons count as staffs. If an item lands in the wrong biome, set it under `itemBiomes`.

### Tooltip look

- **Tooltip texture strength** (config): how much of the rocky texture shows in magic item tooltips.
- **Your own texture:** put `tooltip_texture.png` in the mod's `textures` folder. Draw it in greys (light = raised, dark = cracks); a tall canvas around 512x1024 works best because tooltips are tall. Only the pattern changes: the tier color, the fade from top to bottom, the glow and the frame stay the same.
- **Advanced:** `tooltip_background.png` replaces the whole background layer, including the fade.

## Testing commands (devcommands)

**Tab completion:** after a command, press Tab to fill in the word you're typing (tiers, biomes, affixes, Unique ids, creatures, enemy affixes, classes, events...) and again to cycle through the matches. With Server Devcommands installed, the options show in its autocomplete list instead.

Put a number first to repeat a command, up to 100 times: `lla-drop 20`, `lla-tier 10 rare`, `lla-unique 5 thunderstroke`, `lla-affix 10 echo`.

- `lla-drop [biome] [stars]`: roll one guaranteed drop, as if you'd killed a creature here.
- `lla-drop boss [biome]`: roll a boss drop.
- `lla-tier <Uncommon|Magic|Rare|Epic|Legendary|Unique> [biome]`: spawn an item of that tier.
- `lla-kill100 [biome] [stars]`: simulate 100 kills and count the drops by tier.
- `lla-affix <affix> [tier]`: spawn an item with that affix (default Legendary), e.g. `lla-affix echo`.
- `lla-unique <UniqueId> [item]`: spawn a specific Unique on a random item it fits, or on one whose name contains [item] (e.g. `lla-unique thunderstroke spear`).

Biome names: Meadows, BlackForest, Swamp, Mountain, Plains, Mistlands, AshLands, DeepNorth.

Enemies:

- `lla-enemy <stars> [count] [random affixes] <creature> [affix...]`: spawn affixed enemies, e.g. `lla-enemy 4 3 greydwarf fire-infused` (three 4-star Fire-infused Greydwarfs) or `lla-enemy 4 3 2 greydwarf` (three with 2 random affixes).
- `lla-uniqueenemy <creature> [stars] [boss affix] [affix]`: spawn a unique enemy, e.g. `lla-uniqueenemy greydwarf` (rolled like a natural one) or `lla-uniqueenemy draugr 3 twin quick`.
- `lla-uniqueenemy timer [seconds]`: show the overworld unique-enemy timer, or set it (e.g. `lla-uniqueenemy timer 5`).
- `lla-boss <boss> [stars] [affix...]`: spawn a boss with chosen stars and affixes, e.g. `lla-boss eikthyr 2 twin quick fire-infused`; with only a name it rolls like a natural one. Boss names: Eikthyr, gd_king, Bonemass, Dragon, GoblinKing, SeekerQueen, Fader.
- `lla-locations [text]`: list this world's location names containing the text, with counts, e.g. `lla-locations crypt`. Handy for the `locations` lists in `quests.yml`.
- `lla-delve`: inside a dungeon, place a delve chest at the deepest spot and report what was found.
- `lla-event [Horde|Champion|Ambush|Shrine|Defend|Boss]`: list the world events you know about, or place one 30 m ahead (host or single player).
- `lla-hunted [apex|normal]`: start a Hunted event on you now.
- `lla-armor`: your armor by piece, with what each counts for under your class's armor training.
- `lla-raids`: vanilla's raid clock and odds, your base value, and which raids you qualify for right now. With debug logging on, each vanilla raid check is also written to the log.
- `lla-chestpings [clear]`: list (or clear) your reward chest map pings.

Classes:

- `lla-class [Warrior|Hunter|none]`: show your class, or switch class.
- `lla-xp <amount>`: add class XP.
- `lla-train`: train your next level once its XP is banked (free, skipping the trainer).
- `lla-items <text>`: list item prefab names containing the text, e.g. `lla-items flametal`.
- `lla-summons`: your summons (Blood Pact, Army of the Dead, staff summons) with their health and damage, and the summon talent totals.
- `lla-speed`: shows where your attack speed comes from and logs each swing-speed change while you attack (run again to stop).
- `lla-pool <text>`: for each matching weapon or armor piece, which biome's drops it's in and why (its recipe's
  station and materials, a loot.yml entry, or no recipe), e.g. `lla-pool T9_`.
- `lla-level <level>`: set your class level.

## Compatibility

- **Keen Combat:** affix lines appear above Keen Combat's skill section, and weapon damage affixes feed the damage numbers Keen Combat shows.
- **Item and armor stands, chests, tombstones, trading:** the mod's data rides along with the item everywhere vanilla saves it.
- **Creatures from other mods** (Therzie's Monstrum and similar): they get stars, affixes and unique-enemy versions like vanilla creatures, as long as they spawn through the game's normal spawners. Star caps use the biome they're in, and their gear drops use the biome they die in. Listing them under `creatureBiomes` in `loot.yml` sets their home biome, which they never drop above wherever they die (raid and event creatures keep it everywhere). If a mod's passive creatures or summons shouldn't level up, add their prefab names to `excluded` in `enemies.yml`.
- **Don't use with mods that change the same systems.** These replace or fight over item affixes, loot drops or creature levels, and will break this mod, the other mod, or both:
  - EpicLoot (item affixes, tooltips, loot drops)
  - Jewelcrafting (item affixes and sockets)
  - CreatureLevelAndLootControl (creature stars, affixes and drops)
  - Any other mod that adds item rarities or affixes, or creature stars or affixes.
- **ExtraSlots and AzuExtendedPlayerInventory:** the equipment panel turns itself off so they keep your gear slots.
  The extra bag rows, stacks and weight still work.
- **Spawn That and other spawn-rule mods** are fine, but the levels they set are replaced by this mod's star roll.

## Credits

Many affixes are adapted from **EpicLoot** (RandyKnapp and contributors) and **Jewelcrafting** (Smoothbrain / blaxxun). Enemy scaling ideas come from **CreatureLevelAndLootControl** (Smoothbrain). Thank you for years of great mods.

Tooltip fonts: [Spectral SC](https://fonts.google.com/specimen/Spectral+SC) by Production Type and [Faculty Glyphic](https://fonts.google.com/specimen/Faculty+Glyphic), both under the SIL Open Font License (license files are in the fonts folder).

This mod bundles [ServerSync](https://github.com/blaxxun-boop/ServerSync) (MIT). It uses [YamlDotNet](https://github.com/aaubry/YamlDotNet) (MIT) through the shared ValheimModding-YamlDotNet package, which mod managers install with it.

Unique names inspired by Diablo and World of Warcraft belong to Blizzard Entertainment. This is a free fan mod, with no sales and no donations.

---

## For developers: building

1. Open `LegendaryLootARPG.csproj` in Visual Studio. NuGet restores the publicizer, YamlDotNet (compile only) and ILRepack.
2. If Valheim isn't in the default Steam folder, set `ValheimDir` at the top of the .csproj.
3. Build. The DLL goes straight to `Valheim/BepInEx/plugins/BhimaJenkins-LegendaryLootARPG/`, with ServerSync merged in. Install ValheimModding-YamlDotNet in your profile (the game needs it).

### Updating the data from the Sheet

1. In the Sheet, download it as `.xlsx`.
2. Run: `python Tools/export_sheet.py "Affix Master List.xlsx" Data/Defaults`. It needs `pip install openpyxl`.
3. The script lists anything it couldn't read, such as an unknown item type or a value that isn't a number.
4. Rebuild, or copy the new `.yml` files into `BepInEx/config/LegendaryLootARPG/` to test without rebuilding.

New installs get the defaults. Existing installs keep their config folder copies, so delete those to pick up new defaults.

### Powers (powers.yml)

What affixes and Uniques actually do lives in `powers.yml`: a trigger (on hit, on kill, when hit, on block, on parry, on a killing blow, every few seconds, or passive), optional conditions, and effects. The top of the file lists every trigger, condition and effect. Most new affixes and Uniques are a few lines there, with no code. An entry with a typo in a trigger, condition or effect name stays switched off, and the log says why.

### Adding an affix effect

An affix only rolls once its effect is coded and its ID is listed in `Effects/AffixEffects.cs`. That way players never get an affix that does nothing. Uniques work the same way through `Effects/UniqueEffects.cs`.
