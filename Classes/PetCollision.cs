using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// Hunter pets (and spirit wolves) don't block players: you walk through them, and they through you, instead of
	/// getting stuck on each other. Only the physical bump between a pet's body and a player's body is turned off;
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
				if (c == null || c.IsPlayer() || !HunterPet.IsAnyPet(c)) continue;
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

		[HarmonyPatch(typeof(Game), nameof(Game.Start))]
		private static class Patch_Reset
		{
			private static void Postfix() => Done.Clear();
		}
	}
}
