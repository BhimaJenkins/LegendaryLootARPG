# Changelog

(Numbering restarted at 0.0.1 after 0.9.9. The history before the restart is in OLD_CHANGELOG.md on GitHub:
https://github.com/BhimaJenkins/LegendaryLootARPG/blob/main/OLD_CHANGELOG.md)

## 0.1.5
- **The Mage's Seidr side is here**: blood magic and summons, played like a small army.
  - **Blood Pact**: a skeleton always fights beside you (two with Thrall Master). It grows, and glows in each boss's
    colour, with every boss you beat; it rises again 10 s after it falls, keeps the name you give it, and guards you
    like the Hunter's pets.
  - **Army of the Dead** (the Seidr ability): your summons heal to full and deal +30% damage for 25 s, and two
    skeletons rise to fight beside you.
  - **Ether** also fills from health spent on blood magic (1 per 2) and from your summons' hits (4 each).
  - Talents for every summon you own, the game's Dead Raiser skeletons included: summon health and damage, Sanguine
    (cheaper blood magic), Thrall Master (one more summon from each staff), Dark Tithe, Necrotic Touch, Death's Echo
    (a fallen summon bursts for 200% of its hit), Bone Shield, Lingering Dead, Soul Harvest (every 10 kills, a free
    blood magic cast, shown by a HUD icon that counts your kills), Leech, Hex and Lord of Darkness (your summons
    double for 5 minutes).
  - Icons and sounds for Army of the Dead, Soul Harvest and Lord of Darkness; a Seidr hears its own cue when Ether fills.
- **Pets and summons** on the Character Sheet: your summon talent totals, then every pet, summon and follower with its
  health (and damage per hit where LLA sets it), including Keen Combat's Primal Rally and tamed animals. Their hover
  shows their health too, and `lla-summons` lists them in the console.
- **Every summon passes through players**: the Dead Raiser's skeletons, other mods' staff summons, Keen Combat's
  Primal Rally and skeleton staff, and tamed animals that follow you no longer block you (as Hunter pets already did).
- The Character Sheet no longer pulls you back to it from other Compendium pages.

## 0.1.4
- **Attack speed fixed with other attack speed mods.** Some weapons (a battleaxe in Savheim, whose WackysDatabase
  gives it its own attack speed) swung two to three times too fast with an Attack Speed affix: both mods sped the
  swing up whenever its speed changed, so each set the other off. LLA now adds its bonus only when a swing starts and
  when the animation itself changes speed, so both bonuses apply once. Attack speed also no longer builds up across
  combo swings or hits.
- `lla-speed`: shows where your attack speed comes from and logs every swing-speed change while you attack (run it
  again to stop).

## 0.1.3
- **Unbroken** (Warrior, Shieldwall): three glowing shields circle you while it lasts and spin away in a quick
  fade as the shield slam hits, and its buff shows in the top-right HUD with its own icon.
- **Counterblow!** pops over your head when a parry readies Counterblow (tune it in `proctext.yml`).
- The class info page's ability cards show each ability's own icon (`textures/talents/<class>-<A or B>-ability.png`,
  for example `W-B-ability.png` for Unbroken), falling back to the side's icon.
- README: the New items section's images no longer touch their text.

## 0.1.2
- **Add all shows on every station's hover** (`LS + X` with the button pictures), even in packs whose mods change
  the station's hover text.
- **Add all draws from your Bags of Holding**, after your inventory, like pressing X one at a time does. The kiln still
  only takes plain Wood.
- README: a New items section for the Bag of Holding, the Bog Witch Brew and the Leftovers.

## 0.1.1
- **Add all at stations:** hold LS (Left Shift on a keyboard) and press Use to fill a kiln, smelter, furnace, blast
  furnace, windmill, spinning wheel, eitr refinery, campfire, torch, hearth or other fire as far as your bag allows,
  ore and fuel alike. The hover text shows it. The charcoal kiln only takes plain Wood this way (core, fine and other
  woods still go in one at a time). `1 - General / Add all to stations`, with the controller button and key.
- **The shop's Sell button sells only treasure.** Some mod packs give trophies, keys and boss items a sale value, and
  the coin button (RS) sold those too. It now skips trophies, gear, food, keys, items that can't go through portals
  and anything used in a recipe or build piece. Amber, Amber Pearl, Ruby and Silver Necklace always sell; add more
  under `4 - Vendors / Always sellable`, or turn it off with `Sell button sells only treasure`.

## 0.1.0
- **No more bundled YamlDotNet.** LLA used to ship its own older copy of YamlDotNet, which loaded before the shared
  one and broke other mods built on it: in Savheim, Expand World Data failed, its custom biomes went missing and
  worlds wouldn't load. LLA now uses the shared ValheimModding-YamlDotNet package (installed with it by mod managers).
- **TradersExtended compatibility** (Savheim and other packs): its store window no longer takes over our class
  trainers, Boogie, Grillo, Haldor, Hildir and the Bog Witch; it steps aside for them and keeps working for every
  other trader.
- **Out-of-place creatures drop for where they died.** A creature's drops (and class XP) never come from a later biome
  than the one it died in: Savheim's Askvin in the Meadows drop Meadows gear, not Ashlands gear. Raid and event
  creatures (vanilla raids, our world events, Hunted) still drop their home biome's tier wherever they fight.
- **Precise hammer removal:** the hammer highlights and removes the piece you actually point at. Big invisible zones
  (around Boogie's and Grillo's stalls, the stone oven) no longer catch it. `1 - General / Precise hammer removal`.
- No more "Repaired trade item" warnings from other mods about our vendors' items.
- `lla-pool <text>`: shows which biome's drops each matching weapon or armor piece is in, and why.

## 0.0.99
- Root armor counts as medium armor (it slows you a little, which made it count as heavy): Hunters and Rogues wear it
  without the armor penalty. classes.yml's new armorWeights list sets any armor's weight by name, for armor the
  automatic rule gets wrong.
- Affixes and Unique powers now work on everything you wear: the equipment panel's extra utility items and trinkets,
  and other mods' own slots (Hunter Legacy's quivers, Magic Supremacy's tomes), not just the game's own slots. Feather
  Fall and the like used to do nothing there.

## 0.0.98
- **The Rogue is playable: the Assassin side.** Crits (at most one point every 5 s), sneak attacks, hits from behind
  and perfect dodges (one per dodge) build up to 5 **combo points**, kept until you spend them. Shown as five
  circles above the XP bar.
  - **Shadow Dance** (RT): you turn into a black silhouette wrapped in shadow smoke and vanish for 2 s + 1 s per
    combo point. Every hit deals double damage and gives back 5 stamina.
  - Assassin talents: **Light Feet**, **Keen Edge**, **Silent Step**, **Ambush** (sneak attacks, and hits from behind
    during Shadow Dance, deal +50% and stagger), **Bleed Out**, **Precision**, **Shadowstep** (a perfect dodge hides
    you for 2 s in white smoke; a sneak attack out of it deals x3), **Twin Fangs**, **Opportunist**, **Death Mark**,
    **Vanish** (below 40% health: hidden for 6 s and heal 20%), **Cutpurse** and **Assassinate** (a sneak attack kills
    a non-boss below 30% health). Minor talents add Knives, Sneak, crit, stamina, and knife stamina use and regen.
  - Rogues are trained in medium armor. The Swashbuckler side comes in a later build.
- **Body auras** (`auras.yml`): particle effects that stream off your body and armor, tunable in game; `lla-aura`
  shows one on you and `lla-aura materials <text>` lists the game's particle materials to borrow.
- Sounds added to the audio folder after the game started now play the first time they're needed.

## 0.0.97
- **Equipment limits with Hunter Legacy and Magic Supremacy:** only one quiver or tome can be worn at a time (wearing
  one takes off the other), only one belt in the Utility slots, and only two rings in the Trinket slots. Tomes no
  longer go in the Trinket slots, since Magic Supremacy gives them a slot of their own.
- **Eitr Shield and Static Shield take hits before armor.** Armor protects your health once the shield is down, not
  the shield itself; heavy armor no longer makes the shield last several times longer.
- **Class armor training:** each class is trained in some armor (Warrior: heavy and medium; Mage: mage and medium;
  Hunter: medium). Mage armor gives Eitr regen (even if it also slows you), heavy armor slows you, medium is
  everything else; affixes don't change it. A helmet, chest or legs piece outside your class's training counts for
  half its armor, and its tooltip says so. Capes aren't affected. Set in classes.yml (armor); lla-armor lists what
  you're wearing.

## 0.0.96
- **Fixed the black screen when leaving a dungeon.** The Mage's Overload-ready effect left a stray record in the world
  each time it played, and the loading screen waited for it forever. Effects no longer leave records, and strays already
  in a world are cleaned up when it loads.
- **Class effects in multiplayer:** the ones that matter in a fight (Shatter, Battle Cry, Last Stand, Rally, Hawkeye,
  Tempest, summons vanishing) now show correctly for everyone nearby, with the right color, size, and following the
  player. Personal cues (Overload ready, Counterblow, Deadeye, the Frenzy swirl, Volley flashes) show only on your own
  screen, so group fights stay readable.
- With Debug logging on, a loading screen that runs long now writes to the log what it's still waiting for.
- Fixed a harmless warning ("Collection was modified") when a world event near a base was cancelled.

## 0.0.95
- **Quieter log:** with Debug logging off (the default), Legendary Loot only writes its "loaded" line, real problems,
  and what testing commands print. Routine lines (raid checks, sounds and files loaded, trainers placed, stalls built)
  need Debug logging on.
- **Mage shields toned down:** Eitr Shield is now worth 100% of your maximum Eitr (was 125%), and Static Shield 125% (was 200%).
- **Feasts stack to 5** (they didn't stack at all), more with the stack size setting.
- **Armor +X has diminishing returns:** your best Armor +X piece counts in full, and every other one at half. Each
  item still shows its full bonus.
- **lla-inspiration:** a testing command for Magic Supremacy's Inspiration (its state, and `trace` to log heavy attacks).

## 0.0.94
- **Bag of Holding:** what's inside now weighs nothing. Only the bag itself counts toward your carry weight; take
  something out and it weighs as usual. (The Bag of Holding weight setting is gone.)
- **Megingjord from Haldor rolls magic,** like one that drops: its tier odds follow your boss progress (the biome
  you're working through), with a 5% chance at a trinket Unique from the ones your progress has unlocked.
- **Keep-equipment deaths:** on worlds where you keep your equipment when you die, the food and ammo in the equipment
  panel stay with you too, instead of going to your grave.
- **Hunted** now announces "An evil approaches!", so it isn't mistaken for vanilla's wolf raid ("You are being hunted").
- **lla-raids:** a testing command that shows vanilla's raid clock and odds, your base value, and which raids you
  qualify for. Each vanilla raid check is also written to the log.

## 0.0.93
- **The Mage is playable: the Elementalist side.** (Seidr, blood magic and summons, comes in a later build.) Find the
  Mage trainer by the spawn stones (the map pings it). Spending Eitr builds **Ether**, spent on **Tempest**: for 8 s
  your spells cost no Eitr and cast 30% faster.
- Elementalist talents:
  - **Eitr Shield**: a shield worth 125% of your maximum Eitr takes damage before your health, and nothing staggers
    you while it holds. It shows in your buff bar with the HP it has left. It doesn't stack with the Staff of
    Protection or other shield staffs.
  - **Static Shield**: the Eitr Shield grows to 200% and refills faster, and enemies that hit you while it holds
    are struck by lightning for 20% of your spell damage.
  - **Attunement**: hit an enemy with fire then frost (or frost then fire) within 5 s and it shatters for +50%
    damage. A mark over the enemy shows which element primed it, fills in on the shatter and wipes away.
  - **Overload**: casting at full Eitr deals +30% damage and knocks enemies back (10 s cooldown, shown by the Ether
    bar, with a sound and a flash when it's ready again).
  - **Arcane Surge**: every 4th spell is free. Its icon by the Ether bar counts your spells; when the next one is
    free it lights up, plays a sound and shows in your buff bar.
  - **Spell Echo**: 20% chance when your spells hit that the spell casts again for free (held spells like the Staff
    of Frost get a chance on every stream of hits).
  - Also Kindling, Eitr Ward, Focus, Swift Casting, Wellspring and Static (lightning jumps to a nearby enemy). Some
    minor talents give critical strike chance and damage.
- **Talent pop-ups:** Overload, Shatter and Spell Echo pop up over your head with their icon and an animated
  gradient. Tune their look and timing in `proctext.yml` (type `lla-proctext Overload` in the console to preview).
  The Warrior and Hunter talents get this treatment later.
- **Tab completion for the testing commands:** after a command, Tab fills in tiers, biomes, affixes, Unique ids,
  creatures, enemy affixes and more. Works with Server Devcommands too.

## 0.0.92
- **Pets pass through players.** You walk through Hunter pets and spirit wolves and they through you, instead of
  getting stuck on each other. They still stand on the ground, hit walls and fight normally. Setting:
  `6 - Classes / Pets pass through players` (on).
- Pets wait out teleports: when you use a portal or a dungeon door, your pet is sent away and comes back beside you,
  as hurt as it was, once you arrive and the area has loaded. This should fix multiplayer portals hanging (and
  needing a relog) for Hunters with a pet out.
- The Bog Witch Brew never drinks Pukeberries.

## 0.0.91
- **Uniques have three times the durability.** Fresh drops start fully repaired; repair the ones you already have once
  to fill them up.
- **Hunter pets guard you,** like Keen Combat's Primal Rally beasts: they go for enemies within 15 m of you (the one
  closest to you first, so they tank for you), keep fighting while you're within 25 m, then break off and come back.
- Pets: no more flickering after leaving a dungeon or using a portal. They wait until the area around you has loaded,
  then appear beside you once (and are only spawned once the area is ready).
- Fixed: frost, fire and poison immunities from gear threw an error on every hit of that element.

## 0.0.90
- Fixed: a black screen after leaving a dungeon (or using a portal) when the console filled with
  `ZNetScene.RemoveObjects` errors. When a mod deletes a networked object the wrong way, the game trips over it
  every frame and the world stops loading. Legendary Loot now removes the broken entry, and logs what it was.
- The Bag of Holding: materials that go straight into it are discovered, and unlock their recipes, as if they were in your inventory.
- The Bag of Holding, the Bog Witch Brew and Leftovers can't be sold, so you can't lose them by accident.

## 0.0.89
- Fixed: item descriptions over the equipment panel flickered and cut off their text with a mouse.
- The equipment panel: item descriptions now open over the bag with a controller too (this fix didn't work in 0.0.88).
- Vendor shops: the last item in the list shows in full when you scroll to the bottom (this fix didn't work in 0.0.88).

## 0.0.88
- **The Bag of Holding** from Haldor (250 gold): one slot that holds your crafting materials as counts. Materials you
  pick up (any mod's) go straight in, and crafting, building, upgrades, fuel, kilns and cooking stations draw from it.
  Ores and metals, coins and valuables stay out. Use it to take materials out (a stack, an amount you choose, or
  straight into an open chest) or store them. It goes into chests, graves and friends' hands with its contents.
  Settings under `7 - Inventory`: Bag of Holding, Bag of Holding capacity (0 = no limit), Bag of Holding weight (0.5).

## 0.0.87
- Hunter pets keep the name you give them after they die and come back (and after a relog), per pet slot and kind of creature.
- Hunter pets are tougher: +20% max health. On harder difficulties they also get more health and take less damage:
  +20% on Hard, +40% on Very Hard, +60% on Hel.
- Pets and Call of the Wild's spirit wolves follow you into dungeons (they were placed outside, at the terrain height).
  Rain of Arrows' falling arrows land inside dungeons too.
- The equipment panel: an item's description opens over the bag instead of on top of the panel.

## 0.0.86
- **Leftovers** from Hildir (200 gold): feeds your Hunter pets 2 raw foods from your bag (anything that cooks on a
  cooking station, other mods' meats included) and heals them 40% of their max health over 10 seconds. Heals both
  pets with Two of a Kind. One-minute cooldown; it isn't used up.

## 0.0.85
- Hunter: Forager is now part of the class (+50% from berries, mushrooms and thistle for every Hunter).
- Hunter, Tamer & Survivalist: **Regenerative Bond** replaces Forager. While dual wielding (dual knives, dual axes,
  fist weapons, other mods' dual weapons, a weapon in each hand, or a weapon and a torch): a parry window 30 ms
  longer, +50% parry bonus, and each parry heals you and your pets 5% of max health over 6 seconds.

## 0.0.84
- Blitz: you can't be knocked back or staggered while Blitzing, and take 20% less damage.
- Blitz with a bow, crossbow, knife, fists or staff now acts as if it's on cooldown: the button press passes on to
  Keen Combat (or any other mod on that button), and the "needs a melee weapon" note shows once instead of on every press.

## 0.0.83
- Blitz only works with melee weapons: not with bows, crossbows, knives, fists, staffs or torches (your Wrath is kept).
- Creature drops land as stacks: 30 resin is one item with 30 in it, instead of 30 items each with its own physics,
  puff and sound. Much less lag in big fights. "5 - Enemies / Stack creature drops" turns it off.

## 0.0.82
- The Enemy count setting no longer multiplies the roots of the Root Forest (TentaRoot_wild) or the Elder's
  (TentaRoot): they spawn in vanilla numbers. Add others under `countExcluded` in `enemies.yml`.

## 0.0.81
- **Inventory overhaul** (`7 - Inventory`, with a switch to turn it all off):
  - One more bag row for each boss defeated, up to the game's maximum of 9, plus an Extra rows setting.
  - An equipment panel beside the bag: armor (head, cape, chest, legs), 4 utility items worn at once, 4 trinkets
    (one from vanilla Valheim), 4 food and 4 ammo slots (bows shoot from the first that fits). Controller friendly.
    It turns itself off when ExtraSlots or AzuExtendedPlayerInventory is installed.
  - Stack size multiplier (1x-5x) and item weight (down to 10%), vanilla by default.
- The talent tab sits between the armor and weight tabs at any bag size.
- **Bog Witch Brew** from the Bog Witch (200 gold): drinks one of every kind of mead you carry, skipping any you
  can't drink right now. It isn't used up.

## 0.0.80
- No more "character used for Ellipsis is not available" warnings in the log when talking to Haldor, Hildir or the
  Bog Witch: long bounty descriptions are now cut to fit with "..." by the mod.
- New mod icon.

## 0.0.79
- Defend the Shrine: the shrine can't be damaged for its first 10 seconds, so you have time to find it and get ready.
- Ambush springs the moment you step into its map circle (before, the circle vanished and nothing happened until you
  stumbled onto the exact spot). The reward chest appears where you fought.
- Reward chest pings no longer vanish right after appearing for the player whose game ran the event.
- An event too close to a base now says so when it fades, instead of its circle just disappearing.

## 0.0.78
- With a chest, cart or your grave open, the controller's left stick no longer opens the talent tree (it takes all, as
  in vanilla), the same as at vendors.

## 0.0.77
- New setting `5 - Enemies / Difficulty`: Normal (unchanged), Hard, Very Hard or Hel. Harder settings make each
  extra-star roll more likely (+50%, or 2x on Hel), raise each biome's star cap by 1 (max 5), set a star floor
  (1 on Very Hard, 2 on Hel) and bring more unique enemies (1.5x, 2x, 3x: sooner in the overworld, more per
  dungeon). Bosses, bounty targets and Hunted packs with set stars are unchanged.
- Bosses are tougher and show their stars on the boss bar:
  - Each star now gives +20% health and +15% damage (was +10% / +5%).
  - Affixes by stars (boss + normal): 0 stars 1 + 1, 1 star 1 + 2, 2 stars 2 + 2, 3 stars 2 + 3.
  - Their stars follow the Difficulty: Normal as before (75% 0, 19% 1, 6% 2 stars), Hard 25/70/5, Very Hard
    0/25/60/15 (up to 3 stars), Hel 0/0/20/80. The odds are in enemies.yml (bosses.starOdds).
- Hunter: **Lone Wolf**, for players who'd rather hunt without a pet. A Marksman Hunter can stable their pets at the
  Hunter trainer (free, switch back any time). Lone Wolf replaces Hunter's Bond: per boss beaten, 2% less damage
  taken and +2% movement speed (14% each after seven bosses), and each kill regenerates health and stamina over
  5 seconds, growing with bosses beaten up to 10% health and 20% stamina after the last boss (stacks 3 times). No extra damage. It shows on the class info page and Character Sheet; its icon
  is textures/talents/H-LW.png (the Hunter crest until one is added).

## 0.0.76
**Now with Classes!** The Warrior and the Hunter are playable. The Mage and the Rogue are hidden until they're ready.
- Classes are on by default (`6 - Classes / Enabled`). An existing config keeps its old setting.
- The Warrior and Hunter trainers appear beside the spawn stones in every world (once per world, on the flattest
  dry side), and each character gets a 15-second map and minimap ping to them on their first visit. Trainers can
  still be built for free from the hammer's Misc tab.
- Every Warrior and Hunter talent is now active (57 per class).
- Warrior:
  - New resource, **Wrath**: built by hits you deal (more for heavy attacks) and hits you take; drains once you've
    been out of combat for 5 seconds. Abilities fire at 50 (weaker) or 100 (full), with a cue at each mark.
  - **Blitz** (Weapon Master): plant your feet and unleash 6 swings, or 8 and a staggering finisher at 100.
  - **Unbroken** (Shieldwall): 25% or 50% less damage for 8 seconds (taunting at 100), ending in a shield slam
    that staggers enemies around you.
  - Majors: Rampage, Executioner, Battle Cry, Warlord (a cone of force every 4th swing), Counterblow, Rally,
    Last Stand and Reckoning (shield blocks store charges for extra strikes).
  - Minors and class bonuses: armor, block power, Immovable, parry window, Momentum, Giant's Grip, Stoneheart and
    more.
- Hunter:
  - Marksman majors work with spears too; Marked Prey and Long Shot toned down; reworked Marksman minors (bows,
    crossbows and spears, pierce damage, stamina regen).
  - Survivalist reworked: Trail Rations folded into Hardy; new Frenzied Slashes.
  - Pets: Alpha gives +50% health and stagger without growing the pet; Call of the Wild spirit wolves; Instinct
    also builds from knives, fists, axes and pet hits (not pet hits for Marksman).
  - Pets get a taller health bar with their health in numbers, and drop no loot.
- An icon tray by the XP bar shows talent cooldowns and Reckoning charges.
- Class info page on the talent screen (LB or Tab): portrait, starting bonuses, class passive, resource and both
  abilities.
- The Character Sheet has Class and Talents sections and keeps its scroll position.
- New sounds and icons for Rally and Reckoning; updated talent icons.
- Fixes: Shieldwall armor and block talents now apply; Blitz no longer adds a vanilla hit; Keen Combat skill hits no
  longer hurt your pets.

## 0.0.75
- The class XP bar is half as tall (text and padding scaled to match) and 80% opaque, text included, so it sits
  more quietly on screen. Two new client settings under 6 - Classes adjust it live: XP bar size (0.3 - 1.5; 1 = the
  0.0.74 bar) and XP bar opacity (0.2 - 1).

## 0.0.74
- New class XP bar (with 6 - Classes / Enabled on): along the very bottom of the screen and thicker, with your level
  in a box on its left, your class name (Spectral SC Bold) and your XP (Faculty Glyphic) inside the purple bar, and a
  light weathered texture. Three gold arrows appear on its right when a level is ready to train (textures/levelup.png).
  "+N XP" shows briefly to its right after a kill.
- Talent screen: a slimmer gold frame and smaller crests, more room between the frame and the title and hints, and a
  larger talent description (and talent name) at the bottom.
- The inventory talent button now sits under the weight readout, clear of the armor readout.
- At a vendor, the left stick always sells what's in the sell box, whichever side has focus (and never opens talents).

## 0.0.73
- Talent screen (with 6 - Classes / Enabled on):
  - Uses the mod's tooltip fonts (Spectral SC small caps; Faculty Glyphic for numbers).
  - Framed like a Unique item tooltip: the ornate gold frame and crests, the rock wash and the gold inner glow.
  - Fits 16:10 screens (Legion Go, Steam Deck): the whole tree shows, with more room on the left.
  - The D-pad no longer uses, hides or switches hotbar items while the tree is open.
- The controller button (left stick click) only opens the tree while your own inventory grid has focus, so it
  crafts x5 in the recipe list and sells at vendors again.
- A talent button in the inventory, under the armor readout: your class's icon, the points you have to spend, and a
  button hint (LS on a controller, K on keyboard). Click it to open the tree.

## 0.0.72
- Talent screen redesign (with 6 - Classes / Enabled on):
  - Horizontal: the root on the left, each side a row running left to right, with each class bonus's two minors
    straight above and below it.
  - Icons: each side's class bonuses share an icon (a bullseye for Marksman, a dog bone for Tamer & Survivalist...),
    and every root and major has its own. Minors are small circles. Everything has a weathered look.
  - Grey until learned; learned talents take the class colors: Hunter green, Warrior orange, Mage blue, Rogue red.
  - The icons are PNGs in the mod's textures/talents folder (white on transparent, named by talent: H-A.png,
    H-AM2.png...): replace any of them with your own.
- Controller in the talent screen: left and right walk along a row (the chain, or a row of minors), up and down walk
  a column, so any talent is a few presses away. The stick and D-pad no longer move your character.
- Talent unlocks: after a major, the next class bonus opens right away. Inside a segment, the second class bonus and
  the major each still need 5 more points on that side. The last major is now the 44th point on a side.
- Talent points: 2 at level 2, then 1 a level (60 at level 60; no more extra point every 5th level).

## 0.0.71
- Talent trees reworked (with 6 - Classes / Enabled on):
  - Each side is one chain running down: class bonus, class bonus, major, four times. Each class bonus has its two
    minors on a bar below it; majors have none. The root at the top opens the first class bonus on both sides.
  - Minors take up to 5 points; the old 3-point values are now the 5-point values (+2/+3/+5 Bows is now +1 to +5).
  - Each next class bonus or major needs the one above it and 5 more points spent on its side (5, 10 ... 55). The
    second class bonus no longer needs a point in the first one's minors.
- Max class level 60 (was 40): 7 or 8 levels per biome, 72 talent points by level 60. New XP and training costs in
  classes.yml; the Level cap setting now goes to 60.
- The left stick no longer moves your character while the talent tree is open.

## 0.0.70
- Talent trees (with 6 - Classes / Enabled on), from the new talents.yml: each class's two sides, the root at the top,
  then four segments per side (two class bonuses with their minors, then a major).
  - Open it anywhere with K (Talent tree key), with a controller by pressing the left stick while the inventory is
    open (Talent tree controller button), or from your class trainer. Left stick / D-pad move, A spends a point,
    B closes; or click with the mouse.
  - Minors take up to 3 points; majors need both class bonuses above them and 10/20/30/40 points on their side.
    Points: 2 at level 2, then 1 a level, plus 1 more every 5th level.
  - Reset talents at your class trainer for gold (the cost to train your current level x the new Respec cost
    multiplier).
  - Talent effects come in the next builds: for now the tree records your choices.

## 0.0.69
- Class trainers (with 6 - Classes / Enabled on): Warrior, Mage, Hunter and Rogue Trainers in the hammer's Misc tab,
  free to place and remove. Each is a Viking in the class's gear (Flametal and a Crystal Battleaxe; the Embla set and
  Staff of Embers; the Asksvin set and Draugr Fang; the Fenris set and Skoll and Hati). Their stalls come later.
  - Become any class at a trainer (free). Each class keeps its own level and XP.
  - Train your next level once its XP is banked, for gold (classes.yml trainCost; new Training cost multiplier setting).
  - Sell gear, like every other vendor.
  - You can build the trainer of any class you've played; with no class yet, any trainer.
- Trainer gear in classes.yml can be listed by in-game name ("Hood of Ask") as well as prefab name; changing it
  updates trainers already placed.
- lla-items <text>: lists items whose prefab or in-game name contains the text (for classes.yml trainer gear).

## 0.0.68
- Vendors sell gear from the biome you're in now: one past the last boss you beat (Meadows before any boss, Mountains
  once Bonemass is down, Plains once Moder is down). Before, they sold the beaten boss's biome. That biome's gear is
  for sale before you've found its materials, and prices and tier odds follow it.
- Class system, first part (off by default: turn on 6 - Classes / Enabled in the configuration manager to test it):
  - Warrior, Mage, Hunter and Rogue, each with starting skill bonuses (added like +skill gear, past 100 too) and
    health, stamina or Eitr. Only your current class counts; each class keeps its own level and XP.
  - XP from kills by the creature's home biome and stars, bosses, quests and won world events. Everyone within the
    Group XP range (30 m) of a kill gets the full XP, and your tamed animals' kills count as yours.
  - Levels 1 to 40 (classes.yml). XP is banked; a level is trained when its XP is reached (trainers come next; for now
    the lla-train command). An XP bar shows your class, level and XP.
  - New settings: Enabled, XP multiplier, Level cap, Group XP range, Show XP bar. New data file classes.yml.
  - Test commands: lla-class, lla-xp, lla-train, lla-level.

## 0.0.67
- Feather Fall now drops. It was never coded, so it was left out of the loot rolls. It rolls on leggings and capes: you fall slowly (like the Feather Cape) and take no fall damage. Hraesvelgr's Wings still dives at full speed.
- Double Jump now drops too (it also had no code yet). It rolls on leggings and capes: press jump in the air to jump once more, for a normal jump's stamina. With Hraesvelgr's Wings on, the Wings' own double jump is used.
- New affix Throwable (now coded): the weapon's secondary attack throws it like a spear, with the weapon's own damage. Rolls on axes, clubs, knives, polearms, swords and pickaxes (spears already throw; not on bows, crossbows, staffs or fists).
- New affix Recalling (now coded): thrown weapons fly back to your hand. Rolls on any melee weapon, shield, armor piece, cape, belt or trinket; on armor it recalls every weapon you throw, spears included.
- lla-affix spawns a random item that can carry the affix instead of always the same one.

## 0.0.66
- On-hit Uniques and affixes (Chain Lightning, Skystrike, Raven's Wing, Blobber Lobber and the rest) now proc only from your weapon's own hits: a swing, or an arrow, bolt, throw or staff shot landing. Damage that other mods deal on their own, like Keen Combat's dual-knife poison field, no longer procs them on every tick.

## 0.0.65
- World chests can hold magic gear: the first time you open a dungeon or treasure chest, it rolls like two standard (0-star) enemies from the chest's biome, with your Unique Find. Each chest rolls once; player-built chests, carts and event reward chests don't (loot.yml chestRolls).
- Dropped gear's upgrade level is capped at 3 (loot.yml maxDropQuality). Other mods could raise a drop's level, up to 10 on Black Forest gear. Gear you upgrade yourself isn't affected.

## 0.0.64
- Uniques now unlock by biome: Black Forest (Logbreaker, Bear's Rage), Swamp (Chain Lightning, Blobber Lobber, Seidr Ring), Mountains (Icy Protection, Stormstomp, Pack Guardian), Plains (Storm Wall), Mistlands (Hel's Harvest, Twin Embers, One-Eyed King). Uniques you already have are unchanged.
- Frozen Fjord now rolls on bows as well as crossbows: arrows pierce and chill too.

## 0.0.63
- Vendors buy everything: the sell box also takes items and resources that aren't magic, for 1 silver each (a stack of 50 = 50 silver). Every 10 silver becomes a gold coin; leftover silver is kept with your character and shown on the sell box. Coins, equipped items and treasure (sold for gold in the shop) aren't taken. vendors.yml sellResources, silverPerItem, silverPerGold.
- Delves: the item is now carried by a glowing creature close to the dungeon's entrance (quests.yml keeper); kill it to finish the delve. No more chests stuck where they can't be reached. Delves already started keep their chest.
- Creatures killed by other creatures (mobs fighting each other, wild NPCs) no longer drop magic gear. Kills by players, tames and summons do, and so do deaths from falls, drowning, lava, traps and turrets.
- Megingjord (BeltStrength) now drops and rolls affixes, with trinket affixes and trinket Uniques (loot.yml categoryOverrides, itemBiomes).

## 0.0.62
- Quest boards are set for the day: Haldor 3 bounties (plus the Serpent), Hildir 3 delves, the Bog Witch 5 trophy turn-ins. Taking one takes it off the board; turning it in or abandoning it no longer brings a new one, and you can't take it again until the next day (quests.yml offersPerDay, maxActive).
- Haldor always offers a Sea Serpent bounty once the Elder is down, as an extra on top of his usual three (quests.yml hunts: always).
- Haldor's bounties: 40 hunts (was 15) and 11 camps (was 5), covering every biome through the Deep North: Ulv, Fulings, Bear, Oozer, Charred, Krigen, Hexen and more. Newer biomes come up most often (quests.yml recentBiomeWeights); older ones now and then. A bounty whose creature isn't in the game is skipped (and logged).
- Unique tooltips: the original item's name now sits under the Unique's name, smaller, in the same font.
- New Unique cape, Hraesvelgr's Wings: double jump, hold to glide, let go to dive. No fall damage while worn, and its cape's own slow fall (Feather Cape or any mod's) is switched off. Landing from 8 m or higher (dive or not) blasts enemies around you for 50% to 150% of your weapon's damage (by drop height, full at 15 m), so it takes terrain, not flat-ground spam.
- Buying a Legendary from a vendor: a flat 10% chance it's a Unique of the same type instead (Unique Find doesn't raise it). vendors.yml legendaryUniqueChance. Daily specials are unchanged.
- The vendor mystery item (once a day) now has a 10% chance of a Unique (was 1%).

## 0.0.61
- World events now appear 60-120 m from you (was 105-420 m): a short detour from where you're headed. If you edited events.yml in your config folder, change spawnMin/spawnMax yourself.
- Crafting search on controller: R3 now also repairs (Valheim's own R3 action) when it opens the mod's on-screen keyboard, as it already did with Steam's keyboard.

## 0.0.60
- New setting "5 - Enemies / Enemy count" (1x to 3x): more creatures from overworld spawns, raids, nests, camps and dungeons, and in Horde waves and Hunted packs. Bosses, Apex Predators and the other events (Defend, Ambush, Champion, Boss) are never multiplied.
- A new reward chest's map ping pops once a second for 5 seconds, so it's hard to miss.

## 0.0.59
- Gear drops stay in their biome. New setting "2 - Loot / Drops from the next biome" (off by default) brings back the small chance (loot.yml nextBiomeChance, 3%) of a drop from the next biome up.
- Feasts without Eitr now give some: Meadows 10, Black Forest 13, Swamp 15, Mountain 18, Sailor's Bounty 20, Plains 20 (loot.yml feastEitr), for gear mods that bring magic before the Mistlands.
- Event reward chests: a pulsing ping on your map (and minimap) marks each of your reward chests until you empty it. Kept through a relog. lla-chestpings [clear] lists or clears them.

## 0.0.58
- Quest boards: quests you're on hold their slot. A new offer appears only when you turn one in or abandon one (it used to appear the moment you accepted).
- Bog Witch: "Bring me neck tails" is now "Bring me a neck's head": 1 Neck trophy (they were what she took anyway).
- Raven's Wing: enemies no longer target the ravens, so they can't tank for you.
- Boogie and Grillo play a voice line 25% of the time instead of every time (vendors.yml voiceChance).
- README images readable on dark pages.

## 0.0.57
- Boogie's Bar sells the Serving Tray (250g) once Eikthyr is beaten, and each feast once its boss is beaten: Meadows 250, Black Forest 300, Swamp 350, Mountain 400, Plains 450, Sailor's Bounty 450 (after a Sea Serpent), Mistlands 500, Ashlands 600, Deep North 700. Set in vendors.yml (stalls: items).
- Stall prices round halves up (a 22.5g bomb is now 23g).
- Night: from dusk to dawn creatures deal 30% more damage, have 30% more health and drop better gear (each tier step 1.5x as likely; Unique chance x1.5). A message says when night falls and when dawn breaks. Bosses, tamed creatures and summons are left alone. Settings in enemies.yml (night).

## 0.0.56
- New event: Hunted. Out in the world (never at a base) something may come for you: a pack of 2-5 of the biome's creatures, or a lone Apex Predator with +2 stars, 2x the chance to drop gear and 3x the Unique chance (sometimes from the next biome). Kill them all for a reward chest. There's no timer on screen. Settings in events.yml (hunted).
- World events now appear 30% closer: 105-420 m from you (was 150-600 m). If you edited events.yml in your config folder, change spawnMin/spawnMax yourself.
- Debug: lla-hunted [apex|normal].

## 0.0.55
- New beta icon and README wording. No gameplay changes.

## 0.0.54
- Unique chances halved across the board (loot.yml uniqueChanceScale: 0.5): normal drops, stars, Unique Find, caps, unique enemies, bosses and event chests.
- New config slider "2 - Loot / Unique drop rate": 1x to 5x on top of that.
- Loot: an item is never below its crafting station's biome (loot.yml stationBiomes). The Arbalest (made of early materials at the Black Forge) is now a Mistlands item, so it can't drop in the Black Forest anymore; the earliest is the Plains, through the small next-biome chance.

## 0.0.53
- First test release. Tested: Galdr Focus, and affixes surviving upgrades at the Forge of Potential.

## 0.0.52
- Fix: the mod failed to load in 0.0.51 (a setting name had an apostrophe). The setting is now "3 - Visuals / Always use mod keyboard".

## 0.0.51
- The mod's own on-screen keyboard for controllers: pressing the right stick on the recipe search opens a key grid moved with the D-pad or left stick (key to key, hold to repeat). A types, X deletes, Y adds a space, B closes. While it's open the inventory's own controller input waits. In Steam Big Picture / SteamOS, Steam's keyboard is used instead unless "3 - Visuals / Always use mod keyboard" is on.

## 0.0.50
- Recipe search: a search box above the crafting list; type part of an item's name to filter the recipes. Controller: press the right stick to type (Steam's on-screen keyboard opens in Big Picture / SteamOS). Typing doesn't trigger game keys; the search clears when the inventory closes. Config: 3 - Visuals / Recipe search.
- One-Eyed King: only one champion at a time; casting again dismisses the old one as the new one rises.

## 0.0.49
- New Unique: One-Eyed King (Dead Raiser only). The staff raises a single skeleton champion instead of several: double health, +150% damage, 50% larger, named in gold. Casting again replaces it. Ordinary Dead Raisers are unchanged. Numbers in uniques.yml (values: health, damage, size).
- Uniques can be limited to specific items (uniques.yml items: [prefab names]).

## 0.0.48
- Defend: players (and their tamed creatures) can't damage the Shrine of Protection.

## 0.0.47
- Defend: the Shrine of Protection's health is set per biome (events.yml Defend shrineHealth): Meadows 300, Black Forest 600, Swamp 1000, Mountains 1500, Plains 2200, Mistlands 3000, Ashlands 4500, Deep North 5500.

## 0.0.46
- Defend: a health bar floats above the Shrine of Protection (blue, turning red as it drops), and every player's game treats it the same way (its max health, and no ward powers).

## 0.0.45
- Defend: raiders ignore players and go for the Shrine of Protection, even after being hit (until it's destroyed).

## 0.0.44
- World events, part 2:
  - Shrine: a glowing runestone in its buff's color (red Shrine of Fury +20% damage, blue Shrine of Swiftness +20% movement speed, gold Shrine of Fortune +5% Unique Find), with a pulsing light and drifting effects. "Touch the shrine" for 5 minutes of the buff (with a HUD icon); then it fades. No chest; the first player to touch it uses it up.
  - Defend: protect the Shrine of Protection (a breakable copy of the ward, with no ward powers) from three waves of raiders. It has 600 health in the Meadows, +50% per biome after; warnings at half and a quarter. Win: reward chests. Fail: the shrine is destroyed.
- Event weights: Horde 2, Champion 2, Ambush 2, Shrine 2, Defend 1, Boss 1 (the Boss stays 1 in 10).

## 0.0.43
- Unique slot background toned down to dark burnished gold: a deep brown middle with a narrow pale-gold edge glow lit from the top-left and faint brushed streaks. Sparkles and glint unchanged.

## 0.0.42
- The big map shows a countdown to the next world-event check ("New events in 7:32").

## 0.0.41
- Unique items: a polished gold-foil slot background (diagonal metal gradient, highlight, brushed grain, bevelled edge) with sparkles that twinkle in turn; the 20-second glint stays.
- Unique tooltips: an ornate gold frame (double border, diamond corners with a gem, crests at the top and bottom).

## 0.0.40
- World events are topped up every 10 minutes (was 2).
- The map shows only a blue circle for each event (no name, no raid-red): you find out what it is when you walk in.
- Reward chests spawn at the middle of the map circle.
- New rare event, Boss (1 in 10): the boss of the event's biome or of one up to two biomes lower, at 50% health and 75% damage, with the usual boss affixes and boss loot. Its kill doesn't count as defeating the real boss. Its reward chest: 3 boss-quality gear rolls with a 20% base Unique chance each.

## 0.0.39
- World events, part 1 (events.yml): the server keeps 2 events near each player, 150-600 m away, on land, in biomes you've reached (one past your last boss), never next to a base. Each has a circle and a name on everyone's map. Unfinished events fade after 60 minutes; the spot rests 45 minutes. Cap: 4 per online player, 16 total.
  - Horde: three waves of the biome's creatures. Champion Hunt: a unique enemy with escorts. Ambush: springs a wave when you step into it.
  - Win: each player who took part gets a personal chest (2 gear rolls from the event's biome at the highest star level defeated, plus 10 x the biome's sell multiplier in gold). Others can't open it; it vanishes once emptied.
  - Fail: nobody near it for 90 seconds, or 20 minutes without finishing.
- New command: lla-event lists events; lla-event Horde|Champion|Ambush places one 30 m ahead.

## 0.0.38
- Delve chests in cramped tombs: the floor is found by looking down from just above the spot (it used to start above low ceilings and land on top of them), and the spot needs headroom and a chest-sized space clear of walls.

## 0.0.37
- Delve chest depth is measured from the dungeon's entrance room, not from where you stand. lla-delve also reports whether the entrance was found and how many spots had no floor.

## 0.0.36
- Delves only use the dungeon you're in: nearby dungeons' interiors are also loaded, and their rooms and chests were being counted (the chest could land in a different crypt). Refilling creatures uses the same check.

## 0.0.35
- Delve chests: made switched off with their random-spawn part removed, so they can't hide themselves; placed at the deepest room, creature spawner or chest with floor under it. Each delve step is written to the log.
- New command: lla-delve (inside a dungeon) places a test chest and reports what it found.

## 0.0.34
- Delves into a dungeon you've already cleared bring its dead creatures back (spawners whose creature is dead may spawn again; ones still alive and ones near the entrance are left alone). quests.yml refillDelves.

## 0.0.33
- Delves place their own quest chest on the floor of the room deepest from where you come in (quests.yml delves: chest), instead of relying on a dungeon chest that might not exist. The old pick-a-chest is the fallback.

## 0.0.32
- Delves and camp bounties: the host (or single player) now searches the world's dungeon list directly, unexplored ones included, and names can match in part ("Crypt" finds Crypt2-4). Clients in multiplayer still ask the server.
- New command: lla-locations [text] lists the world's location names (e.g. lla-locations crypt).

## 0.0.31
- Quests reach one biome past your last boss (Black Forest after Eikthyr, Swamp after the Elder...), so Hildir's delves show up once Eikthyr is down. The shop's gear still stops at the boss's own biome.
- A vendor with no quests yet says so under the tabs instead of showing an empty list.

## 0.0.30
- Multiplayer: creatures (bosses and unique enemies too) get +30% health for each additional player within 50 m. Their health keeps its share when players come and go. Config: 5 - Enemies / Health per extra player, Extra player range (synced).

## 0.0.29
- Boss health bar shows the health as numbers (current / max). Config: 3 - Visuals / Boss health numbers.

## 0.0.28
- Twin bosses: both twins have 50% of the starred boss's max health and each deals 55% of its damage (bosses.twinHealth / twinDamage).

## 0.0.27
- Boss stars: +10% health and +5% damage each (was 15% / 10%).
- Twin bosses: the original stays full strength; the spawned copy has 25% of the boss's max health and deals 30% of its damage.

## 0.0.26
- Bosses: 0-2 stars (bosses.maxStars, up to 5), one boss affix each, plus one normal effect or infusion per star. Each star adds +10% health and +5% damage (bosses.healthPerStar / damagePerStar) and raises the Unique chance. The name shows the affixes and stars.
  - Summoner bosses call their own adds (bosses.adds, e.g. Greydwarf Elites for the Elder); Splitting never rolls on bosses; Black Hole never on Moder (bosses.excludedAffixes).
  - Twin bosses: the original stays full strength; the copy has 25% of its max health and deals 30% of its damage (bosses.twinHealth / twinDamage). Gear drops once.
- Infusions no longer weaken a creature's own stronger resistance (e.g. a Fire-infused boss that was immune to fire stays immune).
- New command: lla-boss <boss> [stars] [affix...].

## 0.0.25
- Unique enemies repeat fx_Potion_fireresist every 2 seconds, following them, with no sound (enemies.yml uniques.aura).
- Auras are now stripped before they wake up, so no sound plays at all (infusion auras too). Auras can follow the enemy (follow) and sit higher (height).

## 0.0.24
- Unique enemies: your tile is now drawn as a glowing layer over the body with one of the game's particle shaders (the metal shader's glow and texture features turned out to be missing from the game). Only the tile's bright lines glow; less mirror-like gold underneath. New look settings: overlay, overlayStrength, overlayCutoff. The log says which shaders it found.

## 0.0.23
- Unique enemies can wear your own seamless tile: textures/uniquecoat.png scrolls over them on a loop, tinted gold (or its own colors) with its bright parts glowing. Without the file, the shimmer bands stay. Settings in enemies.yml uniques.look: texture, textureGold, textureTiling, textureGlow, scrollX, scrollY.

## 0.0.22
- Unique enemies: polished gold instead of a near-mirror (Valheim's blurry reflections made it look olive and blocky), surface detail smoothed out, and bright gold shimmer bands sliding over them. New look settings: keepDetail, shimmer, shimmerSpeed, shimmerBands.

## 0.0.21
- Unique enemies are now liquid gold metal (Standard metal shader, reflecting their surroundings) instead of a gold tint. enemies.yml uniques.look: style (metal or tint), keepTexture, color, metallic, smoothness, emission.

## 0.0.20
- The unique-enemy command is now lla-uniqueenemy (in 0.0.18-0.0.19 it was lla-unique and hid the Unique item command).
- README: enemy testing commands, and compatibility notes (enemy mods, mods that conflict).

## 0.0.19
- Unique enemies wear a gold, metallic coat (creature and worn gear), with a faint gold self-glow. Tunable in enemies.yml uniques.look.

## 0.0.18
- Unique enemies: rare elite creatures with a gold name and gold glow. At least 2 stars (capped by biome), one boss affix plus one normal effect or infusion.
  - Overworld: one every 20-40 minutes you spend outside bases and dungeons; the next natural spawn within 80 m becomes it.
  - Dungeons and caves: 1-3 per dungeon. Once killed, they stay dead.
  - Loot: 2 guaranteed drops, 2x Unique chance, +1 star.
- Boss affixes (unique enemies now, bosses later): Reflective, Mending, Summoner, Elementalist, Enraged, Twin, Black Hole.
- New command: lla-uniqueenemy <creature> [stars] [boss affix] [affix], and lla-uniqueenemy timer [seconds].

## 0.0.17
- Sapping now drains 30% of max eitr per hit (was 20%).

## 0.0.16
- New enemy effect: Leeching (heals itself for 20% of the damage it deals you; any creature with 1+ stars).

## 0.0.15
- Auras for every infusion: Frost (vfx_dragon_ice_hit, 5 s, half size), Poison (vfx_blob_attack, 5 s, half size), Lightning (fx_lightningweapon_hit, 3 s), Spirit (vfx_Potion_stamina_medium, 4 s), Chaos (a random other aura every 2 s, replacing the last). Each aura keeps its own timing.
- New enemy effects: Exhausting (hits drain 15% of max stamina, anywhere) and Sapping (hits drain 20% of max eitr, Mistlands and later). Effects can be limited by biome with minBiome.

## 0.0.14
- Infusion auras at the enemy's feet (enemies.yml "auras"): Fire-infused repeats fx_fireskeleton_nova every 0.5 s at half size (it grows with the enemy). Visual only: no damage, no sound. The faint body effects are gone; the soft glow stays.

## 0.0.13
- lla-enemy takes numbers in order (stars, how many, random affixes) and words in any order (the creature and named affixes):
  lla-enemy 4 3 greydwarf fire-infused, lla-enemy 4 3 2 greydwarf.

## 0.0.12
- Frost-infused hits chill you for 3 seconds (frostSeconds).
- 3+ star enemies wear the vanilla 2-star look (color shift and extra parts), on top of their bigger size.
- Infused enemies look the part: their element's own effect loops on them (flames, frost, sparks, spirit wisps, poison bubbles) with a soft glow in its color; Chaos glows through every color.

## 0.0.11
- Fixed: most creatures (Greydwarfs, Draugr, Fulings, Necks... anything humanoid) skipped the star roll and affixes, since their startup skips the one the mod hooked.
- Affix names show in orange in front of the name on the enemy's health bar ("Quick Neck").
- Size grows from 3 stars only: 3 stars 30% bigger, 4 stars 40%, 5 stars 50% (sizeFromStars).

## 0.0.10
- Rending's bleed can kill. It goes straight to health: armor, blocking and shields (Staff of Protection) don't stop it, healing does.

## 0.0.9 - Enemy scaling (part 1)
- New data file enemies.yml. Every creature rolls its stars when it spawns (replacing vanilla's 0-2): 20% per extra star, +2% per boss defeated, capped by biome (Meadows 2, Black Forest 3, Swamp 4, then 5). Health and damage per star follow vanilla; size +10% per star.
- 1+ star creatures get one effect: Quick, Aggressive, Curious, Splitting, Armored, Rending, Deadly. From 3 stars, a 50% chance of an infusion: Fire, Frost, Lightning, Spirit, Poison, Chaos (4+). Shown as a name prefix ("Quick Greydwarf").
- Affixed enemies roll loot as one star higher; Splitting's copies drop no gear. Bosses, tamed creatures, summons keep their levels; bounty creatures keep their stars and roll affixes.
- Debug command lla-enemy <creature> <stars> [affixes].

## 0.0.8
- Stall build-menu icons from textures/boogiebar.png and textures/grillos.png ("iconFile" per stall).

## 0.0.7
- Stalls show in the build menu's Misc. and Decor tabs (the menu's tabs come from piece usage tags; "tags" per stall in vendors.yml).

## 0.0.6
- Fixed an error opening a stall's shop (its goods had no tooltip text set).

## 0.0.5
- Stalls go in the hammer's Decoration (Furniture) tab; "category" per stall in vendors.yml. Debug logging says whether each stall is buildable and which tab it's in.
- Grillo's circlet sits 0.2 m higher.

## 0.0.4
- Stalls are listed in the hammer's Misc tab (a build-menu mod had left them only under "Show All").
- Grillo is 30% bigger (npcScale), his circlet faces the right way and grows with him, and its glow is half as bright (hatLight).

## 0.0.3
- Boogie stands further forward, centered behind the counter. Grillo stands where the placeholder torch was (torch removed).
- Grillo's circlet: true size and facing forward (same fix as Boogie's hat; both hats now placed relative to the body).
- Vendor voice lines play without the game's reverb.

## 0.0.2
- Boogie's hat: true size and turned to face forward (it took the head bone's scale before). Hat position and rotation are now relative to the vendor's body.
- Fixed errors when starting to trade at a stall.
- Removed the placeholder torch from the middle of Boogie's Bar.

## 0.0.1 - Vendors, part 4: stalls
- Two buildable stalls in the hammer's Misc tab (vendors.yml "stalls"):
  - Boogie's Bar (20 Wood, 10 Leather scraps, 5 Deer hide, 10 Resin): a Greyling in a fishing hat sells meads and dishes.
  - Grillo's General Store (20 Corewood, 10 Fine wood, 10 Iron nails, 20 Entrails): a Fuling in a Dverger circlet sells arrows, bolts, bombs and ballista ammo.
- Each sells only what you've discovered how to make, priced by the item's biome (meads 10x, dishes 5x, 20 arrows/bolts 10x, bombs 15x, ballista ammo 20x the buy multiplier), and buys mod gear through Sell gear.
- The vendor turns to face you, greets you with a voice line (audio/boogie*.ogg, audio/grillo*.ogg), welcomes you the first time you trade, and chats now and then.
- The buildings come from the blueprints; fires are lit and item stands keep their items. A .blueprint in the config folder with the same name replaces one.
