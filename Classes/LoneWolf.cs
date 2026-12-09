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
		/// <summary>Per kill, over KillSeconds, once every boss is beaten; less before (see KillShare).</summary>
		public const float KillSeconds = 5f, KillHealthMax = 10f, KillStaminaMax = 20f;
		public const int KillStacks = 3;
		public const string Buff = "lonewolf";

		public static bool Active => HunterPet.Stabled;
		private static int Bosses => Mathf.Max(0, HunterPet.Tier());

		/// <summary>The kill regeneration grows with bosses beaten: 1/8 with none, the full amount after the last.</summary>
		private static float KillShare
		{
			get
			{
				int max = Mathf.Max(1, (DataStore.Classes.Pets?.Tiers?.Count ?? 8) - 1);
				return Mathf.Clamp01((Mathf.Min(Bosses, max) + 1f) / (max + 1f));
			}
		}

		public static float KillHealth => KillHealthMax * KillShare;
		public static float KillStamina => KillStaminaMax * KillShare;

		/// <summary>Percent less damage taken right now.</summary>
		public static float DamageReduction => Active ? LessPerBoss * Bosses : 0f;
		/// <summary>Percent more movement speed right now.</summary>
		public static float Speed => Active ? SpeedPerBoss * Bosses : 0f;

		public static string Text()
		{
			int b = Bosses;
			return $"Pets stabled. Per boss beaten: {LessPerBoss:0}% less damage taken and +{SpeedPerBoss:0}% movement speed (now {LessPerBoss * b:0}% and +{SpeedPerBoss * b:0}%). " +
			       $"Each kill regenerates {KillHealth:0.#}% health and {KillStamina:0.#}% stamina over {KillSeconds:0} s (up to {KillHealthMax:0}% and {KillStaminaMax:0}% after the last boss; stacks {KillStacks}x).";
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
					__instance.Heal(__instance.GetMaxHealth() * KillHealth / KillSeconds / 100f * stacks, true);
				__instance.AddStamina(__instance.GetMaxStamina() * KillStamina / KillSeconds / 100f * stacks);
			}
		}
	}
}
