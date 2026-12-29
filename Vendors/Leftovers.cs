using System.Collections.Generic;
using HarmonyLib;
using LegendaryLoot.Classes;
using LegendaryLoot.Powers;
using UnityEngine;

namespace LegendaryLoot.Vendors
{
	/// <summary>
	/// Leftovers: sold by Hildir. Use it to feed your Hunter pets 2 raw foods from your bag (anything that cooks on a
	/// cooking station: raw meat, fish, other mods' meats...); they heal 40% of their max health over 10 seconds.
	/// One-minute cooldown. Isn't used up. Its icon: textures/items/Leftovers.png, else cooked meat's.
	/// </summary>
	public static class Leftovers
	{
		public const string PrefabName = "LLA_Leftovers";
		private const string BasePrefab = "CookedMeat";
		public const int Price = 200, FoodCost = 2;
		public const float HealPercent = 40f, HealSeconds = 10f, Cooldown = 60f;
		public const string Buff = "leftovers";

		private static GameObject _holder, _prefab;
		private static float _readyAt;
		private static HashSet<string> _raw;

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
					_holder = new GameObject("LLA_ItemPrefabs_Leftovers");
					_holder.SetActive(false);
					Object.DontDestroyOnLoad(_holder);
				}
				_prefab = Object.Instantiate(source, _holder.transform, false);
				_prefab.name = PrefabName;
				ItemDrop drop = _prefab.GetComponent<ItemDrop>();
				ItemDrop.ItemData.SharedData s = drop.m_itemData.m_shared;
				s.m_name = "Leftovers";
				s.m_description = "Hildir's scrap bucket. Use it to feed your pets 2 raw foods from your bag: they heal 40% of their health " +
				                  "over 10 seconds. Ready again after a minute.";
				s.m_itemType = ItemDrop.ItemData.ItemType.Misc;
				s.m_maxStackSize = 1;
				s.m_weight = 0.5f;
				s.m_consumeStatusEffect = null;
				s.m_food = s.m_foodStamina = s.m_foodEitr = 0f;
				s.m_value = 0;
				s.m_teleportable = true;
				drop.m_itemData.m_dropPrefab = _prefab;
				Sprite icon = LegendaryLoot.Weathering.LoadOverride(System.IO.Path.Combine("items", "Leftovers.png"), 0, quiet: true);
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
			_raw = null;
		}

		/// <summary>Hildir sells it (on her shop tab, not the bounties).</summary>
		[HarmonyPatch(typeof(Trader), nameof(Trader.GetAvailableItems))]
		private static class Patch_Stock
		{
			[HarmonyPriority(Priority.Low)]
			private static void Postfix(Trader __instance, ref List<Trader.TradeItem> __result)
			{
				if (__result == null || _prefab == null || Tabs.Current == Tabs.Tab.Quests) return;
				if (Utils.GetPrefabName(__instance.gameObject).IndexOf("Hildir", System.StringComparison.OrdinalIgnoreCase) < 0) return;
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

		[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.UseItem))]
		private static class Patch_Use
		{
			[HarmonyPriority(Priority.First)]
			private static bool Prefix(Humanoid __instance, ItemDrop.ItemData item)
			{
				if (!Is(item) || __instance != Player.m_localPlayer) return true;
				Feed((Player)__instance);
				return false;
			}
		}

		/// <summary>Raw foods: whatever cooks on a cooking station (so other mods' meats count too).</summary>
		private static bool IsRaw(ItemDrop.ItemData it) => it.m_dropPrefab != null && IsRawPrefab(it.m_dropPrefab.name);

		private static bool IsRawPrefab(string prefab)
		{
			if (_raw == null)
			{
				_raw = new HashSet<string>();
				if (ZNetScene.instance != null)
					foreach (GameObject go in ZNetScene.instance.m_prefabs)
					{
						CookingStation cs = go != null ? go.GetComponent<CookingStation>() : null;
						if (cs == null || cs.m_conversion == null) continue;
						foreach (CookingStation.ItemConversion c in cs.m_conversion)
							if (c?.m_from != null) _raw.Add(c.m_from.gameObject.name);
					}
			}
			return _raw.Contains(prefab);
		}

		private static void Feed(Player p)
		{
			if (p.IsDead()) return;
			var pets = new List<Character>();
			foreach (Character c in HunterPet.Pets()) if (c != null && !c.IsDead()) pets.Add(c);
			if (pets.Count == 0) { p.Message(MessageHud.MessageType.Center, "You have no pets to feed"); return; }
			if (Time.time < _readyAt)
			{
				p.Message(MessageHud.MessageType.Center, $"Leftovers: ready in {Mathf.CeilToInt(_readyAt - Time.time)} s");
				return;
			}
			bool hurt = false;
			foreach (Character c in pets) if (c.GetHealth() < c.GetMaxHealth()) hurt = true;
			if (!hurt) { p.Message(MessageHud.MessageType.Center, "Your pets are already at full health"); return; }

			Inventory inv = p.GetInventory();
			var raw = new List<ItemDrop.ItemData>();
			int have = 0;
			foreach (ItemDrop.ItemData it in inv.GetAllItems()) if (IsRaw(it)) { raw.Add(it); have += it.m_stack; }
			int inBag = Bags.BagOfHolding.CountWhere(inv, IsRawPrefab);
			have += inBag;
			if (have < FoodCost) { p.Message(MessageHud.MessageType.Center, $"Leftovers needs {FoodCost} raw foods (meat, fish...)"); return; }
			raw.Sort((a, b) => b.m_stack.CompareTo(a.m_stack));   // the biggest stack first
			int left = FoodCost;
			foreach (ItemDrop.ItemData it in raw)
			{
				int take = Mathf.Min(left, it.m_stack);
				inv.RemoveItem(it, take);
				left -= take;
				if (left <= 0) break;
			}
			if (left > 0) Bags.BagOfHolding.TakeWhere(inv, IsRawPrefab, left);

			_readyAt = Time.time + Cooldown;
			Buffs.Add(Buff, 1f, HealSeconds, 1);
			_next = 0f;
			p.Message(MessageHud.MessageType.TopLeft, pets.Count > 1 ? "Your pets eat the leftovers" : "Your pet eats the leftovers");
		}

		private static float _next;

		[HarmonyPatch(typeof(Player), nameof(Player.Update))]
		private static class Patch_Heal
		{
			private static void Postfix(Player __instance)
			{
				if (__instance != Player.m_localPlayer || Time.time < _next || !Buffs.Has(Buff)) return;
				_next = Time.time + 1f;
				float share = HealPercent / HealSeconds / 100f;   // per second
				foreach (Character pet in HunterPet.Pets())
					if (pet != null && !pet.IsDead() && pet.GetHealth() < pet.GetMaxHealth())
						pet.Heal(pet.GetMaxHealth() * share, true);
			}
		}
	}
}
