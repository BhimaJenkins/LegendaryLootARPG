using HarmonyLib;
using LegendaryLoot.Effects;
using LegendaryLoot.Powers;
using UnityEngine;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// Regenerative Bond (Hunter, Tamer &amp; Survivalist): while dual wielding, a parry window 30 ms longer and a
	/// 50% bigger parry bonus; each parry heals you and your pets 5% of max health over 6 seconds.
	/// "Dual wielding": any weapon with a weapon or torch in the other hand (vanilla's torch and sword, or mods that
	/// put a second weapon in the left hand), and two-handed dual weapons: dual knives, dual axes, fist weapons and
	/// other mods' dual weapons (anything whose attack animation says "dual").
	/// </summary>
	public static class RegenerativeBond
	{
		public const float ExtraWindow = 0.03f, ParryBonus = 50f, HealPercent = 5f, HealSeconds = 6f;
		public const string Buff = "regenbond";

		private static float Stat(string key) => PlayerStats.Get(Player.m_localPlayer, key);
		public static bool Has => Stat("RegenerativeBond") > 0f;

		public static bool DualWielding(Humanoid h)
		{
			if (h == null) return false;
			ItemDrop.ItemData right = h.m_rightItem, left = h.m_leftItem;
			if (right != null && left != null && left != right)
			{
				ItemDrop.ItemData.ItemType lt = left.m_shared.m_itemType;
				if (lt == ItemDrop.ItemData.ItemType.Torch || lt == ItemDrop.ItemData.ItemType.OneHandedWeapon) return true;
			}
			ItemDrop.ItemData w = right ?? left;
			if (w == null || w.m_shared.m_itemType != ItemDrop.ItemData.ItemType.TwoHandedWeapon) return false;
			if (w.m_shared.m_skillType == Skills.SkillType.Unarmed) return true;   // fist weapons
			string anim = w.m_shared.m_attack?.m_attackAnimation ?? "";
			return anim.IndexOf("dual", System.StringComparison.OrdinalIgnoreCase) >= 0;
		}

		/// <summary>On: you have the talent and are dual wielding right now.</summary>
		public static bool Active(Humanoid h) => h == Player.m_localPlayer && Has && DualWielding(h);

		/// <summary>A parry while it's active: start (or restart) the heal.</summary>
		public static void Parried(Humanoid h)
		{
			if (!Active(h)) return;
			Buffs.Add(Buff, 1f, HealSeconds, 1);
			_next = 0f;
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
				if (!__instance.IsDead() && __instance.GetHealth() < __instance.GetMaxHealth())
					__instance.Heal(__instance.GetMaxHealth() * share, true);
				foreach (Character pet in HunterPet.Pets())
					if (pet != null && !pet.IsDead() && pet.GetHealth() < pet.GetMaxHealth())
						pet.Heal(pet.GetMaxHealth() * share, true);
			}
		}
	}
}
