using HarmonyLib;
using LegendaryLoot.Core;

namespace LegendaryLoot.Loot
{
	/// <summary>Uniques last three times as long: a unique with 200 durability has 600.</summary>
	[HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetMaxDurability), new[] { typeof(int) })]
	internal static class UniqueDurability
	{
		public const float Multiplier = 3f;

		private static void Postfix(ItemDrop.ItemData __instance, ref float __result)
		{
			if (__result <= 0f || __instance?.m_customData == null || __instance.m_customData.Count == 0) return;
			MagicItem magic = __instance.GetMagic();
			if (magic != null && magic.Tier == Tier.Unique) __result *= Multiplier;
		}
	}
}
