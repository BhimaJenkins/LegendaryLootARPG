using System;
using System.Collections.Generic;
using HarmonyLib;

namespace LegendaryLoot.Vendors
{
	/// <summary>
	/// The shop's own Sell button (the coin, RS on a controller) sells only treasure. Some mod packs give trophies,
	/// keys and boss items a sale value, and the button would sell those first. It now skips trophies, gear, food,
	/// keys, items that can't go through portals and anything used in a recipe or a build piece, unless listed in
	/// "Always sellable".
	/// </summary>
	[HarmonyPatch(typeof(StoreGui), nameof(StoreGui.GetSellableItem))]
	public static class SellFilter
	{
		private static HashSet<string> _materials;
		private static ObjectDB _builtFor;
		private static readonly List<ItemDrop.ItemData> Temp = new List<ItemDrop.ItemData>();

		private static void Postfix(StoreGui __instance, ref ItemDrop.ItemData __result)
		{
			if (__result == null || Plugin.SellOnlyTreasure == null || !Plugin.SellOnlyTreasure.Value || Player.m_localPlayer == null) return;
			if (Allowed(__result)) return;
			ItemDrop.ItemData pick = null;
			Temp.Clear();
			Player.m_localPlayer.GetInventory().GetValuableItems(Temp);
			string coin = __instance.m_coinPrefab != null ? __instance.m_coinPrefab.m_itemData.m_shared.m_name : null;
			foreach (ItemDrop.ItemData i in Temp)
				if (i.m_shared.m_name != coin && Allowed(i)) { pick = i; break; }
			__result = pick;
		}

		private static bool Allowed(ItemDrop.ItemData i)
		{
			string prefab = i.m_dropPrefab != null ? i.m_dropPrefab.name : "";
			if (Listed(Plugin.AlwaysSellable?.Value, prefab)) return true;
			ItemDrop.ItemData.ItemType t = i.m_shared.m_itemType;
			if (t != ItemDrop.ItemData.ItemType.Material && t != ItemDrop.ItemData.ItemType.Misc) return false;
			if (!i.m_shared.m_teleportable) return false;
			if (prefab.IndexOf("Key", StringComparison.Ordinal) >= 0) return false;
			return !Materials().Contains(i.m_shared.m_name);
		}

		private static bool Listed(string list, string prefab)
		{
			if (string.IsNullOrEmpty(list) || prefab.Length == 0) return false;
			foreach (string s in list.Split(','))
				if (s.Trim().Equals(prefab, StringComparison.OrdinalIgnoreCase)) return true;
			return false;
		}

		/// <summary>Every item used in a crafting recipe or a build piece (by item name), built once per ObjectDB.</summary>
		private static HashSet<string> Materials()
		{
			ObjectDB db = ObjectDB.instance;
			if (_materials != null && _builtFor == db) return _materials;
			_materials = new HashSet<string>();
			_builtFor = db;
			if (db == null) return _materials;
			foreach (Recipe r in db.m_recipes)
				if (r != null && r.m_resources != null) Add(r.m_resources);
			foreach (UnityEngine.GameObject go in db.m_items)
			{
				ItemDrop d = go != null ? go.GetComponent<ItemDrop>() : null;
				PieceTable table = d != null ? d.m_itemData.m_shared.m_buildPieces : null;
				if (table == null || table.m_pieces == null) continue;
				foreach (UnityEngine.GameObject pg in table.m_pieces)
				{
					Piece p = pg != null ? pg.GetComponent<Piece>() : null;
					if (p != null && p.m_resources != null) Add(p.m_resources);
				}
			}
			return _materials;
		}

		private static void Add(Piece.Requirement[] reqs)
		{
			foreach (Piece.Requirement q in reqs)
				if (q?.m_resItem != null) _materials.Add(q.m_resItem.m_itemData.m_shared.m_name);
		}
	}
}
