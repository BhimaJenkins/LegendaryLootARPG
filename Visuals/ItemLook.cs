using LegendaryLoot.Core;

namespace LegendaryLoot
{
	/// <summary>
	/// The tier an item is drawn as (slot background, tooltip frame and title): a magic item's own tier, and the
	/// Unique look for special mod items like The Bag of Holding. Looks only: nothing else treats them as magic.
	/// </summary>
	public static class ItemLook
	{
		public static Tier TierOf(ItemDrop.ItemData item)
		{
			if (item == null) return Tier.None;
			MagicItem magic = item.GetMagic();
			if (magic != null) return magic.Tier;
			return Bags.BagOfHolding.Is(item) ? Tier.Unique : Tier.None;
		}

		/// <summary>Special items (not magic) that wear the Unique look.</summary>
		public static bool LooksUnique(ItemDrop.ItemData item) => item != null && item.GetMagic() == null && TierOf(item) == Tier.Unique;
	}
}
