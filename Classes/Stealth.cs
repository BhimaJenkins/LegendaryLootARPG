using HarmonyLib;
using UnityEngine;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// Unseen for a while (the Rogue's Vanish, Shadowstep and Shadow Dance): creatures can't see or hear you, and the ones
	/// hunting you lose track of you, except those within the "near" distance (Shadowstep spares the enemy right next to you).
	/// Stored on your character's network data, so it works in multiplayer on whichever game runs the creature.
	/// </summary>
	public static class Stealth
	{
		private const string UntilKey = "LLA.hideUntil", NearKey = "LLA.hideNear";

		private static double Now => ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : Time.time;

		/// <summary>Hides the player for this long. A longer hide already running is kept.</summary>
		public static void Hide(Player p, float seconds, float near = 0f)
		{
			ZDO zdo = p != null && p.m_nview != null ? p.m_nview.GetZDO() : null;
			if (zdo == null) return;
			float until = (float)(Now + seconds);
			if (zdo.GetFloat(UntilKey) > until && zdo.GetFloat(NearKey) <= near) return;
			zdo.Set(UntilKey, until);
			zdo.Set(NearKey, near);
		}

		/// <summary>Ends the hide early.</summary>
		public static void Reveal(Player p)
		{
			ZDO zdo = p != null && p.m_nview != null ? p.m_nview.GetZDO() : null;
			if (zdo != null) zdo.Set(UntilKey, 0f);
		}

		public static bool IsHidden(Player p) => SecondsLeft(p) > 0f;

		public static float SecondsLeft(Player p)
		{
			ZDO zdo = p != null && p.m_nview != null ? p.m_nview.GetZDO() : null;
			return zdo == null ? 0f : Mathf.Max(0f, zdo.GetFloat(UntilKey) - (float)Now);
		}

		/// <summary>True if this creature can't perceive the target from where it stands.</summary>
		public static bool HiddenFrom(Character target, Vector3 from)
		{
			if (!(target is Player p) || p.m_nview == null) return false;
			ZDO zdo = p.m_nview.GetZDO();
			if (zdo == null || zdo.GetFloat(UntilKey) <= (float)Now) return false;
			float near = zdo.GetFloat(NearKey);
			return near <= 0f || (p.transform.position - from).sqrMagnitude > near * near;
		}

		[HarmonyPatch(typeof(BaseAI), nameof(BaseAI.CanSenseTarget), typeof(Character), typeof(bool))]
		private static class Patch_Sense
		{
			private static void Postfix(BaseAI __instance, Character target, ref bool __result)
			{
				if (__result && HiddenFrom(target, __instance.transform.position)) __result = false;
			}
		}

		[HarmonyPatch(typeof(BaseAI), nameof(BaseAI.CanSeeTarget), typeof(Character))]
		private static class Patch_See
		{
			private static void Postfix(BaseAI __instance, Character target, ref bool __result)
			{
				if (__result && HiddenFrom(target, __instance.transform.position)) __result = false;
			}
		}

		[HarmonyPatch(typeof(BaseAI), nameof(BaseAI.CanHearTarget), typeof(Character))]
		private static class Patch_Hear
		{
			private static void Postfix(BaseAI __instance, Character target, ref bool __result)
			{
				if (__result && HiddenFrom(target, __instance.transform.position)) __result = false;
			}
		}

		/// <summary>The static check creatures use when looking for a new enemy.</summary>
		[HarmonyPatch(typeof(BaseAI), nameof(BaseAI.CanSenseTarget), typeof(Transform), typeof(Vector3), typeof(float), typeof(float),
			typeof(float), typeof(bool), typeof(bool), typeof(Character), typeof(bool), typeof(bool))]
		private static class Patch_SenseStatic
		{
			private static void Postfix(Transform me, Character target, ref bool __result)
			{
				if (__result && me != null && HiddenFrom(target, me.position)) __result = false;
			}
		}

		/// <summary>On the game running the creature: a creature hunting a hidden player loses track of them and calms down.</summary>
		[HarmonyPatch(typeof(MonsterAI), nameof(MonsterAI.UpdateTarget))]
		private static class Patch_LoseTrack
		{
			private static void Prefix(MonsterAI __instance)
			{
				Character t = __instance.m_targetCreature;
				if (t == null || !HiddenFrom(t, __instance.transform.position)) return;
				__instance.m_targetCreature = null;
				__instance.SetAlerted(false);
			}
		}
	}
}
