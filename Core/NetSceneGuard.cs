using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LegendaryLoot.Core
{
	/// <summary>
	/// Safety net for a broken network object. If any mod deletes a networked object the wrong way (or leaves it
	/// without its network data), the game's list of nearby objects keeps an entry it can't read. Then
	/// ZNetScene.RemoveObjects throws every frame: the console fills with NullReferenceExceptions and the world
	/// stops loading and unloading around you (a black screen after leaving a dungeon or using a portal).
	/// When that happens we take the broken entries off the list (and remove what's left of the object), and log
	/// what it was, so the next frame works again and the log shows which object (and so which mod) caused it.
	/// </summary>
	[HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.RemoveObjects))]
	internal static class NetSceneGuard
	{
		private static readonly HashSet<string> Reported = new HashSet<string>();

		private static Exception Finalizer(ZNetScene __instance, Exception __exception)
		{
			if (__exception == null || __instance == null) return __exception;
			if (!(__exception is NullReferenceException) && !(__exception is MissingReferenceException)) return __exception;
			try
			{
				var bad = new List<ZDO>();
				foreach (KeyValuePair<ZDO, ZNetView> kv in __instance.m_instances)
				{
					ZNetView view = kv.Value;
					if (kv.Key == null || view == null || view.GetZDO() == null) bad.Add(kv.Key);
				}
				if (bad.Count == 0) return __exception;   // something else went wrong: let the game report it
				foreach (ZDO zdo in bad)
				{
					__instance.m_instances.TryGetValue(zdo, out ZNetView view);
					string name = Describe(zdo, view);
					__instance.m_instances.Remove(zdo);
					if (view != null) UnityEngine.Object.Destroy(view.gameObject);   // a leftover without its network data
					if (Reported.Add(name))
						Plugin.Log.LogWarning($"Removed a broken network object from the world list: {name}. Some mod deleted it " +
						                      "the wrong way; without this fix the game errors every frame and the world stops loading.");
				}
				__instance.m_tempRemoved.Clear();
				return null;   // handled: the next frame runs normally
			}
			catch (Exception ex)
			{
				Plugin.Debug($"Network object safety net: {ex.Message}");
				return __exception;
			}
		}

		private static string Describe(ZDO zdo, ZNetView view)
		{
			string name = null;
			try
			{
				if (view != null) name = Utils.GetPrefabName(view.gameObject);
				if (string.IsNullOrEmpty(name) && zdo != null && ZNetScene.instance != null)
				{
					GameObject prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
					if (prefab != null) name = prefab.name;
				}
			}
			catch { /* best effort */ }
			return string.IsNullOrEmpty(name) ? "an unknown object" : name;
		}
	}
}
