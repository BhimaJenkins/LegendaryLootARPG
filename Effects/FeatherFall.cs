using HarmonyLib;
using UnityEngine;

namespace LegendaryLoot.Effects
{
	/// <summary>
	/// Feather Fall affix (legs and capes): falls at most 5 m/s, like the vanilla Feather Cape, and no fall damage.
	/// Hraesvelgr's Wings switches the slow fall off while worn (its dive needs full speed); no fall damage stays.
	/// </summary>
	public static class FeatherFall
	{
		private const string Id = "FeatherFall";
		private const float MaxFallSpeed = 5f;

		private static bool Active(Character c) =>
			c is Player p && PlayerStats.Has(p, Id);

		[HarmonyPatch(typeof(SEMan), nameof(SEMan.ModifyWalkVelocity))]
		private static class Patch_SlowFall
		{
			private static void Postfix(SEMan __instance, ref Vector3 vel)
			{
				Character c = __instance.m_character;
				if (!Active(c) || Powers.HraesvelgrsWings.IsWorn(c as Player)) return;
				if (vel.y < -MaxFallSpeed) vel.y = -MaxFallSpeed;
			}
		}

		[HarmonyPatch(typeof(SEMan), nameof(SEMan.ModifyFallDamage))]
		private static class Patch_NoFallDamage
		{
			private static void Postfix(SEMan __instance, ref float damage)
			{
				if (Active(__instance.m_character)) damage = 0f;
			}
		}
	}
}
