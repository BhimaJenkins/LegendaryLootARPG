using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LegendaryLoot.Vendors
{
	/// <summary>
	/// Bog Witch Brew: sold by the Bog Witch for 200 gold. Use it (right-click, or from the hotbar) to drink one of
	/// every kind of mead you carry; any you can't drink right now (already active, or full health...) are skipped.
	/// The brew itself isn't used up. Its icon is a placeholder (a mead's) until there's a picture.
	/// </summary>
	public static class BogWitchBrew
	{
		public const string PrefabName = "LLA_BogWitchBrew";
		private const string BasePrefab = "MeadHealthMinor";
		public const int Price = 200;

		private static GameObject _holder, _prefab;

		public static bool Is(ItemDrop.ItemData item) =>
			item != null && item.m_dropPrefab != null && item.m_dropPrefab.name == PrefabName;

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
					_holder = new GameObject("LLA_ItemPrefabs");
					_holder.SetActive(false);
					Object.DontDestroyOnLoad(_holder);
				}
				_prefab = Object.Instantiate(source, _holder.transform, false);
				_prefab.name = PrefabName;
				ItemDrop drop = _prefab.GetComponent<ItemDrop>();
				ItemDrop.ItemData.SharedData s = drop.m_itemData.m_shared;   // a copy of the mead's (Instantiate copies it)
				s.m_name = "Bog Witch Brew";
				s.m_description = "A murky draught of the Bog Witch's making. Drink it to take one of every mead you carry at once; " +
				                  "any you can't drink right now are skipped. The flask refills itself.";
				s.m_itemType = ItemDrop.ItemData.ItemType.Misc;   // used through our own patch, never eaten
				s.m_maxStackSize = 1;
				s.m_weight = 0.5f;
				s.m_consumeStatusEffect = null;
				s.m_food = s.m_foodStamina = s.m_foodEitr = 0f;
				s.m_value = 0;
				s.m_teleportable = true;
				drop.m_itemData.m_dropPrefab = _prefab;
				// Your picture in textures/items/BogWitchBrew.png (square, transparent); else the mead's icon.
				Sprite icon = LegendaryLoot.Weathering.LoadOverride(System.IO.Path.Combine("items", "BogWitchBrew.png"), 0, quiet: true);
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

		/// <summary>The Bog Witch sells it (on her shop tab, not the bounties).</summary>
		[HarmonyPatch(typeof(Trader), nameof(Trader.GetAvailableItems))]
		private static class Patch_Stock
		{
			[HarmonyPriority(Priority.Low)]
			private static void Postfix(Trader __instance, ref List<Trader.TradeItem> __result)
			{
				if (__result == null || _prefab == null || Tabs.Current == Tabs.Tab.Quests) return;
				if (Utils.GetPrefabName(__instance.gameObject).IndexOf("BogWitch", System.StringComparison.OrdinalIgnoreCase) < 0) return;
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

		/// <summary>Using it drinks one of each mead you carry.</summary>
		[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.UseItem))]
		private static class Patch_Use
		{
			[HarmonyPriority(Priority.First)]
			private static bool Prefix(Humanoid __instance, Inventory inventory, ItemDrop.ItemData item)
			{
				if (!Is(item) || __instance != Player.m_localPlayer) return true;
				Drink((Player)__instance, inventory ?? __instance.GetInventory());
				return false;
			}
		}

		private static bool IsMead(ItemDrop.ItemData it)
		{
			ItemDrop.ItemData.SharedData s = it.m_shared;
			if (s.m_itemType != ItemDrop.ItemData.ItemType.Consumable || s.m_consumeStatusEffect == null
			    || s.m_food > 0f || s.m_foodStamina > 0f || s.m_foodEitr > 0f) return false;
			// Pukeberries (empty your stomach) aren't a mead: never drink them.
			if (it.m_dropPrefab != null && it.m_dropPrefab.name.IndexOf("Pukeberr", System.StringComparison.OrdinalIgnoreCase) >= 0) return false;
			string se = s.m_consumeStatusEffect.name ?? "";
			return se.IndexOf("Puke", System.StringComparison.OrdinalIgnoreCase) < 0;
		}

		private static void Drink(Player p, Inventory inv)
		{
			if (p.IsDead() || inv == null) return;
			var seen = new HashSet<string>();
			var drunk = new List<string>();
			foreach (ItemDrop.ItemData it in new List<ItemDrop.ItemData>(p.GetInventory().GetAllItems()))
			{
				if (!IsMead(it)) continue;
				string kind = it.m_dropPrefab != null ? it.m_dropPrefab.name : it.m_shared.m_name;
				if (!seen.Add(kind)) continue;          // one of each kind
				string name = Localization.instance.Localize(it.m_shared.m_name);
				if (p.ConsumeItem(p.GetInventory(), it)) drunk.Add(name);   // can't drink it now? on to the next
			}
			p.Message(MessageHud.MessageType.TopLeft,
				drunk.Count > 0 ? "Bog Witch Brew: " + string.Join(", ", drunk) : "Bog Witch Brew: no meads you can drink right now");
		}
	}
}
