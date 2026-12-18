using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using LegendaryLoot.Data;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// Puts one trainer per class beside the spawn stones (StartTemple), once per world,
	/// and pings them on the map and minimap for 15 seconds the first time each character comes by.
	/// </summary>
	public static class StarterTrainers
	{
		private const string WorldKey = "LLA_TrainersPlaced";
		private const string PingKey = "LLA.trainerPing";
		private const float NearTemple = 70f;    // you must be this close for the area to be loaded
		private const float Ring = 13f;          // just outside the stones
		private const float Spread = 13f;        // degrees between trainers
		private const float PingSeconds = 15f;

		private static GameObject _driver;
		private static bool _haveTemple;
		private static Vector3 _temple;
		private static readonly List<Minimap.PinData> Pins = new List<Minimap.PinData>();
		private static float _pinsUntil;

		[HarmonyPatch(typeof(Game), nameof(Game.Start))]
		private static class Patch_Start
		{
			private static void Postfix()
			{
				_haveTemple = false;
				Pins.Clear();
				if (_driver != null) return;
				_driver = new GameObject("LLA_StarterTrainers");
				UnityEngine.Object.DontDestroyOnLoad(_driver);
				_driver.AddComponent<Driver>();
			}
		}

		private class Driver : MonoBehaviour
		{
			private float _next;

			private void Update()
			{
				if (Pins.Count > 0 && Time.time > _pinsUntil) ClearPins();
				if (Time.time < _next) return;
				_next = Time.time + 1f;
				try { Tick(); }
				catch (Exception ex) { Plugin.Log.LogWarning($"Starter trainers: {ex.Message}"); }
			}
		}

		private static void Tick()
		{
			Player p = Player.m_localPlayer;
			if (p == null || p.IsTeleporting() || ZNetScene.instance == null || ZoneSystem.instance == null) return;
			if (!Plugin.ClassesEnabled.Value) return;
			if (!FindTemple()) return;
			if (Flat(p.transform.position, _temple) > NearTemple || !ZNetScene.instance.IsAreaReady(_temple)) return;

			List<Piece> trainers = TrainersNear();
			if (trainers.Count == 0 && !ZoneSystem.instance.GetGlobalKey(WorldKey))
			{
				Place();
				ZoneSystem.instance.SetGlobalKey(WorldKey);
				foreach (string id in Trainers.Prefabs.Keys) ZoneSystem.instance.SetGlobalKey(ClassKey(id));
				return;   // ping next tick, once they exist
			}

			// A class added after this world's trainers went up (the Mage): its trainer joins the end of the row, once.
			if (trainers.Count > 0 && AddMissing(trainers)) return;

			if (trainers.Count > 0 && (p.m_customData == null || !p.m_customData.ContainsKey(PingKey)))
			{
				p.m_customData[PingKey] = "1";
				Ping(trainers);
			}
		}

		private static string ClassKey(string id) => "LLA_TrainerPlaced_" + id;

		private static bool AddMissing(List<Piece> trainers)
		{
			var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (Piece t in trainers) { string c = Trainers.ClassOf(t.gameObject); if (c != null) have.Add(c); }
			foreach (string id in have) if (!ZoneSystem.instance.GetGlobalKey(ClassKey(id))) ZoneSystem.instance.SetGlobalKey(ClassKey(id));
			foreach (KeyValuePair<string, GameObject> kv in Trainers.Prefabs)
			{
				if (have.Contains(kv.Key) || ZoneSystem.instance.GetGlobalKey(ClassKey(kv.Key))) continue;
				// Beside the row: one step past whichever end is flatter and dry.
				float min = float.MaxValue, max = float.MinValue;
				foreach (Piece t in trainers)
				{
					Vector3 d = t.transform.position - _temple;
					float a = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
					if (min != float.MaxValue && a - min > 180f) a -= 360f;   // keep the row's angles together
					min = Mathf.Min(min, a); max = Mathf.Max(max, a);
				}
				float centre = ZoneSystem.instance.GetGroundHeight(_temple), water = ZoneSystem.instance.m_waterLevel;
				Vector3 best = Vector3.zero;
				float bestScore = float.MaxValue;
				foreach (float a in new[] { max + Spread, min - Spread })
				{
					Vector3 at = _temple + new Vector3(Mathf.Sin(a * Mathf.Deg2Rad), 0f, Mathf.Cos(a * Mathf.Deg2Rad)) * Ring;
					float h = ZoneSystem.instance.GetGroundHeight(at);
					float score = Mathf.Abs(h - centre) + (h < water + 0.5f ? 100f : 0f);
					if (score < bestScore) { bestScore = score; best = at; best.y = h; }
				}
				Vector3 look = _temple - best;
				look.y = 0f;
				UnityEngine.Object.Instantiate(kv.Value, best, look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : Quaternion.identity);
				ZoneSystem.instance.SetGlobalKey(ClassKey(kv.Key));
				Plugin.Log.LogInfo($"Placed the {kv.Key} trainer beside the other class trainers.");
				if (Player.m_localPlayer != null && Player.m_localPlayer.m_customData != null) Player.m_localPlayer.m_customData.Remove(PingKey);   // ping the row again
				return true;
			}
			return false;
		}

		private static bool FindTemple()
		{
			if (_haveTemple) return true;
			string name = Game.instance != null ? Game.instance.m_StartLocation : "StartTemple";
			if (string.IsNullOrEmpty(name)) name = "StartTemple";
			if (ZoneSystem.instance.GetLocationIcon(name, out Vector3 pos)
				|| (ZNet.instance != null && ZNet.instance.IsServer() && ZoneSystem.instance.FindClosestLocation(name, Vector3.zero, out ZoneSystem.LocationInstance li) && (pos = li.m_position) != Vector3.zero))
			{
				_temple = pos;
				_haveTemple = true;
			}
			return _haveTemple;
		}

		private static List<Piece> TrainersNear()
		{
			var all = new List<Piece>();
			Piece.GetAllPiecesInRadius(_temple, 40f, all);
			all.RemoveAll(pc => pc == null || Trainers.ClassOf(pc.gameObject) == null);
			return all;
		}

		/// <summary>The trainers stand side by side on the flattest dry side of the stones, facing the middle.</summary>
		private static void Place()
		{
			var ids = new List<string>();
			foreach (ClassDef c in DataStore.Classes.Classes)
				if (Trainers.Prefabs.ContainsKey(c.Id)) ids.Add(c.Id);
			if (ids.Count == 0) return;

			float centre = ZoneSystem.instance.GetGroundHeight(_temple);
			float water = ZoneSystem.instance.m_waterLevel;
			float bestAngle = 0f, bestScore = float.MaxValue;
			for (int i = 0; i < 16; i++)
			{
				float angle = i * 22.5f, score = 0f;
				for (int k = 0; k < ids.Count; k++)
				{
					Vector3 at = Spot(angle, k, ids.Count);
					float h = ZoneSystem.instance.GetGroundHeight(at);
					score += Mathf.Abs(h - centre);
					if (h < water + 0.5f) score += 100f;
				}
				if (score < bestScore) { bestScore = score; bestAngle = angle; }
			}

			for (int k = 0; k < ids.Count; k++)
			{
				Vector3 at = Spot(bestAngle, k, ids.Count);
				at.y = ZoneSystem.instance.GetGroundHeight(at);
				Vector3 look = _temple - at;
				look.y = 0f;
				Quaternion rot = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : Quaternion.identity;
				UnityEngine.Object.Instantiate(Trainers.Prefabs[ids[k]], at, rot);
			}
			Plugin.Log.LogInfo($"Placed {ids.Count} class trainers by the spawn stones.");
		}

		private static Vector3 Spot(float angle, int index, int count)
		{
			float a = (angle + (index - (count - 1) * 0.5f) * Spread) * Mathf.Deg2Rad;
			return _temple + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * Ring;
		}

		private static void Ping(List<Piece> trainers)
		{
			Minimap map = Minimap.instance;
			if (map == null) return;
			ClearPins();
			foreach (Piece t in trainers)
			{
				Minimap.PinData pin = map.AddPin(t.transform.position, Minimap.PinType.Ping, "", false, false, 0L);
				pin.m_animate = true;
				Pins.Add(pin);
			}
			_pinsUntil = Time.time + PingSeconds;
			MessageHud.instance?.ShowMessage(MessageHud.MessageType.Center, "Class trainers await you by the spawn stones");
		}

		private static void ClearPins()
		{
			Minimap map = Minimap.instance;
			foreach (Minimap.PinData pin in Pins)
				if (map != null && pin != null) map.RemovePin(pin);
			Pins.Clear();
		}

		private static float Flat(Vector3 a, Vector3 b)
		{
			a.y = 0f; b.y = 0f;
			return Vector3.Distance(a, b);
		}
	}
}
