using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using LegendaryLoot.Vendors;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LegendaryLoot.Bags
{
	/// <summary>
	/// The Bag of Holding: sold by Haldor. One bag slot that holds any amount of crafting materials as counts
	/// (wood, hides, any mod's materials...). Ores, metals and other things that can't go through portals stay out,
	/// and so do coins and valuables (so you can still sell them).
	///  - Materials you pick up (or take all from a chest) go straight into the first bag in your inventory with
	///    pickups on. Placing an item in a slot yourself always puts it there.
	///  - Workbenches, forges, building, fuel and kilns/cooking stations use what's inside.
	///  - It weighs what's inside it (times the weight setting), goes to your grave with everything else, and can be
	///    put in a chest, dropped or handed to a friend like any item: the contents travel with it.
	///  - Use it to open its window (beside the inventory): click = take a stack, right-click = choose an amount,
	///    drop a material on it = store it. With a chest open, what you take goes into the chest.
	/// The contents live in the item's own custom data, so they save wherever the item is.
	/// </summary>
	public static class BagOfHolding
	{
		public const string PrefabName = "LLA_BagOfHolding";
		private const string BasePrefab = "LeatherScraps";
		public const int Price = 250;
		private const string KeyContents = "LLA.boh", KeyOff = "LLA.boh.off";
		public const string DisplayName = "The Bag of Holding";

		private static GameObject _holder, _prefab;

		/// <summary>Sold by Haldor and catching pickups. The contents always count for crafting either way.</summary>
		private static bool On => Plugin.BagOfHolding == null || Plugin.BagOfHolding.Value;

		public static bool Is(ItemDrop.ItemData item) =>
			item != null && item.m_dropPrefab != null && item.m_dropPrefab.name == PrefabName;

		// ---------------- the item ----------------

		[HarmonyPatch(typeof(ObjectDB), nameof(ObjectDB.Awake))]
		private static class Patch_DbAwake { private static void Postfix(ObjectDB __instance) => Register(__instance); }

		[HarmonyPatch(typeof(ObjectDB), nameof(ObjectDB.CopyOtherDB))]
		private static class Patch_DbCopy { private static void Postfix(ObjectDB __instance) => Register(__instance); }

		[HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.Awake))]
		private static class Patch_Scene { private static void Postfix(ZNetScene __instance) => RegisterScene(__instance); }

		private static void Register(ObjectDB db)
		{
			if (db == null || db.m_items == null) return;
			if (_prefab == null)
			{
				GameObject source = db.GetItemPrefab(BasePrefab);
				if (source == null) return;
				if (_holder == null)
				{
					_holder = new GameObject("LLA_BagPrefabs");
					_holder.SetActive(false);
					Object.DontDestroyOnLoad(_holder);
				}
				_prefab = Object.Instantiate(source, _holder.transform, false);
				_prefab.name = PrefabName;
				ItemDrop drop = _prefab.GetComponent<ItemDrop>();
				ItemDrop.ItemData.SharedData s = drop.m_itemData.m_shared;   // a copy (Instantiate copies it)
				s.m_name = DisplayName;
				s.m_description = "A worn leather bag, far bigger on the inside than out.";
				s.m_itemType = ItemDrop.ItemData.ItemType.Misc;
				s.m_maxStackSize = 1;
				s.m_weight = 1f;
				s.m_value = 0;
				s.m_teleportable = true;
				drop.m_itemData.m_dropPrefab = _prefab;
				// Your picture in textures/items/bagofholding.png (square, transparent); else the leather scraps' icon.
				Sprite icon = Weathering.LoadOverride(System.IO.Path.Combine("items", "bagofholding.png"), 0, quiet: true);
				if (icon != null) s.m_icons = new[] { icon };
			}
			if (!db.m_items.Contains(_prefab)) db.m_items.Add(_prefab);
			db.m_itemByHash[PrefabName.GetStableHashCode()] = _prefab;
			ItemDrop d = _prefab.GetComponent<ItemDrop>();
			if (d != null && db.m_itemByData != null) db.m_itemByData[d.m_itemData.m_shared] = _prefab;
			if (ZNetScene.instance != null) RegisterScene(ZNetScene.instance);
		}

		private static void RegisterScene(ZNetScene scene)
		{
			if (scene == null) return;
			if (_prefab == null && ObjectDB.instance != null) Register(ObjectDB.instance);
			if (_prefab == null) return;
			if (!scene.m_prefabs.Contains(_prefab)) scene.m_prefabs.Add(_prefab);
			scene.m_namedPrefabs[PrefabName.GetStableHashCode()] = _prefab;
		}

		/// <summary>Haldor sells it (on his shop tab, not the bounties).</summary>
		[HarmonyPatch(typeof(Trader), nameof(Trader.GetAvailableItems))]
		private static class Patch_Stock
		{
			[HarmonyPriority(Priority.Low)]
			private static void Postfix(Trader __instance, ref List<Trader.TradeItem> __result)
			{
				if (!On || __result == null || _prefab == null || Tabs.Current == Tabs.Tab.Quests) return;
				if (Utils.GetPrefabName(__instance.gameObject).IndexOf("Haldor", StringComparison.OrdinalIgnoreCase) < 0) return;
				foreach (Trader.TradeItem t in __result) if (t.m_prefab != null && t.m_prefab.gameObject == _prefab) return;
				__result = new List<Trader.TradeItem>(__result)
				{
					new Trader.TradeItem
					{
						m_buyKey = "", m_incrementKey = "",   // no nulls: other mods' item managers "repair" (and log) them
						m_prefab = _prefab.GetComponent<ItemDrop>(), m_stack = 1, m_price = Price, m_requiredGlobalKey = "",
						m_name = "", m_tooltip = "", m_buyPlayerEffects = new EffectList(),   // the shop list reads these; null breaks it
					}
				};
			}
		}

		// ---------------- contents ----------------

		private class Contents
		{
			public string Raw;
			public readonly Dictionary<string, int> Counts = new Dictionary<string, int>();
		}

		private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ItemDrop.ItemData, Contents> Cache =
			new System.Runtime.CompilerServices.ConditionalWeakTable<ItemDrop.ItemData, Contents>();

		/// <summary>Prefab name → count. Read-only: change it through Add/Take.</summary>
		private static Dictionary<string, int> Read(ItemDrop.ItemData bag)
		{
			string raw = null;
			if (bag.m_customData != null) bag.m_customData.TryGetValue(KeyContents, out raw);
			raw = raw ?? "";
			Contents c = Cache.GetValue(bag, _ => new Contents { Raw = null });
			if (c.Raw == raw) return c.Counts;
			c.Raw = raw;
			c.Counts.Clear();
			foreach (string part in raw.Split(';'))
			{
				int colon = part.LastIndexOf(':');
				if (colon <= 0) continue;
				if (int.TryParse(part.Substring(colon + 1), out int n) && n > 0) c.Counts[part.Substring(0, colon)] = n;
			}
			return c.Counts;
		}

		private static void Write(ItemDrop.ItemData bag, Dictionary<string, int> counts)
		{
			var sb = new StringBuilder();
			foreach (KeyValuePair<string, int> kv in counts)
			{
				if (kv.Value <= 0) continue;
				if (sb.Length > 0) sb.Append(';');
				sb.Append(kv.Key).Append(':').Append(kv.Value);
			}
			if (bag.m_customData == null) bag.m_customData = new Dictionary<string, string>();
			if (sb.Length == 0) bag.m_customData.Remove(KeyContents);
			else bag.m_customData[KeyContents] = sb.ToString();
		}

		private static void Change(ItemDrop.ItemData bag, string prefab, int delta)
		{
			var counts = new Dictionary<string, int>(Read(bag));
			counts.TryGetValue(prefab, out int n);
			n += delta;
			if (n > 0) counts[prefab] = n; else counts.Remove(prefab);
			Write(bag, counts);
		}

		private static int Total(ItemDrop.ItemData bag)
		{
			int t = 0;
			foreach (int n in Read(bag).Values) t += n;
			return t;
		}

		private static int Capacity => Plugin.BagCapacity != null ? Plugin.BagCapacity.Value : 0;

		private static int Room(ItemDrop.ItemData bag) => Capacity <= 0 ? int.MaxValue : Mathf.Max(0, Capacity - Total(bag));

		private static bool PickupsOn(ItemDrop.ItemData bag) =>
			bag.m_customData == null || !bag.m_customData.ContainsKey(KeyOff);

		private static void SetPickups(ItemDrop.ItemData bag, bool on)
		{
			if (bag.m_customData == null) bag.m_customData = new Dictionary<string, string>();
			if (on) bag.m_customData.Remove(KeyOff); else bag.m_customData[KeyOff] = "1";
		}

		private static readonly Dictionary<string, ItemDrop> Prefabs = new Dictionary<string, ItemDrop>();

		private static ItemDrop PrefabOf(string name)
		{
			if (Prefabs.TryGetValue(name, out ItemDrop d) && d != null) return d;
			GameObject go = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(name) : null;
			d = go != null ? go.GetComponent<ItemDrop>() : null;
			if (d != null) Prefabs[name] = d;
			return d;
		}

		/// <summary>The bags in this inventory, in slot order.</summary>
		private static List<ItemDrop.ItemData> BagsIn(Inventory inv)
		{
			var list = new List<ItemDrop.ItemData>();
			if (inv == null) return list;
			foreach (ItemDrop.ItemData it in inv.m_inventory) if (Is(it)) list.Add(it);
			if (list.Count > 1)
				list.Sort((a, b) => a.m_gridPos.y != b.m_gridPos.y ? a.m_gridPos.y.CompareTo(b.m_gridPos.y) : a.m_gridPos.x.CompareTo(b.m_gridPos.x));
			return list;
		}

		/// <summary>Materials that go in: stackable materials that can go through portals, not coins or valuables.</summary>
		public static bool Fits(ItemDrop.ItemData it)
		{
			if (it == null || it.m_shared == null || it.m_dropPrefab == null || Is(it)) return false;
			ItemDrop.ItemData.SharedData s = it.m_shared;
			bool forced = Forced(it.m_dropPrefab.name);   // building stones a mod made into weapons (Balrond's throwable stones)
			if ((!forced && s.m_itemType != ItemDrop.ItemData.ItemType.Material) || !s.m_teleportable || s.m_maxStackSize <= 1) return false;
			if (s.m_value > 0 || it.m_quality > 1 || (it.m_customData != null && it.m_customData.Count > 0)) return false;
			string name = it.m_dropPrefab.name;
			return name != "Coins" && PrefabOf(name) != null;
		}

		private static string _forcedRaw;
		private static readonly HashSet<string> ForcedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		/// <summary>On the "Bag of Holding always takes" list, with "Bag of Holding takes stones" on.</summary>
		private static bool Forced(string prefab)
		{
			if (Plugin.BagForceStones == null || !Plugin.BagForceStones.Value) return false;
			string raw = Plugin.BagForceList?.Value ?? "";
			if (raw != _forcedRaw)
			{
				_forcedRaw = raw;
				ForcedNames.Clear();
				foreach (string n in raw.Split(',')) if (n.Trim().Length > 0) ForcedNames.Add(n.Trim());
			}
			return ForcedNames.Contains(prefab);
		}

		private static bool Mine(Inventory inv) =>
			inv != null && Player.m_localPlayer != null && inv == Player.m_localPlayer.m_inventory;

		/// <summary>Our own inventory moves and counts: no routing, no counting the bag.</summary>
		private static int _quiet;

		private static ItemDrop.ItemData TargetFor(Inventory inv, int amount)
		{
			foreach (ItemDrop.ItemData bag in BagsIn(inv))
				if (PickupsOn(bag) && Room(bag) >= amount) return bag;
			return null;
		}

		/// <summary>How many of this item (by its $name) the bags in this inventory hold.</summary>
		private static int BagCount(Inventory inv, string sharedName)
		{
			int n = 0;
			foreach (ItemDrop.ItemData bag in BagsIn(inv))
				foreach (KeyValuePair<string, int> kv in Read(bag))
				{
					ItemDrop d = PrefabOf(kv.Key);
					if (d != null && d.m_itemData.m_shared.m_name == sharedName) n += kv.Value;
				}
			return n;
		}

		/// <summary>Takes up to this many (by $name) out of the bags; returns how many.</summary>
		private static int TakeFromBags(Inventory inv, string sharedName, int amount)
		{
			int taken = 0;
			foreach (ItemDrop.ItemData bag in BagsIn(inv))
			{
				foreach (KeyValuePair<string, int> kv in new List<KeyValuePair<string, int>>(Read(bag)))
				{
					if (taken >= amount) break;
					ItemDrop d = PrefabOf(kv.Key);
					if (d == null || d.m_itemData.m_shared.m_name != sharedName) continue;
					int take = Mathf.Min(kv.Value, amount - taken);
					Change(bag, kv.Key, -take);
					taken += take;
				}
				if (taken >= amount) break;
			}
			return taken;
		}

		/// <summary>For other features (Leftovers): count of the bag materials whose prefab passes the test.</summary>
		public static int CountWhere(Inventory inv, Func<string, bool> test)
		{
			int n = 0;
			foreach (ItemDrop.ItemData bag in BagsIn(inv))
				foreach (KeyValuePair<string, int> kv in Read(bag)) if (test(kv.Key)) n += kv.Value;
			return n;
		}

		/// <summary>For other features (Leftovers): takes up to this many bag materials passing the test.</summary>
		public static int TakeWhere(Inventory inv, Func<string, bool> test, int amount)
		{
			int taken = 0;
			foreach (ItemDrop.ItemData bag in BagsIn(inv))
				foreach (KeyValuePair<string, int> kv in new List<KeyValuePair<string, int>>(Read(bag)))
				{
					if (taken >= amount) break;
					if (!test(kv.Key)) continue;
					int take = Mathf.Min(kv.Value, amount - taken);
					Change(bag, kv.Key, -take);
					taken += take;
				}
			if (taken > 0) inv.Changed();
			return taken;
		}

		// ---------------- pickups ----------------

		/// <summary>Picking up a material: into the bag (even with free slots).</summary>
		[HarmonyPatch(typeof(Inventory), nameof(Inventory.AddItem), new[] { typeof(ItemDrop.ItemData) })]
		private static class Patch_Add
		{
			private static bool Prefix(Inventory __instance, ItemDrop.ItemData item, ref bool __result)
			{
				if (!On || _quiet > 0 || !Mine(__instance) || !Fits(item) || item.m_stack <= 0) return true;
				ItemDrop.ItemData bag = TargetFor(__instance, item.m_stack);
				if (bag == null) return true;
				Change(bag, item.m_dropPrefab.name, item.m_stack);
				__instance.Changed();
				__result = true;
				return false;
			}
		}

		/// <summary>"Is there room?" for a material: yes, if a bag can take it.</summary>
		[HarmonyPatch(typeof(Inventory), nameof(Inventory.CanAddItem), new[] { typeof(ItemDrop.ItemData), typeof(int) })]
		private static class Patch_CanAdd
		{
			private static void Postfix(Inventory __instance, ItemDrop.ItemData item, int stack, ref bool __result)
			{
				if (__result || !On || _quiet > 0 || !Mine(__instance) || !Fits(item)) return;
				if (TargetFor(__instance, stack > 0 ? stack : item.m_stack) != null) __result = true;
			}
		}

		/// <summary>Take all from a chest: its materials go into the bag first. Not from your grave (that puts things back where they were).</summary>
		[HarmonyPatch(typeof(Inventory), nameof(Inventory.MoveAll))]
		private static class Patch_MoveAll
		{
			private static void Prefix(Inventory __instance, Inventory fromInventory)
			{
				if (!On || _quiet > 0 || _grave > 0 || !Mine(__instance) || fromInventory == null) return;
				foreach (ItemDrop.ItemData it in new List<ItemDrop.ItemData>(fromInventory.GetAllItems()))
				{
					if (!Fits(it)) continue;
					ItemDrop.ItemData bag = TargetFor(__instance, it.m_stack);
					if (bag == null) continue;
					Change(bag, it.m_dropPrefab.name, it.m_stack);
					fromInventory.RemoveItem(it);
				}
			}
		}

		private static int _grave;

		[HarmonyPatch(typeof(Container), nameof(Container.TakeAll))]
		private static class Patch_GraveTake
		{
			private static void Prefix(Container __instance, out bool __state)
			{
				__state = __instance != null && __instance.GetComponent<TombStone>() != null;
				if (__state) _grave++;
			}
			private static void Finalizer(bool __state) { if (__state) _grave--; }
		}

		[HarmonyPatch(typeof(Container), nameof(Container.RPC_TakeAllResponse))]
		private static class Patch_GraveTakeResponse
		{
			private static void Prefix(Container __instance, out bool __state)
			{
				__state = __instance != null && __instance.GetComponent<TombStone>() != null;
				if (__state) _grave++;
			}
			private static void Finalizer(bool __state) { if (__state) _grave--; }
		}

		/// <summary>
		/// Discovering materials (and the recipes they unlock): vanilla learns them from what's in your inventory
		/// whenever it changes. Materials in a bag count too, so picking one up straight into the bag teaches it.
		/// </summary>
		[HarmonyPatch(typeof(Player), nameof(Player.OnInventoryChanged))]
		private static class Patch_Discover
		{
			private static void Prefix(Player __instance)
			{
				if (__instance == null || __instance != Player.m_localPlayer || __instance.m_isLoading) return;
				foreach (ItemDrop.ItemData bag in BagsIn(__instance.m_inventory))
					foreach (string prefab in Read(bag).Keys)
					{
						ItemDrop d = PrefabOf(prefab);
						if (d != null && !__instance.IsMaterialKnown(d.m_itemData.m_shared.m_name)) __instance.AddKnownItem(d.m_itemData);
					}
			}
		}

		// ---------------- crafting, building, fuel ----------------

		[HarmonyPatch(typeof(Inventory), nameof(Inventory.CountItems))]
		private static class Patch_Count
		{
			private static void Postfix(Inventory __instance, string name, int quality, ref int __result)
			{
				if (_quiet > 0 || quality > 1 || !Mine(__instance)) return;
				__result += BagCount(__instance, name);
			}
		}

		[HarmonyPatch(typeof(Inventory), nameof(Inventory.HaveItem), new[] { typeof(string), typeof(bool) })]
		private static class Patch_Have
		{
			private static void Postfix(Inventory __instance, string name, ref bool __result)
			{
				if (__result || _quiet > 0 || !Mine(__instance)) return;
				if (BagCount(__instance, name) > 0) __result = true;
			}
		}

		/// <summary>Using up materials: loose ones in the bag first, then the bag's.</summary>
		[HarmonyPatch(typeof(Inventory), nameof(Inventory.RemoveItem), new[] { typeof(string), typeof(int), typeof(int), typeof(bool) })]
		private static class Patch_Remove
		{
			private static void Prefix(Inventory __instance, string name, ref int amount, int itemQuality, bool worldLevelBased)
			{
				if (_quiet > 0 || itemQuality > 1 || amount <= 0 || !Mine(__instance)) return;
				int loose;
				_quiet++;
				try { loose = __instance.CountItems(name, itemQuality, worldLevelBased); }
				finally { _quiet--; }
				if (amount <= loose) return;
				int taken = TakeFromBags(__instance, name, amount - loose);
				amount -= taken;
				if (taken > 0) __instance.Changed();
			}
		}

		/// <summary>Kilns, windmills, spinning wheels, refineries: feed them from the bag (one at a time, like vanilla).</summary>
		private static int _feeding;

		[HarmonyPatch(typeof(Smelter), nameof(Smelter.OnAddOre))]
		private static class Patch_SmelterAdd
		{
			private static void Prefix() => _feeding++;
			private static void Finalizer() => _feeding--;
		}

		[HarmonyPatch(typeof(Smelter), nameof(Smelter.FindCookableItem))]
		private static class Patch_SmelterFind
		{
			private static void Postfix(Smelter __instance, Inventory inventory, ref ItemDrop.ItemData __result)
			{
				if (__result != null || _feeding <= 0 || !Mine(inventory) || __instance.m_conversion == null) return;
				foreach (Smelter.ItemConversion c in __instance.m_conversion)
					if (c?.m_from != null && (__result = PullOne(inventory, c.m_from)) != null) return;
			}
		}

		[HarmonyPatch(typeof(CookingStation), nameof(CookingStation.OnInteract))]
		private static class Patch_CookInteract
		{
			private static void Prefix() => _feeding++;
			private static void Finalizer() => _feeding--;
		}

		[HarmonyPatch(typeof(CookingStation), nameof(CookingStation.FindCookableItem))]
		private static class Patch_CookFind
		{
			private static void Postfix(CookingStation __instance, Inventory inventory, ref ItemDrop.ItemData __result)
			{
				if (__result != null || _feeding <= 0 || !Mine(inventory) || __instance.m_conversion == null) return;
				foreach (CookingStation.ItemConversion c in __instance.m_conversion)
					if (c?.m_from != null && (__result = PullOne(inventory, c.m_from)) != null) return;
			}
		}

		/// <summary>Moves one of this item from a bag into the inventory and returns it there (null if none, or no room).</summary>
		private static ItemDrop.ItemData PullOne(Inventory inv, ItemDrop prefab)
		{
			string name = prefab.gameObject.name;
			foreach (ItemDrop.ItemData bag in BagsIn(inv))
			{
				if (!Read(bag).ContainsKey(name)) continue;
				if (Put(inv, prefab, 1) < 1) return null;
				Change(bag, name, -1);
				inv.Changed();
				_quiet++;
				try { return inv.GetItem(prefab.m_itemData.m_shared.m_name, -1, false); }
				finally { _quiet--; }
			}
			return null;
		}

		// ---------------- weight and tooltip ----------------

		// What's inside weighs nothing: only the bag itself counts toward carry weight. Taken out, items weigh as usual.

		public const string HowItWorks =
			"Crafting materials you pick up go straight into it, and workbenches, forges and building draw from it. " +
			"Use it to look inside. Click a material to take a stack, or right-click to choose how many. " +
			"Ores and metals won't fit.";

		/// <summary>
		/// Its contents under the weight, then a Unique-style section (gold "Unique" heading and the how-it-works text
		/// in gold italics). Runs before the mod's own tooltip styling, which leaves that marked section as it is.
		/// </summary>
		[HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetTooltip),
			new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(bool), typeof(float), typeof(int), typeof(bool) })]
		[HarmonyPriority(Priority.High)]
		private static class Patch_Tooltip
		{
			private static void Postfix(ItemDrop.ItemData item, ref string __result)
			{
				if (!Is(item) || __result == null || __result.Contains("<link=\"lla_affixes\">")) return;
				int total = Total(item), kinds = Read(item).Count;
				string cap = Capacity > 0 ? $" / {Capacity:N0}" : "";
				string hex = Core.Tiers.GetHex(Core.Tier.Unique);
				string label = Core.Tiers.GetLabel(Core.Tier.Unique);
				if (!TooltipFonts.Active) label = "<b>" + label + "</b>";
				__result = __result.TrimEnd() +
				           $"\nHolds: <color=orange>{total:N0}{cap}</color> materials ({kinds} kinds)" +
				           $"\nPickups: <color=orange>{(PickupsOn(item) ? "On" : "Off")}</color>" +
				           "\n\n<link=\"lla_affixes\"></link>\n" +
				           $"<color={hex}>{TooltipFonts.Wrap(FontRole.Heading, GoldShine.Wrap(label))}</color>\n" +
				           $"<color={hex}>{TooltipFonts.Wrap(FontRole.Description, HowItWorks)}</color>\n";
			}
		}

		// ---------------- moving items out ----------------

		/// <summary>How many of this item fit in the inventory (existing stacks plus empty slots).</summary>
		private static int Room(Inventory inv, ItemDrop prefab)
		{
			ItemDrop.ItemData.SharedData s = prefab.m_itemData.m_shared;
			int free = inv.FindFreeStackSpace(s.m_name, Game.m_worldLevel);
			long total = (long)free + (long)inv.GetEmptySlots() * Mathf.Max(1, s.m_maxStackSize);
			return (int)Math.Min(total, int.MaxValue);
		}

		/// <summary>Adds up to this many to the inventory, in stacks; returns how many went in.</summary>
		private static int Put(Inventory inv, ItemDrop prefab, int amount)
		{
			amount = Mathf.Min(amount, Room(inv, prefab));
			int max = Mathf.Max(1, prefab.m_itemData.m_shared.m_maxStackSize), left = amount;
			_quiet++;
			try
			{
				while (left > 0)
				{
					ItemDrop.ItemData d = prefab.m_itemData.Clone();
					d.m_dropPrefab = prefab.gameObject;
					d.m_stack = Mathf.Min(left, max);
					d.m_worldLevel = (byte)Game.m_worldLevel;
					int chunk = d.m_stack;
					if (!inv.AddItem(d)) { left -= chunk - d.m_stack; break; }
					left -= chunk;
				}
			}
			finally { _quiet--; }
			return amount - left;
		}

		/// <summary>Takes up to this many out of the open bag: into the open chest if there is one, else your inventory.</summary>
		private static void TakeOut(string prefabName, int amount)
		{
			Player p = Player.m_localPlayer;
			InventoryGui gui = InventoryGui.instance;
			ItemDrop prefab = PrefabOf(prefabName);
			if (p == null || gui == null || _bag == null || prefab == null) return;
			Read(_bag).TryGetValue(prefabName, out int have);
			amount = Mathf.Min(amount, have);
			if (amount <= 0) return;
			Inventory dest = gui.m_currentContainer != null ? gui.m_currentContainer.GetInventory() : p.m_inventory;
			int put = Put(dest, prefab, amount);
			if (put <= 0)
			{
				p.Message(MessageHud.MessageType.Center, dest == p.m_inventory ? "$inventory_full" : "That chest is full");
				return;
			}
			Change(_bag, prefabName, -put);
			p.m_inventory.Changed();
			if (dest != p.m_inventory) dest.Changed();
		}

		/// <summary>Puts this item (from wherever it is) into the open bag; returns how many went in.</summary>
		private static int StoreItem(Inventory from, ItemDrop.ItemData item, int amount)
		{
			if (_bag == null || from == null || !Fits(item)) return 0;
			amount = Mathf.Min(Mathf.Min(amount, item.m_stack), Room(_bag));
			if (amount <= 0) return 0;
			string name = item.m_dropPrefab.name;
			_quiet++;
			try { from.RemoveItem(item, amount); }
			finally { _quiet--; }
			Change(_bag, name, amount);
			return amount;
		}

		private static void StoreAll()
		{
			Player p = Player.m_localPlayer;
			if (p == null || _bag == null) return;
			int n = 0;
			foreach (ItemDrop.ItemData it in new List<ItemDrop.ItemData>(p.m_inventory.GetAllItems()))
				if (Fits(it)) n += StoreItem(p.m_inventory, it, it.m_stack);
			p.m_inventory.Changed();
			p.Message(MessageHud.MessageType.TopLeft, n > 0 ? $"Stored {n:N0} materials in the bag" : "No materials to store");
		}

		// ---------------- using it ----------------

		private static ItemDrop.ItemData _bag;
		public static bool IsOpen => _bag != null && _root != null && _root.activeSelf;

		[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.UseItem))]
		private static class Patch_Use
		{
			[HarmonyPriority(Priority.First)]
			private static bool Prefix(Humanoid __instance, ItemDrop.ItemData item)
			{
				if (!Is(item) || __instance != Player.m_localPlayer) return true;
				InventoryGui gui = InventoryGui.instance;
				if (gui == null) return false;
				if (_bag == item && IsOpen) { Close(); return false; }
				if (!InventoryGui.IsVisible()) gui.Show(null);
				_bag = item;
				_rebuild = true;
				_focus = true;
				return false;
			}
		}

		private static void Close()
		{
			InventoryGui gui = InventoryGui.instance;
			if (_splitOpen) CloseSplit();
			if (_root != null && _root.activeSelf)
			{
				if (gui != null && _group != null && _group.IsActive && gui.m_playerGrid != null && gui.m_playerGrid.m_uiGroup != null)
					gui.SetActiveGroup(gui.m_playerGrid.m_uiGroup, false);
				_root.SetActive(false);
			}
			_bag = null;
		}

		// ---------------- the window ----------------

		private const int Cols = 8;
		private const float Pad = 20f, HeaderH = 64f, FooterH = 56f;

		private static GameObject _root;
		private static InventoryGrid _grid;
		private static RectTransform _gridRt;
		private static UIGroupHandler _group;
		private static TextMeshProUGUI _title, _count, _help, _empty;
		private static Button _storeButton, _pickupButton;
		private static TMP_Text _pickupLabel;
		private static Inventory _view;
		private static string _viewRaw;
		private static bool _failed, _rebuild, _focus;
		private static readonly List<string> ViewOrder = new List<string>();

		[HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.Update))]
		private static class Patch_GuiUpdate
		{
			private static void Postfix(InventoryGui __instance)
			{
				Player p = Player.m_localPlayer;
				if (_bag == null) { if (_root != null && _root.activeSelf) _root.SetActive(false); return; }
				if (p == null || !InventoryGui.IsVisible() || !p.m_inventory.ContainsItem(_bag)) { Close(); return; }
				if (_root == null)
				{
					if (_failed) return;
					try { Build(__instance); }
					catch (Exception ex) { _failed = true; Plugin.Log.LogWarning($"Bag of Holding window: {ex}"); return; }
				}
				if (!_root.activeSelf) _root.SetActive(true);
				try
				{
					Refresh();
					_grid.UpdateInventory(_view, p, __instance.m_dragItem);
					Amounts();
					HideHotkeys();
					Layout(__instance);
					Texts();
					if (_focus)
					{
						_focus = false;
						if (ZInput.IsGamepadActive() && _group != null) { __instance.SetActiveGroup(_group, true); _grid.m_selected = new Vector2i(0, 0); }
					}
				}
				catch (Exception ex) { _failed = true; Close(); Plugin.Log.LogWarning($"Bag of Holding window: {ex}"); }
			}
		}

		private static void Build(InventoryGui gui)
		{
			RectTransform crafting = gui.m_crafting;
			_root = new GameObject("LLA_BagOfHolding", typeof(RectTransform), typeof(CanvasGroup));
			var rt = (RectTransform)_root.transform;
			rt.SetParent(crafting.parent, false);
			rt.SetSiblingIndex(crafting.GetSiblingIndex() + 1);   // over the crafting panel
			rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
			rt.pivot = new Vector2(0f, 1f);
			rt.localScale = new Vector3(0.8f, 0.8f, 1f);
			var img = _root.AddComponent<Image>();
			img.color = new Color(0.02f, 0.015f, 0.01f, 0.95f);   // also stops clicks reaching the crafting panel below

			GameObject copy = Object.Instantiate(gui.m_playerGrid.gameObject, rt);
			copy.name = "LLA_BagGrid";
			_grid = copy.GetComponent<InventoryGrid>();
			_gridRt = (RectTransform)copy.transform;
			if (_grid.m_gridRoot != null)
				for (int i = _grid.m_gridRoot.childCount - 1; i >= 0; i--)
					Object.Destroy(_grid.m_gridRoot.GetChild(i).gameObject);
			_grid.m_elements.Clear();
			_grid.m_width = 0;
			_grid.m_height = 0;
			_grid.m_inventory = null;
			_grid.m_onSelected = OnSelected;
			_grid.m_onRightClick = OnRightClick;
			_grid.m_onEnter = gui.m_playerGrid.m_onEnter;
			_grid.CanDropDragOntoItem = gui.m_playerGrid.CanDropDragOntoItem;
			_grid.m_onReleased = null;
			_grid.OnSetTouchSelection = null;
			_grid.OnMoveToUpperInventoryGrid = null;
			_grid.OnMoveToLowerInventoryGrid = null;
			foreach (ScrollRect sr in copy.GetComponentsInChildren<ScrollRect>(true)) sr.enabled = false;
			if (_grid.m_scrollbar != null) _grid.m_scrollbar.gameObject.SetActive(false);
			_gridRt.anchorMin = _gridRt.anchorMax = new Vector2(0f, 1f);
			_gridRt.pivot = new Vector2(0f, 1f);

			UIGroupHandler group = copy.GetComponent<UIGroupHandler>();
			if (group == null)
			{
				UIGroupHandler like = gui.m_playerGrid.m_uiGroup;
				_root.SetActive(false);
				group = _root.AddComponent<UIGroupHandler>();
				group.m_canvasGroup = _root.GetComponent<CanvasGroup>();
				if (like != null) group.m_groupPriority = like.m_groupPriority;
				_root.SetActive(true);
			}
			group.m_defaultElement = null;
			group.m_enableWhenActiveAndGamepad = null;
			_grid.m_uiGroup = group;
			_group = group;
			var groups = new List<UIGroupHandler>(gui.m_uiGroups);
			if (!groups.Contains(group)) { groups.Add(group); gui.m_uiGroups = groups.ToArray(); }
			group.SetActive(false);

			TMP_FontAsset heading = TooltipFonts.Get(FontRole.Heading) ?? gui.m_armor?.font;
			TMP_FontAsset body = gui.m_armor != null ? gui.m_armor.font : heading;
			_title = Text(rt, "LLA_Title", heading, 26f, new Color32(0xE6, 0xB7, 0x52, 0xFF), TextAlignmentOptions.TopLeft);
			try { _title.outlineWidth = 0.18f; _title.outlineColor = new Color32(0, 0, 0, 255); }
			catch (Exception ex) { Plugin.Debug($"Bag of Holding title outline: {ex.Message}"); }
			_title.text = DisplayName;
			_count = Text(rt, "LLA_Count", body, 18f, new Color(0.85f, 0.82f, 0.75f), TextAlignmentOptions.TopRight);
			_help = Text(rt, "LLA_Help", body, 15f, new Color(0.62f, 0.6f, 0.55f), TextAlignmentOptions.TopLeft);
			_empty = Text(rt, "LLA_Empty", body, 18f, new Color(0.62f, 0.6f, 0.55f), TextAlignmentOptions.Center);
			_empty.text = "Empty. Materials you pick up go in here.";

			_storeButton = MakeButton(gui, rt, "LLA_BagStoreAll", "Store all", "JoyRStick", StoreAll);
			_pickupButton = MakeButton(gui, rt, "LLA_BagPickups", "Pickups: On", "JoyBack", TogglePickups);
			_pickupLabel = _pickupButton != null ? _pickupButton.GetComponentInChildren<TMP_Text>(true) : null;

			var frameGo = new GameObject("LLA_Frame", typeof(RectTransform));
			frameGo.transform.SetParent(rt, false);
			var frt = (RectTransform)frameGo.transform;
			frt.anchorMin = Vector2.zero;
			frt.anchorMax = Vector2.one;
			frt.offsetMin = frt.offsetMax = Vector2.zero;
			var frame = frameGo.AddComponent<Image>();
			frame.sprite = Weathering.Frame();
			frame.type = Image.Type.Sliced;
			frame.raycastTarget = false;
		}

		private static TextMeshProUGUI Text(RectTransform parent, string name, TMP_FontAsset font, float size, Color color, TextAlignmentOptions align)
		{
			var go = new GameObject(name, typeof(RectTransform));
			go.transform.SetParent(parent, false);
			TextMeshProUGUI t = UiText.Add(go, font);
			t.fontSize = size;
			t.color = color;
			t.alignment = align;
			t.enableWordWrapping = false;
			t.raycastTarget = false;
			var r = (RectTransform)go.transform;
			r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
			r.pivot = new Vector2(0f, 1f);
			return t;
		}

		/// <summary>A copy of the chest's "Take all" button, with our label, action and controller button.</summary>
		private static Button MakeButton(InventoryGui gui, RectTransform parent, string name, string label, string padKey, Action onClick)
		{
			Button original = gui.m_takeAllButton != null ? gui.m_takeAllButton : gui.m_stackAllButton;
			if (original == null) return null;
			GameObject go = Object.Instantiate(original.gameObject, parent, false);
			go.name = name;
			go.SetActive(true);
			Button b = go.GetComponent<Button>();
			b.onClick = new Button.ButtonClickedEvent();
			b.onClick.AddListener(() => onClick());
			b.interactable = true;
			foreach (Component c in go.GetComponentsInChildren<Component>(true))
				if (c != null && c.GetType().Name == "Localize") Object.Destroy(c);
			UITooltip tip = go.GetComponent<UITooltip>();
			if (tip != null) Object.Destroy(tip);
			UIGamePad pad = go.GetComponent<UIGamePad>();
			TMP_Text hintText = null;
			if (pad != null)
			{
				pad.m_zinputKey = padKey;
				pad.m_group = _group;
				pad.alternativeGroupHandler = null;
				if (pad.m_hint != null)
				{
					hintText = pad.m_hint.GetComponentInChildren<TMP_Text>(true);
					string glyph = null;
					try { glyph = Localization.instance.GetBoundKeyString(padKey, true); } catch { /* older game */ }
					if (hintText != null && !string.IsNullOrEmpty(glyph)) hintText.text = glyph;
				}
			}
			foreach (TMP_Text t in go.GetComponentsInChildren<TMP_Text>(true))
				if (t != hintText) { t.text = label; break; }
			var r = (RectTransform)go.transform;
			r.anchorMin = r.anchorMax = new Vector2(0f, 0f);
			r.pivot = new Vector2(0f, 0f);
			return b;
		}

		private static void TogglePickups()
		{
			if (_bag == null) return;
			SetPickups(_bag, !PickupsOn(_bag));
			Player.m_localPlayer?.Message(MessageHud.MessageType.TopLeft,
				PickupsOn(_bag) ? "Bag of Holding: materials you pick up go in the bag" : "Bag of Holding: materials you pick up go in your inventory");
		}

		/// <summary>The window's grid shows one square per material, sorted by name, with the full count.</summary>
		private static void Refresh()
		{
			string raw = _bag.m_customData != null && _bag.m_customData.TryGetValue(KeyContents, out string r) ? r : "";
			if (!_rebuild && _view != null && raw == _viewRaw) return;
			_rebuild = false;
			_viewRaw = raw;
			var entries = new List<KeyValuePair<string, ItemDrop>>();
			foreach (KeyValuePair<string, int> kv in Read(_bag))
			{
				ItemDrop d = PrefabOf(kv.Key);
				if (d != null) entries.Add(new KeyValuePair<string, ItemDrop>(kv.Key, d));
			}
			entries.Sort((a, b) => string.Compare(Localization.instance.Localize(a.Value.m_itemData.m_shared.m_name),
				Localization.instance.Localize(b.Value.m_itemData.m_shared.m_name), StringComparison.CurrentCultureIgnoreCase));
			int rows = Mathf.Max(4, (entries.Count + Cols - 1) / Cols);
			if (_view == null || _view.m_height != rows) _view = new Inventory("LLA_BagOfHolding", null, Cols, rows);
			_view.m_inventory.Clear();
			ViewOrder.Clear();
			Dictionary<string, int> counts = Read(_bag);
			for (int i = 0; i < entries.Count; i++)
			{
				ItemDrop d = entries[i].Value;
				ItemDrop.ItemData it = d.m_itemData.Clone();
				it.m_dropPrefab = d.gameObject;
				it.m_stack = counts[entries[i].Key];
				it.m_gridPos = new Vector2i(i % Cols, i / Cols);
				_view.m_inventory.Add(it);
				ViewOrder.Add(entries[i].Key);
			}
		}

		private static string PrefabAt(Vector2i pos)
		{
			int i = pos.y * Cols + pos.x;
			return pos.x >= 0 && pos.x < Cols && i >= 0 && i < ViewOrder.Count ? ViewOrder[i] : null;
		}

		/// <summary>The full count on each square ("1250", "12.5k"), not vanilla's "count/stack size".</summary>
		private static void Amounts()
		{
			for (int i = 0; i < _grid.m_elements.Count; i++)
			{
				InventoryElement el = _grid.m_elements[i];
				if (el == null || el.m_amount == null || i >= ViewOrder.Count) continue;
				ItemDrop.ItemData it = _view.GetItemAt(i % Cols, i / Cols);
				if (it == null) continue;
				int n = it.m_stack;
				el.m_amount.text = n < 10000 ? n.ToString() : (n / 1000f).ToString(n < 100000 ? "0.#" : "0") + "k";
				if (!el.m_amount.gameObject.activeSelf) el.m_amount.gameObject.SetActive(true);
			}
		}

		private static void HideHotkeys()
		{
			foreach (InventoryElement el in _grid.m_elements)
			{
				if (el == null) continue;
				foreach (TMP_Text t in el.GetComponentsInChildren<TMP_Text>(true))
					if (t != el.m_amount && t != el.m_quality && !t.name.StartsWith("LLA_") && t.gameObject.activeSelf) t.gameObject.SetActive(false);
			}
		}

		private static int _lastRows = -1;

		/// <summary>Over the crafting panel, top-aligned with it; scaled down if a full bag would run off its bottom.</summary>
		private static void Layout(InventoryGui gui)
		{
			var rt = (RectTransform)_root.transform;
			if (_grid.m_width <= 0) return;
			if (_lastRows != _grid.m_height)
			{
				_lastRows = _grid.m_height;
				_gridRt.sizeDelta = _grid.GetWidgetSize();
			}
			float scale = Mathf.Max(0.0001f, rt.lossyScale.x);

			var corners = new Vector3[4];
			float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
			foreach (InventoryElement el in _grid.m_elements)
			{
				if (el == null) continue;
				((RectTransform)el.transform).GetWorldCorners(corners);
				minX = Mathf.Min(minX, corners[0].x); maxX = Mathf.Max(maxX, corners[2].x);
				minY = Mathf.Min(minY, corners[0].y); maxY = Mathf.Max(maxY, corners[2].y);
			}
			if (minX > maxX) return;
			float gridW = (maxX - minX) / scale, gridH = (maxY - minY) / scale;
			float w = gridW + Pad * 2f, h = gridH + Pad * 2f + HeaderH + FooterH;
			rt.sizeDelta = new Vector2(w, h);

			// Fit inside the crafting panel's height (never bigger than 0.8 of the bag's scale).
			gui.m_crafting.GetWorldCorners(corners);
			float left = corners[0].x, top = corners[1].y, bottom = corners[0].y;
			float parentScale = rt.parent != null ? Mathf.Max(0.0001f, rt.parent.lossyScale.x) : 1f;
			float fit = (top - bottom) / parentScale / h;
			float want = Mathf.Clamp(Mathf.Min(0.8f, fit), 0.4f, 0.8f);
			if (Mathf.Abs(rt.localScale.x - want) > 0.005f) rt.localScale = new Vector3(want, want, 1f);
			scale = Mathf.Max(0.0001f, rt.lossyScale.x);

			Vector3 at = new Vector3(left, top, rt.position.z);
			if ((rt.position - at).sqrMagnitude > 0.01f) rt.position = at;

			Vector3 wantGrid = new Vector3(at.x + Pad * scale, at.y - (Pad + HeaderH) * scale, 0f);
			Vector3 delta = new Vector3(wantGrid.x - minX, wantGrid.y - maxY, 0f);
			if (delta.sqrMagnitude > 0.25f) _gridRt.position += delta;

			Place(_title.rectTransform, Pad, Pad - 4f, w * 0.6f, 32f);
			Place(_count.rectTransform, w * 0.45f, Pad, w * 0.55f - Pad, 26f);
			Place(_help.rectTransform, Pad, Pad + 32f, w - Pad * 2f, 22f);
			Place(_empty.rectTransform, Pad, Pad + HeaderH, w - Pad * 2f, gridH);
			float bw = (w - Pad * 3f) / 2f;
			PlaceButton(_storeButton, Pad, bw);
			PlaceButton(_pickupButton, Pad * 2f + bw, bw);
		}

		private static void Place(RectTransform r, float x, float y, float w, float h)
		{
			r.anchoredPosition = new Vector2(x, -y);
			r.sizeDelta = new Vector2(w, h);
		}

		private static void PlaceButton(Button b, float x, float w)
		{
			if (b == null) return;
			var r = (RectTransform)b.transform;
			r.anchoredPosition = new Vector2(x, Pad * 0.6f);
			r.sizeDelta = new Vector2(w, Mathf.Max(36f, r.sizeDelta.y > 1f ? Mathf.Min(r.sizeDelta.y, FooterH - 10f) : 40f));
		}

		private static void Texts()
		{
			Player p = Player.m_localPlayer;
			int total = Total(_bag);
			_count.text = Capacity > 0 ? $"{total:N0} / {Capacity:N0}" : $"{total:N0} materials";
			bool pad = ZInput.IsGamepadActive();
			bool chest = InventoryGui.instance != null && InventoryGui.instance.m_currentContainer != null;
			string where = chest ? "to the chest" : "";
			_help.text = pad
				? $"A: take a stack {where}   X: choose amount"
				: $"Click: take a stack {where}   Right-click: choose amount   Drop materials here to store";
			_empty.gameObject.SetActive(ViewOrder.Count == 0);
			if (_pickupLabel != null) _pickupLabel.text = PickupsOn(_bag) ? "Pickups: On" : "Pickups: Off";
		}

		private static void OnSelected(InventoryGrid grid, ItemDrop.ItemData item, Vector2i pos, InventoryGrid.Modifier mod)
		{
			InventoryGui gui = InventoryGui.instance;
			Player p = Player.m_localPlayer;
			if (gui == null || p == null || _bag == null) return;
			// Dropping something carried onto the bag: store it.
			if (gui.m_dragItem != null)
			{
				ItemDrop.ItemData drag = gui.m_dragItem;
				if (!Fits(drag))
				{
					p.Message(MessageHud.MessageType.Center, Is(drag) ? "A bag can't hold itself" : "Only crafting materials go in the bag");
					return;
				}
				int amount = gui.m_dragAmount > 0 ? gui.m_dragAmount : drag.m_stack;
				int stored = StoreItem(gui.m_dragInventory ?? p.m_inventory, drag, amount);
				if (stored <= 0) { p.Message(MessageHud.MessageType.Center, "The bag is full"); return; }
				gui.m_dragInventory?.Changed();
				p.m_inventory.Changed();
				gui.SetupDragItem(null, null, 1);
				return;
			}
			string name = PrefabAt(pos);
			if (name == null) return;
			if (mod == InventoryGrid.Modifier.Split) { ShowSplit(name); return; }
			Read(_bag).TryGetValue(name, out int have);
			ItemDrop d = PrefabOf(name);
			int take = mod == InventoryGrid.Modifier.Move ? have : Mathf.Max(1, d != null ? d.m_itemData.m_shared.m_maxStackSize : 1);
			TakeOut(name, take);
		}

		private static void OnRightClick(InventoryGrid grid, ItemDrop.ItemData item, Vector2i pos)
		{
			string name = PrefabAt(pos);
			if (name != null) ShowSplit(name);
		}

		// ---------------- choosing an amount (the game's own split window) ----------------

		private static bool _splitOpen;
		private static string _splitName;

		private static void ShowSplit(string name)
		{
			InventoryGui gui = InventoryGui.instance;
			if (gui == null || gui.m_splitDialog == null || _bag == null) return;
			Read(_bag).TryGetValue(name, out int have);
			ItemDrop d = PrefabOf(name);
			if (have <= 0 || d == null) return;
			if (have == 1) { TakeOut(name, 1); return; }
			SplitDialog dlg = gui.m_splitDialog;
			_splitName = name;
			_splitOpen = true;
			dlg.UpdateLimits(have, false);
			dlg.UpdateIcon(d.m_itemData.GetIcon(), Localization.instance.Localize(d.m_itemData.m_shared.m_name));
			dlg.SplitAccepted -= SplitOk;
			dlg.SplitCanceled -= SplitCancel;
			dlg.SplitAccepted += SplitOk;
			dlg.SplitCanceled += SplitCancel;
			dlg.SetActive(true);
		}

		private static void SplitOk()
		{
			InventoryGui gui = InventoryGui.instance;
			if (!_splitOpen || gui == null) return;
			int amount = Mathf.RoundToInt(gui.m_splitDialog.SliderValue);
			string name = _splitName;
			CloseSplit();
			if (name != null && amount > 0) TakeOut(name, amount);
		}

		private static void SplitCancel() => CloseSplit();

		private static void CloseSplit()
		{
			_splitOpen = false;
			_splitName = null;
			InventoryGui gui = InventoryGui.instance;
			if (gui == null || gui.m_splitDialog == null) return;
			gui.m_splitDialog.SplitAccepted -= SplitOk;
			gui.m_splitDialog.SplitCanceled -= SplitCancel;
			if (gui.m_splitDialog.IsActive) gui.m_splitDialog.SetActive(false);
		}

		/// <summary>The game's Enter key (and its own buttons) call these for the split window: ours when it's ours.</summary>
		[HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.OnSplitOk))]
		private static class Patch_SplitOk
		{
			private static bool Prefix()
			{
				if (!_splitOpen) return true;
				SplitOk();
				return false;
			}
		}

		[HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.OnSplitCancel))]
		private static class Patch_SplitCancel
		{
			private static bool Prefix()
			{
				if (!_splitOpen) return true;
				CloseSplit();
				return false;
			}
		}

		[HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.Hide))]
		private static class Patch_Hide
		{
			private static void Postfix() { if (_bag != null) Close(); }
		}
	}
}
