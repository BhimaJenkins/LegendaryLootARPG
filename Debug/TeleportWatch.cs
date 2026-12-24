using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LegendaryLoot
{
	/// <summary>
	/// Black-screen diagnostics. Leaving a dungeon (or any teleport) shows a black loading screen until every object
	/// around the destination exists in the game. If one never appears, the screen stays black. While a teleport runs
	/// longer than a few seconds, this writes to the log what the game is still waiting for: the zone, the floor, and the
	/// objects that have network data but no object in the game, by prefab name. Always on (it only writes when stuck).
	/// </summary>
	public static class TeleportWatch
	{
		private const float After = 6f, Every = 3f;
		private static float _since = -1f, _next;

		[HarmonyPatch(typeof(Player), nameof(Player.UpdateTeleport))]
		private static class Patch
		{
			private static void Postfix(Player __instance)
			{
				if (__instance != Player.m_localPlayer) return;
				if (!__instance.m_teleporting) { _since = -1f; return; }
				if (_since < 0f) { _since = Time.time; _next = Time.time + After; return; }
				if (Time.time < _next) return;
				_next = Time.time + Every;
				try { Report(__instance); }
				catch (Exception e) { Plugin.Log.LogWarning($"[Teleport] {e.Message}"); }
			}
		}

		private static void Report(Player p)
		{
			Vector3 to = p.m_teleportTargetPos;
			ZNetScene scene = ZNetScene.instance;
			bool zone = ZoneSystem.instance != null && ZoneSystem.instance.IsZoneLoaded(ZoneSystem.GetZone(to));
			bool ready = scene != null && scene.IsAreaReady(to);
			bool floor = ZoneSystem.instance != null && ZoneSystem.instance.FindFloor(to, out _);
			var missing = new Dictionary<string, int>();
			if (scene != null && zone && !ready)
				foreach (ZDO zdo in scene.m_tempCurrentObjects)
				{
					if (!scene.IsPrefabZDOValid(zdo) || scene.FindInstance(zdo)) continue;
					GameObject prefab = scene.GetPrefab(zdo.GetPrefab());
					string name = prefab != null ? prefab.name : "unknown prefab " + zdo.GetPrefab();
					missing[name] = missing.TryGetValue(name, out int n) ? n + 1 : 1;
				}
			var list = new List<string>();
			foreach (KeyValuePair<string, int> kv in missing) list.Add(kv.Value > 1 ? $"{kv.Key} x{kv.Value}" : kv.Key);
			Plugin.Log.LogWarning($"[Teleport] Still loading after {Time.time - _since:0} s, to {to:F0}: zone loaded={zone}, area ready={ready}, " +
			                      $"floor found={floor}, timer={p.m_teleportTimer:0.0}, distant={p.m_distantTeleport}" +
			                      (list.Count > 0 ? $". Waiting for objects that never appeared: {string.Join(", ", list)}" : ""));
		}
	}
}
