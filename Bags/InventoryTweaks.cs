using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LegendaryLoot.Bags
{
	/// <summary>
	/// "7 - Inventory": extra inventory rows (one per boss defeated, plus a config amount, up to vanilla's 9),
	/// bigger stacks and lighter items. Vanilla's own rows (bought from Haldor, saved as "invrows") stay its own:
	/// ours are added on top and never saved into the character, so turning this off gives the vanilla size back.
	/// </summary>
	public static class InventoryTweaks
	{
		private const int VanillaDefault = 4, GameMax = 9;

		private static bool On => Plugin.InventoryEnabled == null || Plugin.InventoryEnabled.Value;

		// ---------------- rows ----------------

		/// <summary>The rows vanilla would give this character (4, plus any bought).</summary>
		/// <summary>The bag rows you can see right now (the inventory may be taller: the equipment panel's hidden rows).</summary>
		public static int CurrentVisible = VanillaDefault;

		public static int VanillaRows(Player p)
		{
			if (p != null && p.TryGetUniqueKeyValue(Player.InventoryRowsKey, out string v) && int.TryParse(v, out int rows))
				return Mathf.Clamp(rows, 0, GameMax);
			return VanillaDefault;
		}

		/// <summary>Vanilla's rows plus ours, capped at the game's maximum.</summary>
		public static int Rows(int vanillaRows)
		{
			if (!On) return vanillaRows;
			int bonus = Mathf.Max(0, Plugin.ExtraRows.Value);
			if (Plugin.RowPerBoss.Value) bonus += Enemies.EnemyScaling.BossesDefeated();
			return Mathf.Clamp(vanillaRows + bonus, vanillaRows, GameMax);
		}

		/// <summary>Replaces vanilla's resize: it still saves vanilla's own count, but the bag gets ours added.</summary>
		[HarmonyPatch(typeof(Player), nameof(Player.SetInventorySize))]
		private static class Patch_SetInventorySize
		{
			private static bool Prefix(Player __instance, int rows)
			{
				rows = Mathf.Clamp(rows, 0, GameMax);
				__instance.AddUniqueKeyValue(Player.InventoryRowsKey, rows.ToString());
				Resize(__instance, Rows(rows));
				return false;
			}
		}

		private static void Resize(Player p, int visible)
		{
			Inventory inv = p.GetInventory();
			if (inv == null) return;
			bool panel = EquipPanel.On && inv.GetWidth() >= 8;
			int height = panel ? EquipPanel.TotalHeight : visible;
			// Items in rows going out of sight move up into free slots. (With the panel, its own rows stay put.)
			Squeeze(p, inv, visible, panel ? EquipPanel.HiddenTop : int.MaxValue);
			CurrentVisible = visible;
			inv.SetHeight(height);
			if (InventoryGui.instance != null) InventoryGui.instance.SetInventorySize(visible);
			p.DropInvalidItems();   // whatever didn't fit falls at your feet (vanilla's behaviour)
			if (panel)
				foreach (ItemDrop.ItemData item in new List<ItemDrop.ItemData>(inv.GetAllItems()))
					if (item.m_gridPos.y >= visible && item.m_gridPos.y < EquipPanel.HiddenTop) p.DropItem(inv, item, item.m_stack);
			inv.Changed();
		}

		/// <summary>Before the bag shrinks, items in the rows going away move into free slots above.</summary>
		private static void Squeeze(Player p, Inventory inv, int height, int keepFrom)
		{
			int width = inv.GetWidth();
			foreach (ItemDrop.ItemData item in new List<ItemDrop.ItemData>(inv.GetAllItems()))
			{
				if (item.m_gridPos.y < height || item.m_gridPos.y >= keepFrom) continue;
				for (int y = 0; y < height; y++)
				for (int x = 0; x < width; x++)
				{
					if (inv.GetItemAt(x, y) != null) continue;
					item.m_gridPos = new Vector2i(x, y);
					goto placed;
				}
				placed: ;
			}
		}

		/// <summary>Keeps the bag in step as bosses fall or the settings change.</summary>
		[HarmonyPatch(typeof(Player), nameof(Player.Update))]
		private static class Patch_Watch
		{
			private static float _next;

			private static void Postfix(Player __instance)
			{
				if (__instance != Player.m_localPlayer || Time.time < _next) return;
				_next = Time.time + 2f;
				Inventory inv = __instance.GetInventory();
				if (inv == null || __instance.IsDead()) return;
				// Not spawned in yet: vanilla saves the row count on spawn. (HaveUniqueKey checks a different list.)
				if (!__instance.TryGetUniqueKeyValue(Player.InventoryRowsKey, out string _)) return;
				int want = Rows(VanillaRows(__instance));
				int wantHeight = EquipPanel.On && inv.GetWidth() >= 8 ? EquipPanel.TotalHeight : want;
				if (want == CurrentVisible && wantHeight == inv.GetHeight()) return;
				try { Resize(__instance, want); }
				catch (Exception ex) { Plugin.Log.LogWarning($"Inventory rows: {ex.Message}"); }
			}
		}

		// ---------------- stacks and weight ----------------

		private struct Original { public int Stack; public float Weight; }
		private static readonly Dictionary<ItemDrop.ItemData.SharedData, Original> Originals =
			new Dictionary<ItemDrop.ItemData.SharedData, Original>();

		[HarmonyPatch(typeof(ObjectDB), nameof(ObjectDB.Awake))]
		private static class Patch_DbAwake { private static void Postfix() => ApplyItems(); }

		[HarmonyPatch(typeof(ObjectDB), nameof(ObjectDB.CopyOtherDB))]
		private static class Patch_DbCopy { private static void Postfix() => ApplyItems(); }

		public const int FeastStack = 5;

		/// <summary>A feast (FeastMeadows, FeastPlains, ...), not the Serving Tray (Feaster).</summary>
		private static bool IsFeast(GameObject prefab) =>
			prefab.name.StartsWith("Feast", System.StringComparison.Ordinal) && prefab.name != "Feaster";

		/// <summary>Sets every item's stack size and weight from its vanilla values and the settings.</summary>
		public static void ApplyItems()
		{
			ObjectDB db = ObjectDB.instance;
			if (db == null || db.m_items == null) return;
			float stackMult = On ? Mathf.Clamp(Plugin.StackMultiplier.Value, 1f, 5f) : 1f;
			float weightMult = On ? Mathf.Clamp(Plugin.ItemWeight.Value, 0.1f, 1f) : 1f;
			foreach (GameObject prefab in db.m_items)
			{
				ItemDrop drop = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
				ItemDrop.ItemData.SharedData shared = drop?.m_itemData?.m_shared;
				if (shared == null) continue;
				if (!Originals.TryGetValue(shared, out Original o))
				{
					o = new Original { Stack = shared.m_maxStackSize, Weight = shared.m_weight };
					Originals[shared] = o;
				}
				int stack = o.Stack;
				if (stack == 1 && IsFeast(prefab)) stack = FeastStack;   // vanilla feasts don't stack at all
				shared.m_maxStackSize = stack > 1 ? Mathf.Max(1, Mathf.RoundToInt(stack * stackMult)) : stack;
				shared.m_weight = o.Weight * weightMult;
			}
			Player.m_localPlayer?.GetInventory()?.UpdateTotalWeight();
		}
	}
}
