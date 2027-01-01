using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// Pets and summons don't block players: Hunter pets and spirit wolves, Blood Pact and the Seidr's skeletons, and
	/// any creature on the players' side that follows a player or was summoned (the Dead Raiser, Keen Combat's Primal
	/// Rally and skeleton staff, other mods' staffs). You walk through them, and they through you, instead of getting
	/// stuck on each other. Only the physical bump between a pet's body and a player's body is turned off;
	/// both still stand on the ground, hit walls, and fight normally (attacks find their targets a different way).
	/// Every pet and every player in view, so it also works for your friends' pets. On each player's game, so all of
	/// you need it to pass through each other's pets smoothly.
	/// </summary>
	internal static class PetCollision
	{
		private static float _next;
		private static readonly HashSet<long> Done = new HashSet<long>();
		private static readonly List<Collider> PetCols = new List<Collider>(), PlayerCols = new List<Collider>();

		private static bool On => Plugin.PetsPassThrough == null || Plugin.PetsPassThrough.Value;

		[HarmonyPatch(typeof(Player), nameof(Player.Update))]
		private static class Patch_Tick
		{
			private static void Postfix(Player __instance)
			{
				if (__instance != Player.m_localPlayer || Time.time < _next) return;
				_next = Time.time + 1f;
				if (!On) return;
				try { Apply(); }
				catch (System.Exception ex) { Plugin.Debug($"Pet collision: {ex.Message}"); }
			}
		}

		private static void Apply()
		{
			List<Player> players = Player.GetAllPlayers();
			foreach (Character c in Character.GetAllCharacters())
			{
				if (c == null || c.IsPlayer() || !(HunterPet.IsAnyPet(c) || IsCompanion(c))) continue;
				foreach (Player p in players)
				{
					if (p == null) continue;
					long key = ((long)c.GetInstanceID() << 32) ^ (uint)p.GetInstanceID();
					if (!Done.Add(key)) continue;
					c.GetComponentsInChildren(true, PetCols);
					p.GetComponentsInChildren(true, PlayerCols);
					foreach (Collider a in PetCols)
					{
						if (a == null || a.isTrigger) continue;
						foreach (Collider b in PlayerCols)
							if (b != null && !b.isTrigger) Physics.IgnoreCollision(a, b, true);
					}
				}
			}
			if (Done.Count > 4000) Done.Clear();   // old pairs (pets and players long gone); live ones are simply redone
		}

		/// <summary>
		/// A summon or companion on the players' side: tamed, or of the players' factions, and either following a player
		/// or a summon (the game's staff summons crumble after a while and carry a summon limit).
		/// </summary>
		private static bool IsCompanion(Character c)
		{
			if (!(c.IsTamed() || c.m_faction == Character.Faction.Players || c.m_faction == Character.Faction.PlayerSpawned)) return false;
			if (c.GetComponent<MonsterAI>() is MonsterAI ai && ai.GetFollowTarget() != null && ai.GetFollowTarget().GetComponent<Player>() != null) return true;
			if (c.GetComponent<CharacterTimedDestruction>() != null) return true;
			ZDO z = c.m_nview != null && c.m_nview.IsValid() ? c.m_nview.GetZDO() : null;
			return z != null && (z.GetInt(ZDOVars.s_maxInstances) > 0 || z.GetBool("KeenCombat_PrimalRally") || !string.IsNullOrEmpty(z.GetString(ZDOVars.s_follow)));
		}

		[HarmonyPatch(typeof(Game), nameof(Game.Start))]
		private static class Patch_Reset
		{
			private static void Postfix() => Done.Clear();
		}
	}
}
