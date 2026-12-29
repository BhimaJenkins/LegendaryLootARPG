using HarmonyLib;
using LegendaryLoot.Data;
using LegendaryLoot.Loot;
using UnityEngine;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// Where class XP comes from:
	///  - kills: base + perStar x stars of the creature's home biome (bosses: the boss value). The game that owns
	///    the creature works the amount out and tells the killer; the killer shares it with every player within the
	///    Group XP range (full XP each). Kills by your tamed animals and summons count as yours.
	///  - quests (bounties, delves, trophy quests): questXpKills 0-star kills of the quest's biome, when claimed.
	///  - world events won: eventXpKills 0-star kills of the event's biome, for everyone near it.
	/// </summary>
	public static class ClassXp
	{
		private const string KillRpc = "LLA_ClassKill";
		private const string ShareRpc = "LLA_ClassXp";

		[HarmonyPatch(typeof(Game), nameof(Game.Start))]
		private static class Patch_Register
		{
			private static void Postfix()
			{
				ZRoutedRpc.instance.Register<ZDOID, float, Vector3>(KillRpc, OnKill);
				ZRoutedRpc.instance.Register<long, float, Vector3, float, string>(ShareRpc, OnShare);
			}
		}

		/// <summary>On the game that owns the creature: when a hit kills it, work out its XP and tell the attacker's game.</summary>
		[HarmonyPatch(typeof(Character), nameof(Character.RPC_Damage))]
		private static class Patch_Kill
		{
			private static void Prefix(Character __instance, out float __state) => __state = __instance.GetHealth();

			private static void Postfix(Character __instance, HitData hit, float __state)
			{
				if (!ClassSystem.Enabled) return;
				if (hit == null || __state <= 0f || __instance.GetHealth() > 0f || __instance.IsPlayer() || __instance.IsTamed()) return;
				if (hit.m_attacker.IsNone()) return;
				ZDO attackerZdo = ZDOMan.instance.GetZDO(hit.m_attacker);
				if (attackerZdo == null) return;
				float xp = KillXp(__instance);
				if (xp <= 0f) return;
				ZRoutedRpc.instance.InvokeRoutedRPC(attackerZdo.GetOwner(), KillRpc, hit.m_attacker, xp, __instance.transform.position);
			}
		}

		public static float KillXp(Character c)
		{
			string prefab = Utils.GetPrefabName(c.gameObject);
			int step = DropPatches.GetCreatureBiomeStep(prefab, c.transform.position, c);
			BiomeXpDef d = DataStore.Classes.Xp(step);
			if (c.IsBoss()) return d.Boss;
			int stars = Mathf.Max(0, c.GetLevel() - 1);
			return d.Base + d.PerStar * stars;
		}

		/// <summary>On the attacker's game: if the killer is this player (or their tamed animal or summon), share the XP.</summary>
		private static void OnKill(long sender, ZDOID attacker, float xp, Vector3 pos)
		{
			Player p = Player.m_localPlayer;
			if (p == null) return;
			if (attacker != p.GetZDOID())
			{
				ZDO z = ZDOMan.instance.GetZDO(attacker);
				if (z == null || !z.GetBool(ZDOVars.s_tamed) || z.GetString(ZDOVars.s_follow) != p.GetPlayerName()) return;
			}
			else { TalentEffects.Killed(pos); RogueEffects.Killed(xp, pos); } // Kill Rhythm, Cutpurse
			Share(p.GetPlayerID(), xp, pos, Plugin.GroupXpRange?.Value ?? 30f, null);
		}

		/// <summary>Gives XP to the given player and to every player within range of the spot (full XP each).</summary>
		public static void Share(long playerId, float xp, Vector3 pos, float range, string why)
		{
			if (ZRoutedRpc.instance == null) { OnShare(0, playerId, xp, pos, range, why ?? ""); return; }
			ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, ShareRpc, playerId, xp, pos, range, why ?? "");
		}

		private static void OnShare(long sender, long playerId, float xp, Vector3 pos, float range, string why)
		{
			Player p = Player.m_localPlayer;
			if (p == null || p.IsDead() || !ClassSystem.Enabled) return;
			bool mine = playerId != 0 && p.GetPlayerID() == playerId;
			if (!mine && Vector3.Distance(p.transform.position, pos) > range) return;
			ClassSystem.AddXp(xp, string.IsNullOrEmpty(why) ? null : why);
		}

		/// <summary>Quests (bounties, delves, trophy quests): XP when the reward is claimed.</summary>
		public static void QuestClaimed(int step)
		{
			if (!ClassSystem.Enabled) return;
			ClassSystem.AddXp(DataStore.Classes.Xp(step).Base * DataStore.Classes.QuestXpKills, "quest");
		}

		/// <summary>A won world event: XP for every player near it.</summary>
		public static void EventWon(int step, Vector3 pos, float range)
		{
			if (!ClassSystem.Enabled) return;
			Share(0, DataStore.Classes.Xp(step).Base * DataStore.Classes.EventXpKills, pos, range, "event");
		}
	}
}
