using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using LegendaryLoot.Data;
using ServerSync;

namespace LegendaryLoot
{
	[BepInPlugin(ModGuid, ModName, ModVersion)]
	// Load after the shared YamlDotNet (ValheimModding-YamlDotNet) so its copy is the one in memory: LLA used to ship
	// its own older copy, which loaded first and broke other mods built on the shared one (Expand World Data in Savheim).
	[BepInDependency("com.ValheimModding.YamlDotNetDetector", BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency("Bhimas.KeenCombat", BepInDependency.DependencyFlags.SoftDependency)] // load after it, so the class ability can share its button
	public class Plugin : BaseUnityPlugin
	{
		public const string ModGuid = "BhimaJenkins.LegendaryLootARPG";
		public const string ModName = "Legendary Loot and ARPG";
		public const string ModVersion = "0.1.5";

		public static Plugin Instance;
		public static ManualLogSource Log;

		/// <summary>Syncs config values and data files from the server to every player.</summary>
		public static readonly ConfigSync ConfigSync = new ConfigSync(ModGuid)
		{
			DisplayName = ModName,
			CurrentVersion = ModVersion,
			MinimumRequiredVersion = ModVersion,
			ModRequired = true,
		};

		// General
		public static ConfigEntry<bool> ServerConfigLocked;
		public static ConfigEntry<bool> DebugLogging;

		// Loot
		public static ConfigEntry<float> DropMultiplier;
		public static ConfigEntry<UniqueChancePreset> UniqueChance;
		public static ConfigEntry<float> UniqueDropRate;
		public static ConfigEntry<bool> NextBiomeDrops;
		public static ConfigEntry<float> EnemyCount;
		public static ConfigEntry<EnemyDifficulty> Difficulty;
		public static ConfigEntry<bool> StackDrops;
		public static ConfigEntry<float> WeaponShare;
		public static ConfigEntry<float> PersonalLootMinutes;
		public static ConfigEntry<float> BossLootRange;
		public static ConfigEntry<bool> CraftedItemsRoll;
		public static ConfigEntry<bool> UnfinishedUniques;
		public static bool AllUniquesForTesting => UnfinishedUniques != null && UnfinishedUniques.Value;

		// Vendors
		public static ConfigEntry<bool> ResetQuests;
		public static ConfigEntry<bool> BossHealthNumbers;
		public static ConfigEntry<bool> RecipeSearchEnabled;
		public static ConfigEntry<bool> AlwaysModKeyboard;
		public static ConfigEntry<float> HealthPerExtraPlayer;
		public static ConfigEntry<float> ExtraPlayerRange;
		public static ConfigEntry<bool> ClassesEnabled;
		public static ConfigEntry<bool> InventoryEnabled, RowPerBoss, EquipPanel;
		public static ConfigEntry<int> ExtraRows;
		public static ConfigEntry<float> StackMultiplier, ItemWeight;
		public static ConfigEntry<float> XpMultiplier;
		public static ConfigEntry<int> LevelCap;
		public static ConfigEntry<float> GroupXpRange;
		public static ConfigEntry<bool> ShowXpBar;
		public static ConfigEntry<float> XpBarSize, XpBarOpacity, PetHealth, PetArmor, PetDamage;
		public static ConfigEntry<string> CustomPets;
		public static ConfigEntry<float> TrainingCostMultiplier;
		public static ConfigEntry<float> RespecCostMultiplier;
		public static ConfigEntry<KeyboardShortcut> TalentKey, ClassAbilityKey;
		public static ConfigEntry<string> TalentPadButton;
		public static ConfigEntry<bool> BagOfHolding;
		public static ConfigEntry<bool> PetsPassThrough;
		public static ConfigEntry<bool> PreciseRemove;
		public static ConfigEntry<bool> FillAllEnabled;
		public static ConfigEntry<string> FillAllPadButton;
		public static ConfigEntry<UnityEngine.KeyCode> FillAllKey;
		public static ConfigEntry<bool> SellOnlyTreasure;
		public static ConfigEntry<string> AlwaysSellable;
		public static ConfigEntry<int> BagCapacity;
		public static ConfigEntry<bool> BagForceStones;
		public static ConfigEntry<string> BagForceList;

		// Visuals
		public static ConfigEntry<bool> ShowLightShafts;
		public static ConfigEntry<TooltipFont> TooltipFontChoice;
		public static ConfigEntry<bool> TooltipFrame;
		public static ConfigEntry<float> TooltipTextureStrength;
		public static ConfigEntry<float> TooltipMaxHeight;

		private Harmony _harmony;

		private void Awake()
		{
			Instance = this;
			Log = Logger;

			ServerConfigLocked = Bind("1 - General", "Lock configuration", true,
				"If on, only server admins can change synced settings, and every player uses the server's values.");
			ConfigSync.AddLockingConfigEntry(ServerConfigLocked);
			DebugLogging = config("1 - General", "Debug logging", false,
				"Writes every loot roll to the BepInEx log. Useful while testing.", synced: false);

			DropMultiplier = config("2 - Loot", "Drop chance multiplier", 1f,
				new ConfigDescription("Multiplies the chance that a kill drops gear. 1 = normal.", new AcceptableValueRange<float>(0.1f, 3f)));
			UniqueChance = config("2 - Loot", "Unique chance", UniqueChancePreset.Normal,
				"How often Uniques drop. Normal uses the biome table; Always makes every drop Unique (for testing).");
			UniqueDropRate = config("2 - Loot", "Unique drop rate", 1f,
				new ConfigDescription("Multiplies every Unique chance, 1x to 5x (after loot.yml's uniqueChanceScale, which halves them by default).",
					new AcceptableValueRange<float>(1f, 5f)));
			NextBiomeDrops = config("2 - Loot", "Drops from the next biome", false,
				"Off: gear drops only come from the biome you're in. On: a small chance (loot.yml nextBiomeChance, 3%) that a drop comes from the next biome up.");
			WeaponShare = config("2 - Loot", "Weapon share", 0.5f,
				new ConfigDescription("Share of drops that are weapons. The rest are armor and trinkets.", new AcceptableValueRange<float>(0f, 1f)));
			PersonalLootMinutes = config("2 - Loot", "Personal loot minutes", 5f,
				new ConfigDescription("Minutes a drop stays reserved for its owner before anyone can pick it up.", new AcceptableValueRange<float>(0f, 60f)));
			BossLootRange = config("2 - Loot", "Boss loot range", 50f,
				new ConfigDescription("Players within this many metres of a boss when it dies get their own boss drops.", new AcceptableValueRange<float>(10f, 200f)));
			CraftedItemsRoll = config("2 - Loot", "Crafted items roll affixes", true,
				"Crafted weapons, armor and trinkets roll a tier and affixes like a 0-star drop from the item's biome.");

			UnfinishedUniques = config("2 - Loot", "Unfinished Uniques (testing)", false,
				"Lets Uniques drop before their named power is coded, so you can test names, colors and tooltips. Their power does nothing yet.");

			ResetQuests = config("4 - Vendors", "Reset my quests", false,
				"Tick this to drop all your active quests (and their map pins) and bring back every quest offer for today. " +
				"It unticks itself. For testing, or a fresh start.", synced: false);
			ResetQuests.SettingChanged += (_, __) =>
			{
				if (!ResetQuests.Value) return;
				Vendors.QuestBoard.ResetAll();
				ResetQuests.Value = false;
			};

			ShowLightShafts = config("3 - Visuals", "Light shafts", true,
				"Show a beam of light in the tier's color above dropped gear.", synced: false);
			TooltipFontChoice = config("3 - Visuals", "Tooltip font", TooltipFont.Designed,
				"Fonts for item tooltips. Designed: Spectral SC and Faculty Glyphic (bundled, free fonts). Norse: Valheim's runic font. Vanilla: no change.", synced: false);
			TooltipFrame = config("3 - Visuals", "Tooltip frame", true,
				"Draw a worn bronze frame around item tooltips.", synced: false);
			TooltipTextureStrength = config("3 - Visuals", "Tooltip texture strength", 0.3f,
				new ConfigDescription("How much of the rocky texture shows in magic item tooltips. 0 = smooth color, 1 = full texture. " +
				                      "To use your own pattern, put tooltip_texture.png (greys) in the mod's textures folder.",
					new AcceptableValueRange<float>(0f, 1f)), synced: false);
			TooltipTextureStrength.SettingChanged += (_, __) => Weathering.ResetTooltipWash();
			TooltipMaxHeight = config("3 - Visuals", "Tooltip max height", 0.8f,
				new ConfigDescription("Tallest an item tooltip can be, as a share of the screen height. Longer tooltips scroll " +
				                      "with the mouse wheel or the right stick.", new AcceptableValueRange<float>(0.3f, 0.95f)), synced: false);

			RecipeSearchEnabled = config("3 - Visuals", "Recipe search", true,
				"A search box above the crafting list (controller: press the right stick to type; Steam's keyboard opens in Big Picture).", synced: false);
			AlwaysModKeyboard = config("3 - Visuals", "Always use mod keyboard", false,
				"Controller typing: off = Steam's keyboard in Steam Big Picture / SteamOS and the mod's own keyboard everywhere else; on = always the mod's.", synced: false);
			BossHealthNumbers = config("3 - Visuals", "Boss health numbers", true,
				"Show the boss's health as numbers (current / max) on the boss health bar.", synced: false);

			Difficulty = config("5 - Enemies", "Difficulty", EnemyDifficulty.Normal,
				new ConfigDescription("How tough creatures roll. Normal: the usual stars and unique enemies. " +
				                      "Hard: each extra-star roll is 50% more likely, each biome's star cap is 1 higher (max 5), and 1.5x as many unique enemies. " +
				                      "Very Hard: as Hard, but every creature has at least 1 star, and 2x as many unique enemies. " +
				                      "Hel: every creature has at least 2 stars, each extra-star roll is twice as likely, biome caps +1, and 3x as many unique enemies. " +
				                      "Bosses, bounty targets and Hunted packs with set stars are unchanged."));
			StackDrops = config("5 - Enemies", "Stack creature drops", true,
				"Creature drops land as stacks (30 resin is one item with 30 in it) instead of one item per unit, " +
				"which lags with big swarms. Turn off if another drop mod needs vanilla's way.");
			EnemyCount = config("5 - Enemies", "Enemy count", 1f,
				new ConfigDescription("Multiplies how many creatures spawn, 1x (normal) to 3x: overworld spawns, raids, nests, camps, dungeons, Horde waves and Hunted packs. Bosses, Apex Predators and the other events are never multiplied.",
					new AcceptableValueRange<float>(1f, 3f)));
			HealthPerExtraPlayer = config("5 - Enemies", "Health per extra player", 30f,
				new ConfigDescription("Percent more health creatures get for each additional player near them (bosses and unique enemies " +
				                      "included). 2 players: +30%, 3 players: +60%. 0 = off.", new AcceptableValueRange<float>(0f, 200f)));
			ExtraPlayerRange = config("5 - Enemies", "Extra player range", 50f,
				new ConfigDescription("Players within this many metres of a creature count for its extra health.", new AcceptableValueRange<float>(10f, 200f)));

			ClassesEnabled = config("6 - Classes", "Enabled", true,
				"Turns the class system on: classes, XP, levels, talents and the class trainers by the spawn stones. " +
				"Your class, level and XP are kept when it's off.");
			PreciseRemove = config("1 - General", "Precise hammer removal", true,
				"The hammer removes (and highlights) the piece you actually point at: invisible trigger zones, like the big ones " +
				"around vendor stalls and the stone oven, no longer catch the removal. Your own game only (not synced).", synced: false);
			FillAllEnabled = config("1 - General", "Add all to stations", true,
				"Hold the Add all button while you press Use on a kiln, smelter, furnace, windmill, spinning wheel and the like to " +
				"fill it as far as your bag allows (also campfires, torches, hearths and other fires). The charcoal kiln only takes plain Wood this way. Your own game only (not synced).", synced: false);
			FillAllPadButton = config("1 - General", "Add all controller button", "JoyLStick",
				"Hold this controller button with Use to add all (Valheim's button names: JoyLStick, JoyRStick, JoyLBumper...).", synced: false);
			FillAllKey = config("1 - General", "Add all key", UnityEngine.KeyCode.LeftShift,
				"Hold this key with Use to add all.", synced: false);
			SellOnlyTreasure = config("4 - Vendors", "Sell button sells only treasure", true,
				"The shop's own Sell button (the coin, RS on a controller) skips trophies, gear, food, keys, items that can't go " +
				"through portals and anything used in a recipe or build piece, even when a mod pack gives them a sale value. Your own game only (not synced).", synced: false);
			AlwaysSellable = config("4 - Vendors", "Always sellable", "Amber,AmberPearl,Ruby,SilverNecklace",
				"Item prefab names (comma-separated) the Sell button always sells.", synced: false);
			PetsPassThrough = config("6 - Classes", "Pets pass through players", true,
				"Pets and summons don't block players: Hunter pets, spirit wolves, Seidr skeletons, and any summon or tamed " +
				"creature that follows a player (the Dead Raiser, Keen Combat's Primal Rally, other mods' staffs). You walk through them and they through you. " +
				"They still stand on the ground, hit walls and fight normally. Your own game only (not synced).", synced: false);
			XpMultiplier = config("6 - Classes", "XP multiplier", 1f,
				new ConfigDescription("Multiplies all class XP. 1 = normal.", new AcceptableValueRange<float>(0.1f, 5f)));
			LevelCap = config("6 - Classes", "Level cap", 60,
				new ConfigDescription("Highest class level.", new AcceptableValueRange<int>(1, 60)));
			GroupXpRange = config("6 - Classes", "Group XP range", 30f,
				new ConfigDescription("Players this many metres or closer to a kill also get its full XP. 0 = only the killer.",
					new AcceptableValueRange<float>(0f, 100f)));
			TrainingCostMultiplier = config("6 - Classes", "Training cost multiplier", 1f,
				new ConfigDescription("Multiplies the gold the class trainers charge to train a level. 0 = free.", new AcceptableValueRange<float>(0f, 5f)));
			RespecCostMultiplier = config("6 - Classes", "Respec cost multiplier", 1f,
				new ConfigDescription("Resetting your talents at your trainer costs this times the gold to train your current level. 0 = free.",
					new AcceptableValueRange<float>(0f, 5f)));
			TalentKey = config("6 - Classes", "Talent tree key", new KeyboardShortcut(UnityEngine.KeyCode.K),
				"Opens your talent tree anywhere (keyboard).", synced: false);
			ClassAbilityKey = config("6 - Classes", "Class ability key", new KeyboardShortcut(UnityEngine.KeyCode.Z),
				"Uses your class ability when its resource is full (keyboard). On a controller it's the right trigger. Both go to the " +
				"class ability first when it's ready, and otherwise to Keen Combat's weapon skill (same defaults on purpose).", synced: false);
			TalentPadButton = config("6 - Classes", "Talent tree controller button", "JoyLStick",
				"With the inventory open, this controller button opens your talent tree (Valheim's button names: JoyLStick, JoyRStick, JoyBack...).",
				synced: false);
			ShowXpBar = config("6 - Classes", "Show XP bar", true,
				"Show your class, level and XP at the bottom of the screen.", synced: false);
			PetHealth = config("6 - Classes", "Pet health", 100f,
				new ConfigDescription("Hunter pets' health, in % of normal.", new AcceptableValueRange<float>(25f, 300f)));
			PetArmor = config("6 - Classes", "Pet armor", 0f,
				new ConfigDescription("Hunter pets take this % less damage.", new AcceptableValueRange<float>(0f, 75f)));
			PetDamage = config("6 - Classes", "Pet damage", 100f,
				new ConfigDescription("Hunter pets' damage, in % of normal.", new AcceptableValueRange<float>(25f, 300f)));
			CustomPets = config("6 - Classes", "Custom pets", "",
				"Extra creatures for the Hunter trainer's pet list: Prefab:Size:Style:Unlocked by, comma-separated, e.g. " +
				"Troll:0.5:Tank:The Elder, Hatchling:1:Fast hitter:Moder. Styles: All-rounder, Bruiser, Tank, Fast hitter. " +
				"Unlocked by: a boss name from classes.yml's pet tiers (\"None yet\" = from the start).");
			XpBarSize = config("6 - Classes", "XP bar size", 0.5f,
				new ConfigDescription("The XP bar's height and text size. 1 = a 30-unit bar; 0.5 = half that.", new AcceptableValueRange<float>(0.3f, 1.5f)),
				synced: false);
			XpBarOpacity = config("6 - Classes", "XP bar opacity", 0.8f,
				new ConfigDescription("How solid the XP bar is, text included. 1 = fully solid.", new AcceptableValueRange<float>(0.2f, 1f)),
				synced: false);

			InventoryEnabled = config("7 - Inventory", "Enabled", true,
				"Turns on the inventory features below: extra inventory rows, bigger stacks and lighter items. Off = vanilla.");
			RowPerBoss = config("7 - Inventory", "Row per boss", true,
				"One more inventory row for each boss defeated in the world (up to the game's maximum of 9 rows).");
			ExtraRows = config("7 - Inventory", "Extra rows", 0,
				new ConfigDescription("Inventory rows added on top, without killing bosses (up to the game's maximum of 9 rows). " +
				                      "Lowering rows moves items from the removed rows into free slots; anything that doesn't fit drops at your feet.",
				                      new AcceptableValueRange<int>(0, 5)));
			EquipPanel = config("7 - Inventory", "Equipment panel", true,
				"A panel beside your inventory for your gear: armor (head, cape, chest, legs), 4 utility items worn at once, " +
				"4 trinkets (one from vanilla Valheim), 4 food and 4 ammo slots (bows shoot from the first that fits). " +
				"Turns itself off when ExtraSlots or AzuExtendedPlayerInventory is installed. Turning it off moves those items into your bag.");
			StackMultiplier = config("7 - Inventory", "Stack size multiplier", 1f,
				new ConfigDescription("Multiplies how many of an item fit in one stack (only items that already stack). 1 = vanilla, 5 = five times as many.",
				                      new AcceptableValueRange<float>(1f, 5f)));
			ItemWeight = config("7 - Inventory", "Item weight", 1f,
				new ConfigDescription("Multiplies every item's weight. 1 = vanilla, 0.1 = a tenth.", new AcceptableValueRange<float>(0.1f, 1f)));
			BagOfHolding = config("7 - Inventory", "Bag of Holding", true,
				"Haldor sells The Bag of Holding: one slot that holds your crafting materials as counts. Materials you pick up go straight in, " +
				"and crafting, building and fuel use what's inside. Ores, metals, coins and valuables stay out. " +
				"Off = Haldor stops selling it and pickups go to your inventory (bags you already have still work).");
			BagCapacity = config("7 - Inventory", "Bag of Holding capacity", 0,
				new ConfigDescription("How many materials one bag holds in total. 0 = no limit.", new AcceptableValueRange<int>(0, 100000)));
			BagForceStones = config("7 - Inventory", "Bag of Holding takes stones", true,
				"The Bag of Holding always takes the heavy, plentiful building stones listed below, even when a mod makes them " +
				"something else (Balrond's Absolute Overhaul makes them throwable weapons).");
			BagForceList = config("7 - Inventory", "Bag of Holding always takes", "Stone,Flint,BlackMarble,Grausten",
				"Item prefab names (comma-separated) the Bag of Holding takes whatever their item type, when the setting above is on.");
			InventoryEnabled.SettingChanged += (_, __) => Bags.InventoryTweaks.ApplyItems();
			StackMultiplier.SettingChanged += (_, __) => Bags.InventoryTweaks.ApplyItems();
			ItemWeight.SettingChanged += (_, __) => Bags.InventoryTweaks.ApplyItems();

			DataStore.Init(this);
			SoundLibrary.Load(this, DropSound.File, DropSound.UniqueFile, Powers.RavenSound.File, "thrashersound.ogg", "windfurysound.ogg", "throatcuttersound.ogg", "mistcloaksound.ogg", Classes.RainOfArrows.Sound, Classes.ClassAbility.ReadySound, Classes.WarriorEffects.RallySound, Classes.WarriorEffects.ReckoningSound, Classes.MageEffects.OverloadReadySound, Classes.MageEffects.ArcaneSurgeSound, Classes.ClassAbility.TempestReadySound, Classes.ClassAbility.ComboFullSound, Classes.RogueEffects.ShadowDanceSound);

			foreach (Data.StallDef stall in DataStore.Vendors.Stalls.Values)
				if (stall != null && !string.IsNullOrEmpty(stall.Voice)) SoundLibrary.LoadPrefix(this, stall.Voice);

			_harmony = new Harmony(ModGuid);
			_harmony.PatchAll();
			Log.LogInfo($"{ModName} {ModVersion} loaded.");
		}

		private void Update()
		{
			DataStore.ProcessPending();
		}

		private void OnDestroy()
		{
			_harmony?.UnpatchSelf();
		}

		private ConfigEntry<T> Bind<T>(string group, string name, T value, string description)
		{
			return Config.Bind(group, name, value, new ConfigDescription(description));
		}

		private ConfigEntry<T> config<T>(string group, string name, T value, string description, bool synced = true)
		{
			return config(group, name, value, new ConfigDescription(description), synced);
		}

		private ConfigEntry<T> config<T>(string group, string name, T value, ConfigDescription description, bool synced = true)
		{
			string suffix = synced ? " [Synced with server]" : " [Not synced with server]";
			var desc = new ConfigDescription(description.Description + suffix, description.AcceptableValues, description.Tags);
			ConfigEntry<T> entry = Config.Bind(group, name, value, desc);
			SyncedConfigEntry<T> syncedEntry = ConfigSync.AddConfigEntry(entry);
			syncedEntry.SynchronizedConfig = synced;
			return entry;
		}

		public static void Debug(string message)
		{
			if (DebugLogging != null && DebugLogging.Value) Log.LogInfo(message);
		}
	}

	public enum EnemyDifficulty
	{
		Normal,
		Hard,
		[System.ComponentModel.Description("Very Hard")] VeryHard,
		Hel,
	}

	public enum UniqueChancePreset
	{
		Off,
		Half,
		Normal,
		Triple,
		Ten,
		Always,
	}
}
