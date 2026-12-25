using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LegendaryLoot.Bags
{
	/// <summary>
	/// The equipment panel beside the inventory: four rows of four, plus one more:
	///   Armor (head, cape, chest, legs) · Utility (4, all worn at once) · Trinkets (4; one from vanilla Valheim) ·
	///   Food (4, eat from here) · Ammo (4, bows and crossbows shoot from the first slot that fits).
	///
	/// The items live in three hidden rows at the bottom of the player's own inventory (rows 9-11, past vanilla's
	/// maximum of 9), so saving, weight, dying, eating, ammo and equipping all keep working as vanilla does. The bag
	/// grid only shows the visible rows, and new items never go into the hidden ones. Steps aside when ExtraSlots or
	/// AzuExtendedPlayerInventory is installed.
	/// </summary>
	public static class EquipPanel
	{
		public const int HiddenTop = 9, TotalHeight = 12, Cols = 4, SectionCount = 5;
		public const int Armor = 0, Utility = 1, Trinket = 2, Food = 3, Ammo = 4;

		private static readonly string[] Headers = { "Armor", "Utility", "Trinkets", "Food", "Ammo" };
		private const float Gap = 4f, HeaderH = 30f, DividerGap = 10f, Pad = 20f;

		private static readonly string[][] Labels =
		{
			new[] { "Head", "Cape", "Chest", "Legs" },
			new[] { "", "", "", "" },
			new[] { "", "", "", "" },
			new[] { "", "", "", "" },
			new[] { "", "", "", "" },
		};

		private static bool? _otherMod;
		/// <summary>ExtraSlots or AzuExtendedPlayerInventory is installed: leave the gear to them.</summary>
		public static bool OtherSlotMod
		{
			get
			{
				if (_otherMod == null)
				{
					_otherMod = Chainloader.PluginInfos.ContainsKey("shudnal.ExtraSlots")
					            || Chainloader.PluginInfos.ContainsKey("Azumatt.AzuExtendedPlayerInventory");
					if (_otherMod.Value) Plugin.Debug("ExtraSlots or AzuExtendedPlayerInventory found: the LLA equipment panel stays off.");
				}
				return _otherMod.Value;
			}
		}

		/// <summary>The panel is on (settings, no other slot mod).</summary>
		public static bool On =>
			Plugin.InventoryEnabled != null && Plugin.InventoryEnabled.Value && Plugin.EquipPanel.Value && !OtherSlotMod;

		private static bool Mine(Inventory inv)
		{
			Player p = Player.m_localPlayer;
			return inv != null && p != null && inv == p.m_inventory && inv.GetHeight() >= TotalHeight && inv.GetWidth() >= 8;
		}

		// ---------------- positions ----------------

		public static Vector2i ToBag(int section, int slot) => new Vector2i((section % 2) * Cols + slot, HiddenTop + section / 2);

		public static bool FromBag(Vector2i pos, out int section, out int slot)
		{
			section = slot = -1;
			if (pos.y < HiddenTop || pos.y >= TotalHeight || pos.x < 0 || pos.x >= Cols * 2) return false;
			section = (pos.y - HiddenTop) * 2 + pos.x / Cols;
			slot = pos.x % Cols;
			return section < SectionCount;
		}

		private static int SectionOf(ItemDrop.ItemData item) => FromBag(item.m_gridPos, out int s, out _) ? s : -1;

		// ---------------- what goes where ----------------

		private static readonly HashSet<string> VanillaItems = new HashSet<string>();

		/// <summary>Remembers vanilla's items before other mods add theirs (they do it after ObjectDB wakes).</summary>
		[HarmonyPatch(typeof(ObjectDB), nameof(ObjectDB.Awake))]
		private static class Patch_VanillaItems
		{
			[HarmonyPriority(Priority.First)]
			private static void Prefix(ObjectDB __instance)
			{
				if (VanillaItems.Count > 0 || __instance.m_items == null) return;
				foreach (GameObject go in __instance.m_items) if (go != null) VanillaItems.Add(go.name);
			}
		}

		private static string PrefabName(ItemDrop.ItemData item) =>
			item.m_dropPrefab != null ? item.m_dropPrefab.name : item.m_shared.m_name ?? "";

		private static bool IsVanillaTrinket(ItemDrop.ItemData item) =>
			item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Trinket && VanillaItems.Contains(PrefabName(item));

		/// <summary>
		/// Hunter Legacy's quivers and Magic Supremacy's tomes. Those mods wear them in slots of their own (the item stays
		/// in the bag), so they never go in the panel, and only one of them can be worn at a time.
		/// </summary>
		public static bool IsQuiverOrTome(ItemDrop.ItemData item)
		{
			string n = PrefabName(item);
			return n.IndexOf("quiver", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("tome", StringComparison.OrdinalIgnoreCase) >= 0;
		}

		private static bool HasWord(ItemDrop.ItemData item, string word)
		{
			string name = Localization.instance != null ? Localization.instance.Localize(item.m_shared.m_name) : item.m_shared.m_name;
			return System.Text.RegularExpressions.Regex.IsMatch(name ?? "", $@"\b{word}\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
		}

		/// <summary>Megingjord and other belts: one at a time.</summary>
		private static bool IsBelt(ItemDrop.ItemData item) =>
			PrefabName(item).IndexOf("belt", StringComparison.OrdinalIgnoreCase) >= 0 || HasWord(item, "belt");

		/// <summary>Magic Supremacy's Inspiration Rings and other rings: two at a time.</summary>
		private static bool IsRing(ItemDrop.ItemData item) =>
			PrefabName(item).IndexOf("InspirationTrinket", StringComparison.OrdinalIgnoreCase) >= 0 || HasWord(item, "ring");

		public const int MaxBelts = 1, MaxRings = 2;

		public static int SectionFor(ItemDrop.ItemData item)
		{
			switch (item.m_shared.m_itemType)
			{
				case ItemDrop.ItemData.ItemType.Helmet:
				case ItemDrop.ItemData.ItemType.Shoulder:
				case ItemDrop.ItemData.ItemType.Chest:
				case ItemDrop.ItemData.ItemType.Legs: return Armor;
				case ItemDrop.ItemData.ItemType.Trinket: return IsQuiverOrTome(item) ? -1 : Trinket;
				case ItemDrop.ItemData.ItemType.Utility: return IsQuiverOrTome(item) ? -1 : Utility;
				case ItemDrop.ItemData.ItemType.Consumable: return Food;
				case ItemDrop.ItemData.ItemType.Ammo:
				case ItemDrop.ItemData.ItemType.AmmoNonEquipable: return Ammo;
				default: return -1;
			}
		}

		private static int ArmorSlot(ItemDrop.ItemData item)
		{
			switch (item.m_shared.m_itemType)
			{
				case ItemDrop.ItemData.ItemType.Helmet: return 0;
				case ItemDrop.ItemData.ItemType.Shoulder: return 1;
				case ItemDrop.ItemData.ItemType.Chest: return 2;
				case ItemDrop.ItemData.ItemType.Legs: return 3;
				default: return -1;
			}
		}

		public static bool Accepts(int section, int slot, ItemDrop.ItemData item)
		{
			if (item == null) return true;
			if (SectionFor(item) != section) return false;
			return section != Armor || ArmorSlot(item) == slot;
		}

		// ---------------- the bag never fills the hidden rows ----------------

		private static int Visible => Mathf.Clamp(InventoryTweaks.CurrentVisible, 1, HiddenTop);

		[HarmonyPatch(typeof(Inventory), nameof(Inventory.FindEmptySlot))]
		private static class Patch_FindEmptySlot
		{
			private static bool Prefix(Inventory __instance, bool topFirst, ref Vector2i __result)
			{
				if (!Mine(__instance)) return true;
				__result = FreeBagSlot(__instance, topFirst);
				return false;
			}
		}

		[HarmonyPatch(typeof(Inventory), nameof(Inventory.GetEmptySlots))]
		private static class Patch_GetEmptySlots
		{
			private static bool Prefix(Inventory __instance, ref int __result)
			{
				if (!Mine(__instance)) return true;
				int used = 0, rows = Visible;
				foreach (ItemDrop.ItemData it in __instance.m_inventory) if (it.m_gridPos.y < rows) used++;
				__result = Mathf.Max(0, rows * __instance.GetWidth() - used);
				return false;
			}
		}

		[HarmonyPatch(typeof(Inventory), nameof(Inventory.HaveEmptySlot))]
		private static class Patch_HaveEmptySlot
		{
			private static bool Prefix(Inventory __instance, ref bool __result)
			{
				if (!Mine(__instance)) return true;
				__result = FreeBagSlot(__instance, true).x >= 0;
				return false;
			}
		}

		public static Vector2i FreeBagSlot(Inventory inv, bool topFirst = true)
		{
			int w = inv.GetWidth(), rows = Visible;
			for (int i = 0; i < rows; i++)
			{
				int y = topFirst ? i : rows - 1 - i;
				for (int x = 0; x < w; x++)
					if (inv.GetItemAt(x, y) == null) return new Vector2i(x, y);
			}
			return new Vector2i(-1, -1);
		}

		/// <summary>"Stack all" into a chest leaves your food and ammo slots alone.</summary>
		[HarmonyPatch(typeof(Inventory), nameof(Inventory.StackAll))]
		private static class Patch_StackAll
		{
			private static void Prefix(Inventory fromInventory, out List<ItemDrop.ItemData> __state)
			{
				__state = null;
				if (!Mine(fromInventory)) return;
				__state = fromInventory.m_inventory;
				fromInventory.m_inventory = __state.FindAll(it => it.m_gridPos.y < HiddenTop);
			}

			private static void Finalizer(Inventory fromInventory, List<ItemDrop.ItemData> __state)
			{
				if (__state == null) return;
				List<ItemDrop.ItemData> left = fromInventory.m_inventory;
				foreach (ItemDrop.ItemData it in __state)
					if (it.m_gridPos.y >= HiddenTop && !left.Contains(it)) left.Add(it);
				fromInventory.m_inventory = left;
				fromInventory.Changed();
			}
		}

		/// <summary>Your saved character loads with the hidden rows in place, so their items keep their slots.</summary>
		[HarmonyPatch(typeof(Player), nameof(Player.Load))]
		private static class Patch_Load
		{
			private static void Prefix(Player __instance)
			{
				if (On && __instance.m_inventory != null && __instance.m_inventory.GetWidth() >= 8 && __instance.m_inventory.GetHeight() < TotalHeight)
					__instance.m_inventory.SetHeight(TotalHeight);
			}
		}

		/// <summary>
		/// When the world keeps your equipment on death (the Casual death penalty, or "keep equipment" in the world
		/// modifiers), the food and ammo in the panel count as equipment too: they stay with you instead of going to the
		/// grave or being deleted. Held aside while the game empties your inventory, then put back in their slots.
		/// </summary>
		private static List<ItemDrop.ItemData> KeepFoodAndAmmo(Inventory inv)
		{
			Player p = Player.m_localPlayer;
			if (!On || p == null || inv != p.m_inventory || inv.GetHeight() < TotalHeight) return null;
			if (ZoneSystem.instance == null || !ZoneSystem.instance.GetGlobalKey(GlobalKeys.DeathKeepEquip)) return null;
			var kept = inv.m_inventory.FindAll(it =>
			{
				int sec = SectionOf(it);
				return (sec == Food || sec == Ammo) && !it.m_equipped;
			});
			if (kept.Count == 0) return null;
			foreach (ItemDrop.ItemData it in kept) inv.m_inventory.Remove(it);
			return kept;
		}

		private static void PutBack(Inventory inv, List<ItemDrop.ItemData> kept)
		{
			if (kept == null) return;
			foreach (ItemDrop.ItemData it in kept) if (!inv.m_inventory.Contains(it)) inv.m_inventory.Add(it);
			inv.Changed();
		}

		[HarmonyPatch(typeof(Inventory), nameof(Inventory.MoveInventoryToGrave))]
		private static class Patch_GraveKeep
		{
			[HarmonyPriority(Priority.First)]
			private static void Prefix(Inventory original, out List<ItemDrop.ItemData> __state) => __state = KeepFoodAndAmmo(original);
			[HarmonyPriority(Priority.Last)]
			private static void Postfix(Inventory original, List<ItemDrop.ItemData> __state) => PutBack(original, __state);
		}

		[HarmonyPatch(typeof(Inventory), nameof(Inventory.RemoveUnequipped))]
		private static class Patch_DeleteKeep
		{
			private static void Prefix(Inventory __instance, out List<ItemDrop.ItemData> __state) => __state = KeepFoodAndAmmo(__instance);
			private static void Postfix(Inventory __instance, List<ItemDrop.ItemData> __state) => PutBack(__instance, __state);
		}

		/// <summary>Your grave gets everything, packed into normal rows.</summary>
		[HarmonyPatch(typeof(Inventory), nameof(Inventory.MoveInventoryToGrave))]
		private static class Patch_Grave
		{
			private static void Postfix(Inventory __instance, Inventory original)
			{
				Player p = Player.m_localPlayer;
				if (p == null || original != p.m_inventory || __instance.GetHeight() < TotalHeight) return;
				int w = __instance.GetWidth(), maxY = 0;
				var fixedUp = new List<ItemDrop.ItemData>();
				foreach (ItemDrop.ItemData it in __instance.m_inventory) if (it.m_gridPos.y >= Visible) fixedUp.Add(it);
				foreach (ItemDrop.ItemData it in fixedUp)
				{
					bool placed = false;
					for (int y = 0; y < TotalHeight && !placed; y++)
					for (int x = 0; x < w && !placed; x++)
						if (__instance.GetItemAt(x, y) == null) { it.m_gridPos = new Vector2i(x, y); placed = true; }
				}
				foreach (ItemDrop.ItemData it in __instance.m_inventory) maxY = Mathf.Max(maxY, it.m_gridPos.y);
				__instance.SetHeight(Mathf.Max(4, maxY + 1));
				__instance.Changed();
			}
		}

		// ---------------- equipping ----------------

		/// <summary>Taking off something worn in the panel moves it into your bag.</summary>
		[HarmonyPatch(typeof(Player), nameof(Player.ToggleEquipped))]
		private static class Patch_Toggle
		{
			private static bool Prefix(Player __instance, ItemDrop.ItemData item, ref bool __result)
			{
				if (__instance != Player.m_localPlayer || item == null || !Mine(__instance.m_inventory)) return true;
				int s = SectionOf(item);
				if (s != Armor && s != Utility && s != Trinket) return true;
				__result = TakeOff(__instance, item);
				return false;
			}
		}

		private static bool TakeOff(Player p, ItemDrop.ItemData item)
		{
			Inventory inv = p.m_inventory;
			Vector2i free = FreeBagSlot(inv);
			if (free.x < 0)
			{
				p.Message(MessageHud.MessageType.Center, "$inventory_full");
				return false;
			}
			item.m_gridPos = free;
			if (p.IsItemEquiped(item)) p.UnequipItem(item);
			else item.m_equipped = false;
			inv.Changed();
			return true;
		}

		/// <summary>Bows and crossbows shoot from the ammo slots first, first slot first.</summary>
		[HarmonyPatch(typeof(Attack), nameof(Attack.FindAmmo))]
		private static class Patch_FindAmmo
		{
			private static bool Prefix(Humanoid character, ItemDrop.ItemData weapon, ref ItemDrop.ItemData __result)
			{
				if (character == null || character != Player.m_localPlayer || weapon == null || string.IsNullOrEmpty(weapon.m_shared.m_ammoType)) return true;
				Inventory inv = character.GetInventory();
				if (!Mine(inv)) return true;
				for (int i = 0; i < Cols; i++)
				{
					Vector2i at = ToBag(Ammo, i);
					ItemDrop.ItemData a = inv.GetItemAt(at.x, at.y);
					if (a != null && a.m_shared.m_ammoType == weapon.m_shared.m_ammoType) { __result = a; return false; }
				}
				return true;
			}
		}

		// Extra utility items and trinkets: worn alongside vanilla's one of each.
		private static readonly List<ItemDrop.ItemData> Extras = new List<ItemDrop.ItemData>();
		private static readonly HashSet<int> AddedEffects = new HashSet<int>();
		private static readonly Dictionary<ItemDrop.ItemData, int> WornLast = new Dictionary<ItemDrop.ItemData, int>();

		[HarmonyPatch(typeof(Player), nameof(Player.GetBodyArmor))]
		private static class Patch_Armor
		{
			private static void Postfix(Player __instance, ref float __result)
			{
				if (__instance != Player.m_localPlayer) return;
				foreach (ItemDrop.ItemData it in Extras) __result += it.GetArmor();
			}
		}

		[HarmonyPatch(typeof(Player), nameof(Player.GetEquipmentMovementModifier))]
		private static class Patch_Movement
		{
			private static void Postfix(Player __instance, ref float __result)
			{
				if (__instance != Player.m_localPlayer) return;
				foreach (ItemDrop.ItemData it in Extras) __result += it.m_shared.m_movementModifier;
			}
		}

		[HarmonyPatch(typeof(Player), nameof(Player.ApplyArmorDamageMods))]
		private static class Patch_DamageMods
		{
			private static void Postfix(Player __instance, ref HitData.DamageModifiers mods)
			{
				if (__instance != Player.m_localPlayer) return;
				foreach (ItemDrop.ItemData it in Extras) mods.Apply(it.m_shared.m_damageModifiers);
			}
		}

		[HarmonyPatch(typeof(Player), nameof(Player.Update))]
		private static class Patch_Sync
		{
			private static float _next;

			private static void Postfix(Player __instance)
			{
				if (__instance != Player.m_localPlayer || Time.time < _next) return;
				_next = Time.time + 0.2f;
				try
				{
					if (On && Mine(__instance.m_inventory) && !__instance.IsDead()) Sync(__instance);
					else if (Extras.Count > 0 || AddedEffects.Count > 0) ClearExtras(__instance);
				}
				catch (Exception ex) { Plugin.Log.LogWarning($"Equipment panel: {ex.Message}"); }
			}
		}

		private static ItemDrop.ItemData At(Inventory inv, int section, int slot)
		{
			Vector2i p = ToBag(section, slot);
			return inv.GetItemAt(p.x, p.y);
		}

		private static void Sync(Player p)
		{
			Inventory inv = p.m_inventory;
			bool changed = false;

			// 1) Something worn was dragged out of the panel into the bag: take it off.
			foreach (KeyValuePair<ItemDrop.ItemData, int> kv in WornLast)
			{
				ItemDrop.ItemData it = kv.Key;
				if (!inv.ContainsItem(it) || it.m_gridPos.y >= HiddenTop || !it.m_equipped) continue;
				if (p.IsItemEquiped(it)) p.UnequipItem(it);
				it.m_equipped = false;
				changed = true;
			}

			// 2) Wrong item in a slot (swapped in by a drag): back into the bag, or into its own slot.
			foreach (ItemDrop.ItemData it in new List<ItemDrop.ItemData>(inv.m_inventory))
			{
				if (!FromBag(it.m_gridPos, out int s, out int slot) || Accepts(s, slot, it)) continue;
				int want = SectionFor(it);
				if (want == Armor && At(inv, Armor, ArmorSlot(it)) == null) { it.m_gridPos = ToBag(Armor, ArmorSlot(it)); changed = true; continue; }
				Vector2i free = FreeBagSlot(inv);
				if (free.x >= 0) { it.m_gridPos = free; if (!p.IsItemEquiped(it)) it.m_equipped = false; changed = true; }
			}

			// 3) Armor: what you wear sits in its slot; an item put in a slot gets worn.
			ItemDrop.ItemData[] worn = { p.m_helmetItem, p.m_shoulderItem, p.m_chestItem, p.m_legItem };
			for (int i = 0; i < 4; i++)
			{
				ItemDrop.ItemData e = worn[i], x = At(inv, Armor, i);
				Vector2i slotPos = ToBag(Armor, i);
				if (e != null && inv.ContainsItem(e) && e.m_gridPos != slotPos)
				{
					if (x != null) x.m_gridPos = e.m_gridPos;
					e.m_gridPos = slotPos;
					changed = true;
				}
				else if (e == null && x != null) p.EquipItem(x);
			}

			// 4) Utility and trinkets: vanilla's one goes in the panel; everything there is worn.
			changed |= Gather(p, inv, p.m_utilityItem);
			changed |= Gather(p, inv, p.m_trinketItem);

			// Only one of vanilla's trinkets at a time (it's the one with the adrenaline).
			ItemDrop.ItemData vanillaTrinket = null;
			for (int i = 0; i < Cols; i++)
			{
				ItemDrop.ItemData t = At(inv, Trinket, i);
				if (t == null || !IsVanillaTrinket(t)) continue;
				if (vanillaTrinket == null) { vanillaTrinket = t; continue; }
				if (t == p.m_trinketItem) { ItemDrop.ItemData keep = t; t = vanillaTrinket; vanillaTrinket = keep; }
				Vector2i free = FreeBagSlot(inv);
				if (free.x >= 0)
				{
					t.m_gridPos = free;
					t.m_equipped = false;
					changed = true;
					p.Message(MessageHud.MessageType.Center, "Only one Valheim trinket can be worn at a time");
				}
			}
			if (vanillaTrinket != null && p.m_trinketItem != vanillaTrinket) p.EquipItem(vanillaTrinket);

			// One belt, two rings: extras go back to the bag (what was already worn stays).
			changed |= Limit(p, inv, Utility, IsBelt, MaxBelts, "Only one belt can be worn at a time");
			changed |= Limit(p, inv, Trinket, IsRing, MaxRings, "Only two rings can be worn at a time");
			changed |= OneQuiverOrTome(p, inv, null);

			Extras.Clear();
			for (int s = Utility; s <= Trinket; s++)
			for (int i = 0; i < Cols; i++)
			{
				ItemDrop.ItemData it = At(inv, s, i);
				if (it == null) continue;
				if (it == p.m_utilityItem || it == p.m_trinketItem) continue;
				ItemDrop.ItemData.ItemType type = it.m_shared.m_itemType;
				if (type == ItemDrop.ItemData.ItemType.Utility && p.m_utilityItem == null) { p.EquipItem(it); continue; }
				if (type == ItemDrop.ItemData.ItemType.Trinket && p.m_trinketItem == null) { p.EquipItem(it); continue; }
				if (!it.m_equipped) { it.m_equipped = true; changed = true; }
				Extras.Add(it);
			}

			// Anything in the bag marked as worn but not really worn (an extra dropped and picked up again).
			foreach (ItemDrop.ItemData it in inv.m_inventory)
				if (it.m_equipped && it.m_gridPos.y < HiddenTop && !p.IsItemEquiped(it)) { it.m_equipped = false; changed = true; }

			UpdateEffects(p);

			WornLast.Clear();
			foreach (ItemDrop.ItemData it in inv.m_inventory)
			{
				int s = SectionOf(it);
				if ((s == Armor || s == Utility || s == Trinket) && it.m_equipped) WornLast[it] = s;
			}
			if (changed) inv.Changed();
		}

		/// <summary>
		/// Keeps at most <paramref name="max"/> items of a kind in a panel section. Items worn before (and vanilla's own
		/// utility item) are kept first; the rest go back to the bag.
		/// </summary>
		private static bool Limit(Player p, Inventory inv, int section, Func<ItemDrop.ItemData, bool> kind, int max, string message)
		{
			var found = new List<ItemDrop.ItemData>();
			for (int i = 0; i < Cols; i++)
			{
				ItemDrop.ItemData it = At(inv, section, i);
				if (it != null && kind(it)) found.Add(it);
			}
			if (found.Count <= max) return false;
			found.Sort((a, b) => Rank(p, b).CompareTo(Rank(p, a)));
			bool changed = false;
			for (int i = max; i < found.Count; i++)
			{
				ItemDrop.ItemData it = found[i];
				Vector2i free = FreeBagSlot(inv);
				if (free.x < 0) continue;
				if (p.IsItemEquiped(it)) p.UnequipItem(it, false);
				it.m_gridPos = free;
				it.m_equipped = false;
				changed = true;
			}
			if (changed) p.Message(MessageHud.MessageType.Center, message);
			return changed;
		}

		private static int Rank(Player p, ItemDrop.ItemData it) =>
			(it == p.m_utilityItem || it == p.m_trinketItem ? 2 : 0) + (WornLast.ContainsKey(it) ? 1 : 0);

		/// <summary>
		/// Only one quiver or tome worn: takes off every other one (keeping <paramref name="keep"/>, or the first found).
		/// Their mods' own "is it equipped" answer counts their slots.
		/// </summary>
		private static bool OneQuiverOrTome(Player p, Inventory inv, ItemDrop.ItemData keep)
		{
			bool changed = false;
			foreach (ItemDrop.ItemData it in new List<ItemDrop.ItemData>(inv.m_inventory))
			{
				if (it == keep || !IsQuiverOrTome(it) || !p.IsItemEquiped(it)) continue;
				if (keep == null) { keep = it; continue; }
				p.UnequipItem(it, false);
				changed = true;
			}
			if (changed) p.Message(MessageHud.MessageType.Center, "Only one quiver or tome can be worn at a time");
			return changed;
		}

		/// <summary>Equipping a quiver or tome takes off the other one first (like swapping a helmet).</summary>
		[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.EquipItem))]
		private static class Patch_OneQuiverOrTome
		{
			[HarmonyPriority(Priority.First)]
			private static void Prefix(Humanoid __instance, ItemDrop.ItemData item)
			{
				if (item == null || !(__instance is Player p) || p != Player.m_localPlayer || !IsQuiverOrTome(item)) return;
				if (p.IsItemEquiped(item)) return;
				try { OneQuiverOrTome(p, p.m_inventory, item); }
				catch (Exception e) { Plugin.Debug($"[EquipPanel] quiver/tome swap: {e.Message}"); }
			}
		}

		/// <summary>Puts vanilla's worn utility item or trinket into a free panel slot (or swaps out an extra).</summary>
		private static bool Gather(Player p, Inventory inv, ItemDrop.ItemData v)
		{
			if (v == null || !inv.ContainsItem(v)) return false;
			int s = SectionFor(v);
			if (s != Utility && s != Trinket) return false;
			if (SectionOf(v) == s) return false;
			for (int i = 0; i < Cols; i++)
				if (At(inv, s, i) == null) { v.m_gridPos = ToBag(s, i); return true; }
			for (int i = 0; i < Cols; i++)
			{
				ItemDrop.ItemData other = At(inv, s, i);
				if (other == null || other == p.m_utilityItem || other == p.m_trinketItem) continue;
				other.m_gridPos = v.m_gridPos;
				other.m_equipped = false;
				v.m_gridPos = ToBag(s, i);
				return true;
			}
			return false;
		}

		/// <summary>Extras' worn effects (Megingjord's carry weight, the Wishbone, the wisp...).</summary>
		private static void UpdateEffects(Player p)
		{
			SEMan se = p.GetSEMan();
			var want = new HashSet<int>();
			foreach (ItemDrop.ItemData it in Extras)
			{
				StatusEffect e = it.m_shared.m_equipStatusEffect;
				if (e == null) continue;
				int hash = e.NameHash();
				want.Add(hash);
				if (!se.HaveStatusEffect(hash)) se.AddStatusEffect(hash, false, it.m_quality, 0f);
				AddedEffects.Add(hash);
			}
			foreach (int hash in new List<int>(AddedEffects))
			{
				if (want.Contains(hash)) continue;
				AddedEffects.Remove(hash);
				bool vanillaHasIt = false;
				foreach (StatusEffect e in p.m_equipmentStatusEffects) if (e != null && e.NameHash() == hash) vanillaHasIt = true;
				if (!vanillaHasIt) se.RemoveStatusEffect(hash, true);
			}
		}

		private static void ClearExtras(Player p)
		{
			foreach (ItemDrop.ItemData it in Extras) if (!p.IsItemEquiped(it)) it.m_equipped = false;
			Extras.Clear();
			if (p != null) UpdateEffects(p);
			WornLast.Clear();
		}

		// ---------------- the panel ----------------

		private static GameObject _root;
		private static InventoryGrid _grid;
		private static RectTransform _gridRt;
		private static bool _failed, _sized, _spaced;

		[HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.Update))]
		private static class Patch_GuiUpdate
		{
			private static void Postfix(InventoryGui __instance)
			{
				Player p = Player.m_localPlayer;
				bool show = On && p != null && InventoryGui.IsVisible() && Mine(p.m_inventory);
				if (!show) { if (_root != null && _root.activeSelf) _root.SetActive(false); return; }
				if (_root == null)
				{
					if (_failed) return;
					try { Build(__instance); }
					catch (Exception ex) { _failed = true; Plugin.Log.LogWarning($"Equipment panel UI: {ex}"); return; }
				}
				if (!_root.activeSelf) _root.SetActive(true);
				try
				{
					_grid.UpdateInventory(p.m_inventory, p, __instance.m_dragItem);
					Space();
					Layout(__instance);
					HideHotkeys();
					Gamepad(__instance);
					UpdateLabels(p.m_inventory);
				}
				catch (Exception ex) { _failed = true; _root.SetActive(false); Plugin.Log.LogWarning($"Equipment panel UI: {ex}"); }
			}
		}

		private static void Build(InventoryGui gui)
		{
			RectTransform player = gui.m_player;
			_root = new GameObject("LLA_EquipPanel", typeof(RectTransform), typeof(CanvasGroup));
			var rt = (RectTransform)_root.transform;
			rt.SetParent(player.parent, false);
			rt.SetSiblingIndex(player.GetSiblingIndex());   // behind the bag's tabs, like the bag panel itself
			rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
			rt.pivot = new Vector2(0f, 1f);
			rt.localScale = new Vector3(0.8f, 0.8f, 1f);   // a bit smaller than the bag (text and all)

			// Dark like the item tooltips, with the plain-item tooltip frame around it (added last, on top).
			var img = _root.AddComponent<Image>();
			img.color = new Color(0.02f, 0.015f, 0.01f, 0.92f);

			// A copy of the bag's grid, emptied.
			GameObject copy = UnityEngine.Object.Instantiate(gui.m_playerGrid.gameObject, rt);
			copy.name = "LLA_EquipGrid";
			_grid = copy.GetComponent<InventoryGrid>();
			_gridRt = (RectTransform)copy.transform;
			if (_grid.m_gridRoot != null)
				for (int i = _grid.m_gridRoot.childCount - 1; i >= 0; i--)
					UnityEngine.Object.Destroy(_grid.m_gridRoot.GetChild(i).gameObject);
			_grid.m_elements.Clear();
			_grid.m_width = 0;
			_grid.m_height = 0;
			_grid.m_inventory = null;
			_grid.m_onSelected = OnSelected;
			_grid.m_onRightClick = OnRightClick;
			_grid.m_onEnter = gui.m_playerGrid.m_onEnter;                     // delegates aren't copied with the object
			_grid.CanDropDragOntoItem = gui.m_playerGrid.CanDropDragOntoItem;
			_grid.m_onReleased = null;
			_grid.OnSetTouchSelection = null;
			_grid.OnMoveToUpperInventoryGrid = null;
			_grid.OnMoveToLowerInventoryGrid = null;
			foreach (ScrollRect sr in copy.GetComponentsInChildren<ScrollRect>(true)) sr.enabled = false;
			if (_grid.m_scrollbar != null) _grid.m_scrollbar.gameObject.SetActive(false);

			// Its own controller group, after the vanilla ones (LB/RB cycles to it).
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
			var groups = new List<UIGroupHandler>(gui.m_uiGroups);
			if (!groups.Contains(group)) { groups.Add(group); gui.m_uiGroups = groups.ToArray(); }
			group.SetActive(false);
			_sized = false;
			_spaced = false;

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

		/// <summary>To the right of the bag's armor and weight tabs, top-aligned with the bag; the slots fill the box.</summary>
		private static void Layout(InventoryGui gui)
		{
			var rt = (RectTransform)_root.transform;
			const float pad = Pad;
			float scale = Mathf.Max(0.0001f, rt.lossyScale.x);
			if (!_sized && _grid.m_width > 0)
			{
				_gridRt.anchorMin = _gridRt.anchorMax = new Vector2(0f, 1f);
				_gridRt.pivot = new Vector2(0f, 1f);
				_gridRt.sizeDelta = _grid.GetWidgetSize();
				_sized = true;
			}

			// Where the slots really are (the grid lays them out from its own centre), in world space.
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
			rt.sizeDelta = new Vector2((maxX - minX) / scale + pad * 2f, (maxY - minY) / scale + pad * 2f + HeaderH);

			// The box: right of the tabs, top-aligned with the bag.
			gui.m_player.GetWorldCorners(corners);
			float top = corners[1].y, right = corners[2].x;
			RectTransform tab = gui.m_armor != null ? gui.m_armor.transform.parent as RectTransform : null;
			if (tab != null)
			{
				tab.GetWorldCorners(corners);
				right = Mathf.Max(right, corners[2].x);
			}
			Vector3 at = new Vector3(right + 10f * scale, top, rt.position.z);
			if ((rt.position - at).sqrMagnitude > 0.01f) rt.position = at;

			// Move the slots into the box.
			Vector3 want = new Vector3(at.x + pad * scale, at.y - (pad + HeaderH) * scale, 0f);
			Vector3 delta = new Vector3(want.x - minX, want.y - maxY, 0f);
			if (delta.sqrMagnitude > 0.25f) _gridRt.position += delta;
		}

		/// <summary>
		/// Slots a little closer than the bag's, each row under its own heading (orange, the tooltip heading font),
		/// with a thin line between sections. Done once, after the grid makes its slots.
		/// </summary>
		private static void Space()
		{
			if (_spaced || _grid.m_elements.Count != Cols * SectionCount) return;
			var first = (RectTransform)_grid.m_elements[0].transform;
			Vector2 origin = first.anchoredPosition;
			float w = first.rect.width, h = first.rect.height;
			TMP_FontAsset font = TooltipFonts.Get(FontRole.Heading) ?? InventoryGui.instance?.m_armor?.font;
			for (int i = 0; i < _grid.m_elements.Count; i++)
			{
				int row = i / Cols, col = i % Cols;
				var e = (RectTransform)_grid.m_elements[i].transform;
				e.anchoredPosition = origin + new Vector2(col * (w + Gap), -row * (h + Gap + HeaderH + DividerGap));
				if (col != 0) continue;

				var hgo = new GameObject("LLA_Header", typeof(RectTransform));
				hgo.transform.SetParent(e, false);
				var hrt = (RectTransform)hgo.transform;
				hrt.anchorMin = hrt.anchorMax = new Vector2(0f, 1f);
				hrt.pivot = new Vector2(0f, 0f);
				hrt.sizeDelta = new Vector2(Cols * (w + Gap), HeaderH);
				hrt.anchoredPosition = new Vector2(0f, 2f);
				TextMeshProUGUI t = UiText.Add(hgo, font);
				t.text = Headers[row];
				t.fontSize = 22f;
				t.color = new Color32(0xE6, 0xB7, 0x52, 0xFF);   // #e6b752
				try { t.outlineWidth = 0.18f; t.outlineColor = new Color32(0, 0, 0, 255); }   // thin black outline
				catch (Exception ex) { Plugin.Debug($"Equipment panel heading outline: {ex.Message}"); }
				t.alignment = TextAlignmentOptions.BottomLeft;
				t.enableWordWrapping = false;
				t.raycastTarget = false;

				if (row == 0) continue;
				var dgo = new GameObject("LLA_Divider", typeof(RectTransform));
				dgo.transform.SetParent(e, false);
				var drt = (RectTransform)dgo.transform;
				drt.anchorMin = drt.anchorMax = new Vector2(0f, 1f);
				drt.pivot = new Vector2(0f, 0.5f);
				drt.sizeDelta = new Vector2(Cols * (w + Gap) - Gap, 2f);
				drt.anchoredPosition = new Vector2(0f, HeaderH + DividerGap * 0.5f + Gap * 0.5f);
				var line = dgo.AddComponent<Image>();
				line.color = new Color(0.55f, 0.53f, 0.5f, 0.85f);
				line.raycastTarget = false;
			}
			_spaced = true;
		}

		/// <summary>
		/// An item's description for something in the panel opens to the left, over the bag, instead of on top of the
		/// panel (vanilla puts it to the right of the bag, which is where the panel is). Measured on the visible box
		/// (the tooltip's first child): with a controller the tooltip's own root is a point at its anchor, not the box.
		/// Done in the tooltip's LateUpdate, before the clipping for long (scrolling) descriptions is worked out.
		/// </summary>
		[HarmonyPatch(typeof(UITooltip), nameof(UITooltip.LateUpdate))]
		private static class Patch_TooltipSide
		{
			[HarmonyPriority(Priority.Last)]
			private static void Postfix(UITooltip __instance)
			{
				if (_root == null || !_root.activeInHierarchy || UITooltip.m_current != __instance || UITooltip.m_tooltip == null) return;
				if (!UITooltip.m_tooltip.activeInHierarchy) return;
				bool ours = __instance.transform.IsChildOf(_root.transform);
				bool padHere = ZInput.IsGamepadActive() && _grid != null && _grid.m_uiGroup != null && _grid.m_uiGroup.IsActive;
				if (!ours && !padHere) return;
				var tip = UITooltip.m_tooltip.transform as RectTransform;
				if (tip == null) return;
				RectTransform box = tip.childCount > 0 ? tip.GetChild(0) as RectTransform : null;
				var corners = new Vector3[4];
				((RectTransform)_root.transform).GetWorldCorners(corners);
				float panelLeft = corners[0].x;
				(box != null && box.rect.width > 1f ? box : tip).GetWorldCorners(corners);
				float tipRight = corners[2].x, tipLeft = corners[0].x;
				if (tipRight <= panelLeft) return;   // already clear of the panel
				float gap = 8f * _root.transform.lossyScale.x;
				float shift = panelLeft - gap - tipRight;
				if (tipLeft + shift < 0f) shift = -tipLeft;   // never off the left of the screen
				tip.position += new Vector3(shift, 0f, 0f);
			}
		}

		private static int _lastBagX = -1, _lastPanelX = -1;

		/// <summary>
		/// Controller: right from the bag's right edge goes into the panel, left from the panel's left edge comes back.
		/// Uses last frame's column, so the move that reaches the edge doesn't also jump.
		/// </summary>
		private static void Gamepad(InventoryGui gui)
		{
			InventoryGrid bag = gui.m_playerGrid;
			UIGroupHandler bagGroup = bag != null ? bag.m_uiGroup : null, panelGroup = _grid.m_uiGroup;
			if (bag == null || bagGroup == null || panelGroup == null) return;
			bool right = ZInput.GetButtonDown("JoyDPadRight") || ZInput.GetButtonDown("JoyLStickRight");
			bool left = ZInput.GetButtonDown("JoyDPadLeft") || ZInput.GetButtonDown("JoyLStickLeft");
			if (bagGroup.IsActive && right && _lastBagX >= bag.m_width - 1 && bag.m_width > 0)
			{
				gui.SetActiveGroup(panelGroup, true);
				_grid.m_selected = new Vector2i(0, Mathf.Clamp(bag.m_selected.y, 0, SectionCount - 1));
				_lastBagX = _lastPanelX = -1;
				return;
			}
			if (panelGroup.IsActive && left && _lastPanelX == 0)
			{
				gui.SetActiveGroup(bagGroup, true);
				bag.m_selected = new Vector2i(Mathf.Max(0, bag.m_width - 1), Mathf.Clamp(_grid.m_selected.y, 0, Mathf.Max(0, bag.m_height - 1)));
				_lastBagX = _lastPanelX = -1;
				return;
			}
			_lastBagX = bagGroup.IsActive ? bag.m_selected.x : -1;
			_lastPanelX = panelGroup.IsActive ? _grid.m_selected.x : -1;
		}

		/// <summary>The panel's top row isn't the hotbar: hide the 1-4 key numbers vanilla puts on it.</summary>
		private static void HideHotkeys()
		{
			foreach (InventoryElement el in _grid.m_elements)
			{
				if (el == null) continue;
				foreach (TMP_Text t in el.GetComponentsInChildren<TMP_Text>(true))
					if (t != el.m_amount && t != el.m_quality && !t.name.StartsWith("LLA_") && t.gameObject.activeSelf) t.gameObject.SetActive(false);
			}
		}

		private static void UpdateLabels(Inventory inv)
		{
			if (_grid.m_elements == null || _grid.m_width != Cols) return;
			TMP_FontAsset font = InventoryGui.instance?.m_armor?.font;
			for (int i = 0; i < _grid.m_elements.Count && i < Cols * SectionCount; i++)
			{
				var el = _grid.m_elements[i];
				if (el == null) continue;
				GameObject go = el.gameObject;
				int section = i / Cols, slot = i % Cols;
				Transform lt = go.transform.Find("LLA_Label");
				TextMeshProUGUI label;
				if (lt == null)
				{
					var lgo = new GameObject("LLA_Label", typeof(RectTransform));
					lgo.transform.SetParent(go.transform, false);
					label = UiText.Add(lgo, font);
					label.fontSize = 14;
					label.color = new Color(0.62f, 0.6f, 0.55f, 0.85f);
					label.alignment = TextAlignmentOptions.TopLeft;
					label.raycastTarget = false;
					label.enableWordWrapping = false;
					var lrt = (RectTransform)lgo.transform;
					lrt.anchorMin = Vector2.zero;
					lrt.anchorMax = Vector2.one;
					lrt.offsetMin = new Vector2(5f, 3f);
					lrt.offsetMax = new Vector2(-3f, -3f);
					label.text = Labels[section][slot];
				}
				else label = lt.GetComponent<TextMeshProUGUI>();
				if (label != null) label.gameObject.SetActive(At(inv, section, slot) == null && label.text.Length > 0);
			}
		}

		private static void OnSelected(InventoryGrid grid, ItemDrop.ItemData item, Vector2i pos, InventoryGrid.Modifier mod)
		{
			InventoryGui gui = InventoryGui.instance;
			if (gui == null) return;
			if (gui.m_dragItem != null && !Accepts(pos.y, pos.x, gui.m_dragItem))
			{
				Player.m_localPlayer?.Message(MessageHud.MessageType.Center, $"That goes in another slot");
				return;
			}
			// The grid passes the item at the same spot in the bag (it reads the inventory directly): use the slot's own.
			Vector2i at = ToBag(pos.y, pos.x);
			item = Player.m_localPlayer?.m_inventory?.GetItemAt(at.x, at.y);
			gui.OnSelectedItem(gui.m_playerGrid, item, at, mod);
			if (_grid != null && _grid.m_uiGroup != null) gui.SetActiveGroup(_grid.m_uiGroup, false);   // it switched to the bag's group
		}

		private static void OnRightClick(InventoryGrid grid, ItemDrop.ItemData item, Vector2i pos)
		{
			InventoryGui gui = InventoryGui.instance;
			if (gui == null) return;
			Vector2i at = ToBag(pos.y, pos.x);
			item = Player.m_localPlayer?.m_inventory?.GetItemAt(at.x, at.y);
			if (item != null) gui.OnRightClickItem(gui.m_playerGrid, item, at);
		}

		/// <summary>The controller's selected slot in the panel, read from the hidden rows.</summary>
		[HarmonyPatch(typeof(InventoryGrid), nameof(InventoryGrid.GetGamepadSelectedItem))]
		private static class Patch_GridPadItem
		{
			private static bool Prefix(InventoryGrid __instance, ref ItemDrop.ItemData __result)
			{
				if (_grid == null || __instance != _grid || __instance.m_inventory == null) return true;
				Vector2i sel = __instance.m_selected;
				if (sel.x < 0 || sel.y < 0 || sel.x >= Cols || sel.y >= SectionCount) { __result = null; return false; }
				Vector2i at = ToBag(sel.y, sel.x);
				__result = __instance.m_inventory.GetItemAt(at.x, at.y);
				return false;
			}
		}

		/// <summary>The panel's grid reads its slots from the hidden rows.</summary>
		[HarmonyPatch(typeof(InventoryGrid), nameof(InventoryGrid.GetItem))]
		private static class Patch_GridItem
		{
			private static bool Prefix(InventoryGrid __instance, Vector2i cursorPosition, ref ItemDrop.ItemData __result)
			{
				if (_grid == null || __instance != _grid || __instance.m_inventory == null) return true;
				if (cursorPosition.x < 0 || cursorPosition.y < 0 || cursorPosition.x >= Cols || cursorPosition.y >= SectionCount) { __result = null; return false; }
				Vector2i at = ToBag(cursorPosition.y, cursorPosition.x);
				__result = __instance.m_inventory.GetItemAt(at.x, at.y);
				return false;
			}
		}

		private class GridState
		{
			public Inventory Inv;
			public List<ItemDrop.ItemData> Items;
			public int Width, Height;
			public List<KeyValuePair<ItemDrop.ItemData, Vector2i>> Moved;
		}

		/// <summary>
		/// While a grid draws: the bag's grid sees only the visible rows; the panel's grid sees only the hidden rows,
		/// laid out as its 4 x 5 slots. Everything is put back right after.
		/// </summary>
		[HarmonyPatch(typeof(InventoryGrid), nameof(InventoryGrid.UpdateGui))]
		private static class Patch_GridDraw
		{
			// Only around the drawing, not UpdateInventory: its controller input (A = move an item) runs before the
			// drawing, and must see the real inventory, or a moved item would come back when the list is restored.
			private static void Prefix(InventoryGrid __instance, out GridState __state)
			{
				__state = null;
				Inventory inventory = __instance.m_inventory;
				InventoryGui gui = InventoryGui.instance;
				if (gui == null || !Mine(inventory)) return;
				bool bag = __instance == gui.m_playerGrid, panel = _grid != null && __instance == _grid;
				if (!bag && !panel) return;
				__state = new GridState { Inv = inventory, Items = inventory.m_inventory, Width = inventory.m_width, Height = inventory.m_height };
				if (bag)
				{
					int rows = Visible;
					inventory.m_inventory = __state.Items.FindAll(it => it.m_gridPos.y < rows);
					inventory.m_height = rows;
				}
				else
				{
					var list = new List<ItemDrop.ItemData>();
					__state.Moved = new List<KeyValuePair<ItemDrop.ItemData, Vector2i>>();
					foreach (ItemDrop.ItemData it in __state.Items)
					{
						if (!FromBag(it.m_gridPos, out int s, out int slot)) continue;
						__state.Moved.Add(new KeyValuePair<ItemDrop.ItemData, Vector2i>(it, it.m_gridPos));
						it.m_gridPos = new Vector2i(slot, s);
						list.Add(it);
					}
					inventory.m_inventory = list;
					inventory.m_width = Cols;
					inventory.m_height = SectionCount;
				}
			}

			private static void Finalizer(GridState __state)
			{
				if (__state == null) return;
				if (__state.Moved != null)
					foreach (KeyValuePair<ItemDrop.ItemData, Vector2i> kv in __state.Moved) kv.Key.m_gridPos = kv.Value;
				__state.Inv.m_inventory = __state.Items;
				__state.Inv.m_width = __state.Width;
				__state.Inv.m_height = __state.Height;
			}
		}
	}
}
