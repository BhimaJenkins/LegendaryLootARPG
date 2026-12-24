using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LegendaryLoot
{
	/// <summary>
	/// Black-screen diagnostics. Leaving a dungeon (or any teleport) shows a black loading screen until every object
	/// around the destination exists in the game. If one never appears, the screen stays black. While a teleport runs
	/// longer than a few seconds, this writes to the log (with Debug logging on) what the game is still waiting for: the
	/// zone, the floor, and the objects that have a world record but no object in the game, by prefab name.
	/// Always, debug or not: stray world records of our own effects (LegendaryLoot.Classes.ReverseVfx.Spawned) are removed, once when the world
	/// loads and whenever a teleport is stuck on them, so older saves with such strays load again.
	/// </summary>
	public static class TeleportWatch
	{
		private const float After = 6f, Every = 3f;
		private static float _since = -1f, _next;
		private static bool _swept;

		[HarmonyPatch(typeof(Game), nameof(Game.Start))]
		private static class Patch_NewWorld { private static void Postfix() => _swept = false; }

		/// <summary>Removes every world record of one of our effects that has no object in the game. Returns how many.</summary>
		private static int Sweep()
		{
			ZDOMan man = ZDOMan.instance;
			ZNetScene scene = ZNetScene.instance;
			if (man == null || scene == null) return 0;
			var ours = new HashSet<int>();
			foreach (string n in LegendaryLoot.Classes.ReverseVfx.Spawned) ours.Add(n.GetStableHashCode());
			var stray = new List<ZDO>();
			foreach (ZDO zdo in man.m_objectsByID.Values)
				if (ours.Contains(zdo.GetPrefab()) && !scene.FindInstance(zdo)) stray.Add(zdo);
			foreach (ZDO zdo in stray)
			{
				if (!zdo.IsOwner()) zdo.SetOwner(ZDOMan.GetSessionID());
				man.DestroyZDO(zdo);
			}
			if (stray.Count > 0) Plugin.Log.LogInfo($"[Teleport] Removed {stray.Count} stray effect record(s) left in the world.");
			return stray.Count;
		}

		[HarmonyPatch(typeof(Player), nameof(Player.UpdateTeleport))]
		private static class Patch
		{
			private static void Postfix(Player __instance)
			{
				if (__instance != Player.m_localPlayer) return;
				if (!_swept) { _swept = true; Sweep(); }
				if (!__instance.m_teleporting) { _since = -1f; return; }
				if (_since < 0f) { _since = Time.time; _next = Time.time + After; return; }
				if (Time.time < _next) return;
				_next = Time.time + Every;
				try { Sweep(); if (Plugin.DebugLogging != null && Plugin.DebugLogging.Value) Report(__instance); }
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
