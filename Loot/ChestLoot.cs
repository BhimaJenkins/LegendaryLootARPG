using HarmonyLib;
using LegendaryLoot.Core;
using LegendaryLoot.Data;
using LegendaryLoot.Visuals;
using UnityEngine;

namespace LegendaryLoot.Loot
{
	/// <summary>
	/// World chests (dungeon and treasure chests) can hold our gear. The first time one is opened it rolls like
	/// loot.yml chestRolls standard (0-star) kills from the chest's biome, with the opener's Unique Find.
	/// Player-built chests, carts and event reward chests are left alone. Each chest rolls once, ever.
	/// </summary>
	public static class ChestLoot
	{
		private const string RolledKey = "LLA.chestRolled";

		// Vanilla hands the chest to the player who opens it before this runs, so the opener adds the items.
		[HarmonyPatch(typeof(Container), nameof(Container.RPC_OpenResponse))]
		private static class Patch_Open
		{
			private static void Prefix(Container __instance, bool granted)
			{
				if (!granted) return;
				try { Roll(__instance, Player.m_localPlayer); }
				catch (System.Exception e) { Plugin.Log.LogWarning($"[Chest] {e.Message}"); }
			}
		}

		private static void Roll(Container box, Player p)
		{
			if (p == null || box == null || box.m_nview == null || !box.m_nview.IsValid() || !box.m_nview.IsOwner()) return;
			ZDO zdo = box.m_nview.GetZDO();
			if (zdo.GetBool(RolledKey)) return;
			if (box.m_defaultItems == null || box.m_defaultItems.m_drops == null || box.m_defaultItems.m_drops.Count == 0) return;
			if (box.m_wagon != null || (box.m_piece != null && box.m_piece.IsPlacedByPlayer())) return;
			if (zdo.GetLong(Events.WorldEvents.KeyChestFor) != 0) return;   // an event reward chest
			zdo.Set(RolledKey, true);

			int step = DataStore.Loot.BiomeStep(WorldGenerator.instance != null
				? WorldGenerator.instance.GetBiome(box.transform.position).ToString() : "Meadows");
			if (step < 0) step = 0;
			Inventory inv = box.GetInventory();
			string name = Utils.GetPrefabName(box.gameObject);
			for (int i = 0; i < Mathf.Max(0, DataStore.Loot.ChestRolls); i++)
			{
				var ctx = new LootRoller.Context
				{
					BiomeStep = step, Stars = 0, UniqueFind = DropPatches.GetUniqueFind(p), Source = $"chest {name}",
				};
				LootRoller.Result r = LootRoller.Roll(ctx);
				if (r == null) { Plugin.Debug($"[Loot] chest {name}: no drop ({LootRoller.DropChance(ctx) * 100f:0.#}% chance)"); continue; }
				if (!inv.HaveEmptySlot()) break;
				inv.AddItem(Vendors.Shop.Make(r));
			}
		}
	}

	/// <summary>
	/// Gear we drop stays at or below loot.yml maxDropQuality (other mods can raise a drop's upgrade level).
	/// Checked when it lands and again when it's picked up; gear you upgrade yourself isn't touched.
	/// </summary>
	public static class DropQuality
	{
		public static void Clamp(ItemDrop.ItemData item)
		{
			if (item == null || item.m_shared == null) return;
			int max = Mathf.Max(1, Mathf.Min(DataStore.Loot.MaxDropQuality, item.m_shared.m_maxQuality));
			if (item.m_quality > max) item.m_quality = max;
		}

		private static bool OurDrop(ItemDrop.ItemData item) =>
			item?.m_customData != null && item.IsMagic() && item.m_customData.ContainsKey(DropSound.DropTimeKey);

		[HarmonyPatch(typeof(ItemDrop), nameof(ItemDrop.Start))]
		private static class Patch_Start
		{
			private static void Postfix(ItemDrop __instance)
			{
				ItemDrop.ItemData item = __instance.m_itemData;
				if (!OurDrop(item)) return;
				int before = item.m_quality;
				Clamp(item);
				if (item.m_quality != before && __instance.m_nview != null && __instance.m_nview.IsValid() && __instance.m_nview.IsOwner())
					__instance.Save();
			}
		}

		[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.Pickup))]
		private static class Patch_Pickup
		{
			private static void Prefix(GameObject go)
			{
				ItemDrop drop = go != null ? go.GetComponent<ItemDrop>() : null;
				if (drop == null || !OurDrop(drop.m_itemData)) return;
				Clamp(drop.m_itemData);
				drop.m_itemData.m_customData.Remove(DropSound.DropTimeKey);   // from here on it's the player's item
			}
		}
	}
}
