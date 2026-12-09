using HarmonyLib;
using LegendaryLoot.Data;
using LegendaryLoot.Powers;
using UnityEngine;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// Lone Wolf: a Marksman Hunter who stables their pets at the Hunter trainer. It replaces Hunter's Bond:
	///  - less damage taken and more movement speed, per boss beaten (the same steps pets grow by);
	///  - each kill: health and stamina regenerate for a few seconds (stacks).
	/// </summary>
	public static class LoneWolf
	{
		public const float LessPerBoss = 2f, SpeedPerBoss = 2f;
		public const float KillSeconds = 5f, KillHealthPerSecond = 1f, KillStaminaPerSecond = 4f;
		public const int KillStacks = 3;
		public const string Buff = "lonewolf";

		public static bool Active => HunterPet.Stabled;
		private static int Bosses => Mathf.Max(0, HunterPet.Tier());

		/// <summary>Percent less damage taken right now.</summary>
		public static float DamageReduction => Active ? LessPerBoss * Bosses : 0f;
		/// <summary>Percent more movement speed right now.</summary>
		public static float Speed => Active ? SpeedPerBoss * Bosses : 0f;

		public static string Text()
		{
			int b = Bosses;
			return $"Pets stabled. Per boss beaten: {LessPerBoss:0}% less damage taken and +{SpeedPerBoss:0}% movement speed (now {LessPerBoss * b:0}% and +{SpeedPerBoss * b:0}%). " +
			       $"Each kill regenerates {KillHealthPerSecond * KillSeconds:0}% health and {KillStaminaPerSecond * KillSeconds:0}% stamina over {KillSeconds:0} s (stacks {KillStacks}x).";
		}

		/// <summary>The class passive shown in place of Hunter's Bond.</summary>
		public static TalentNode Node()
		{
			var n = new TalentNode { Id = "H-LW", Name = "Lone Wolf" };
			n.Ranks.Add(Text());
			n.Kind = TalentKind.Root;
			n.Prefix = "H";
			return n;
		}

		/// <summary>A creature you killed died.</summary>
		public static void Killed()
		{
			if (Active) Buffs.Add(Buff, 1f, KillSeconds, KillStacks);
		}

		private static float _next;

		[HarmonyPatch(typeof(Player), nameof(Player.Update))]
		private static class Patch_Regen
		{
			private static void Postfix(Player __instance)
			{
				if (__instance != Player.m_localPlayer || Time.time < _next) return;
				_next = Time.time + 1f;
				float stacks = Buffs.Get(Buff);
				if (stacks <= 0f || __instance.IsDead() || !Active) return;
				if (__instance.GetHealth() < __instance.GetMaxHealth())
					__instance.Heal(__instance.GetMaxHealth() * KillHealthPerSecond / 100f * stacks, true);
				__instance.AddStamina(__instance.GetMaxStamina() * KillStaminaPerSecond / 100f * stacks);
			}
		}
	}
}
