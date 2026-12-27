using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using LegendaryLoot.Data;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// Class armor proficiency. Every helmet, chest and legs piece has a weight, read from the base item (affixes don't
	/// change it, so "no run-speed penalty" can't hide heavy armor):
	///   Mage   — the base item gives Eitr regen (Eitr-weave, Embla, Magic Supremacy's robes...), even if it also slows you
	///   Heavy  — the base item slows you (iron, padded, carapace, flametal...)
	///   Medium — everything else (leather, troll, root, fenring...)
	/// Each class lists the weights it's trained in (classes.yml, armor: [...]); a piece outside them counts for half its
	/// armor (affix armor included), and its tooltip says so. Capes are never affected; no class, no effect.
	/// </summary>
	public static class ArmorProficiency
	{
		public enum Weight { None, Heavy, Mage, Medium }
		public const float OffClassShare = 0.5f;

		public static Weight Of(ItemDrop.ItemData item)
		{
			if (item?.m_shared == null) return Weight.None;
			switch (item.m_shared.m_itemType)
			{
				case ItemDrop.ItemData.ItemType.Helmet:
				case ItemDrop.ItemData.ItemType.Chest:
				case ItemDrop.ItemData.ItemType.Legs: break;
				default: return Weight.None;
			}
			// classes.yml's armorWeights first: armor the automatic rule gets wrong (root armor slows you, but it's medium).
			string prefab = PrefabName(item);
			Dictionary<string, string> overrides = DataStore.Classes?.ArmorWeights;
			if (prefab != null && overrides != null)
				foreach (KeyValuePair<string, string> kv in overrides)
					if (string.Equals(kv.Key, prefab, StringComparison.OrdinalIgnoreCase)
					    && Enum.TryParse(kv.Value, true, out Weight w) && w != Weight.None) return w;
			if (item.m_shared.m_eitrRegenModifier > 0.001f) return Weight.Mage;   // first: some robes also slow you
			if (item.m_shared.m_movementModifier < -0.001f) return Weight.Heavy;
			return Weight.Medium;
		}

		private static Dictionary<string, string> _bySharedName;

		/// <summary>
		/// The item's prefab name. The crafting window's preview item has no drop prefab, so it's found in the game's
		/// item list by the item's own data (or its name).
		/// </summary>
		private static string PrefabName(ItemDrop.ItemData item)
		{
			if (item.m_dropPrefab != null) return item.m_dropPrefab.name;
			if (ObjectDB.instance == null) return null;
			if (_bySharedName == null || _bySharedName.Count == 0)
			{
				_bySharedName = new Dictionary<string, string>();
				foreach (GameObject go in ObjectDB.instance.m_items)
				{
					ItemDrop d = go != null ? go.GetComponent<ItemDrop>() : null;
					if (d?.m_itemData?.m_shared?.m_name != null && !_bySharedName.ContainsKey(d.m_itemData.m_shared.m_name))
						_bySharedName[d.m_itemData.m_shared.m_name] = go.name;
				}
			}
			return item.m_shared?.m_name != null && _bySharedName.TryGetValue(item.m_shared.m_name, out string n) ? n : null;
		}

		/// <summary>True when the current class isn't trained in this piece's weight.</summary>
		public static bool OffClass(ItemDrop.ItemData item, out ClassDef cls, out Weight weight)
		{
			cls = ClassSystem.Current;
			weight = Of(item);
			if (cls?.Armor == null || cls.Armor.Count == 0 || weight == Weight.None) return false;
			foreach (string w in cls.Armor)
				if (string.Equals(w, weight.ToString(), StringComparison.OrdinalIgnoreCase)) return false;
			return true;
		}

		public static string Warning(ClassDef cls, Weight weight)
		{
			switch (weight)
			{
				case Weight.Heavy: return $"Too heavy for a {cls.Name}: armor halved";
				case Weight.Mage: return $"Mage armor doesn't suit a {cls.Name}: armor halved";
				default: return $"Too light for a {cls.Name}: armor halved";
			}
		}

		/// <summary>lla-armor: each worn piece's weight, armor and what it counts for.</summary>
		[HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
		private static class Patch_Command
		{
			private static void Postfix()
			{
				new Terminal.ConsoleCommand("lla-armor", "- Legendary Loot: your armor by piece, with your class's armor training", args =>
				{
					Player p = Player.m_localPlayer;
					if (p == null) { args.Context.AddString("Load into a world first."); return; }
					ClassDef cls = ClassSystem.Current;
					args.Context.AddString(cls == null ? "No class: armor counts in full."
						: $"{cls.Name}: trained in {(cls.Armor == null || cls.Armor.Count == 0 ? "any armor" : string.Join(", ", cls.Armor))}.");
					foreach (ItemDrop.ItemData item in p.GetInventory().GetEquippedItems())
					{
						Weight w = Of(item);
						if (w == Weight.None) continue;
						bool off = OffClass(item, out _, out _);
						float armor = item.GetArmor();
						args.Context.AddString($"  {Localization.instance.Localize(item.m_shared.m_name)}: {w}, armor {armor:0.#}" +
						                       (off ? $", counts {armor * OffClassShare:0.#} (off-class)" : "") +
						                       $" [speed {item.m_shared.m_movementModifier * 100f:0.#}%, eitr regen {item.m_shared.m_eitrRegenModifier * 100f:0.#}%]");
					}
					args.Context.AddString($"Body armor: {p.GetBodyArmor():0.#}");
				});
			}
		}

		[HarmonyPatch(typeof(Player), nameof(Player.GetBodyArmor))]
		private static class Patch_BodyArmor
		{
			private static void Postfix(Player __instance, ref float __result)
			{
				if (__instance != Player.m_localPlayer) return;
				Inventory inv = __instance.GetInventory();
				if (inv == null) return;
				foreach (ItemDrop.ItemData item in inv.GetEquippedItems())
					if (OffClass(item, out _, out _)) __result -= item.GetArmor() * (1f - OffClassShare);
				if (__result < 0f) __result = 0f;
			}
		}

		[HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetTooltip),
			typeof(ItemDrop.ItemData), typeof(int), typeof(bool), typeof(float), typeof(int), typeof(bool))]
		[HarmonyPriority(Priority.Low - 1)]   // after our affix block
		private static class Patch_Tooltip
		{
			private static void Postfix(ItemDrop.ItemData item, ref string __result)
			{
				if (__result == null || !OffClass(item, out ClassDef cls, out Weight weight)) return;
				string line = $"<color=#FF6B5A>{Warning(cls, weight)}</color>";
				if (__result.Contains(line)) return;
				__result = __result.TrimEnd() + "\n\n" + line;
			}
		}
	}
}
