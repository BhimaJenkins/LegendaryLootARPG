using System;
using HarmonyLib;
using LegendaryLoot.Data;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// Class armor proficiency. Every helmet, chest and legs piece has a weight, read from the base item (affixes don't
	/// change it, so "no run-speed penalty" can't hide heavy armor):
	///   Heavy  — the base item slows you (iron, padded, carapace, flametal...)
	///   Mage   — the base item gives Eitr regen (Eitr-weave, Embla, Magic Supremacy's robes...)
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
			if (item.m_shared.m_movementModifier < -0.001f) return Weight.Heavy;
			if (item.m_shared.m_eitrRegenModifier > 0.001f) return Weight.Mage;
			return Weight.Medium;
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
