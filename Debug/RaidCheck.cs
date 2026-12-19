using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace LegendaryLoot
{
	/// <summary>
	/// Raid diagnostics. lla-raids prints the state of vanilla's raid clock and what you qualify for right now; and every
	/// time vanilla's own raid check comes round (every 46 min by default) the log gets a line saying what happened:
	/// the roll, and, when the roll passed, which raids were possible and which one started (or why none did).
	/// Only runs on the host / single player game, where vanilla decides raids.
	/// </summary>
	public static class RaidCheck
	{
		[HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
		private static class Patch_Command
		{
			private static void Postfix()
			{
				new Terminal.ConsoleCommand("lla-raids", "- Legendary Loot: vanilla raid clock, odds and which raids you qualify for", args =>
				{
					foreach (string line in Report()) args.Context.AddString(line);
				});
			}
		}

		private static IEnumerable<string> Report()
		{
			RandEventSystem rs = RandEventSystem.instance;
			if (rs == null) { yield return "No raid system yet (load into a world)."; yield break; }
			float rate = Game.m_eventRate;
			bool server = ZNet.instance != null && ZNet.instance.IsServer();
			yield return $"Raids are decided {(server ? "here (you're the host)" : "by the server, not this game")}.";
			if (rate <= 0f) { yield return "The world's raid rate is 0: raids are turned off (world modifiers)."; }
			else
			{
				float interval = rs.m_eventIntervalMin * 60f * rate;
				float chance = Mathf.Min(100f, rs.m_eventChance / rate);
				yield return $"Raid check every {interval / 60f:0.#} min (rate x{rate:0.##}); next in {Mathf.Max(0f, interval - rs.m_eventTimer) / 60f:0.#} min. Chance when it comes: {chance:0.#}%.";
			}
			RandomEvent active = rs.GetActiveEvent();
			if (active != null) yield return $"A raid is on now: {active.m_name}.";

			Player p = Player.m_localPlayer;
			if (p != null)
			{
				int baseValue = p.GetBaseValue();
				yield return $"Base value where you stand: {baseValue} (raids need 3 or more: you {(baseValue >= 3 ? "are" : "are NOT")} at a base).";
				yield return p.m_readyEvents.Count == 0
					? "Raids you're ready for (bosses, creatures and items you've seen): none."
					: $"Raids you're ready for (bosses, creatures and items you've seen): {string.Join(", ", p.m_readyEvents)}.";
			}
			if (server)
			{
				List<KeyValuePair<RandomEvent, Vector3>> possible = rs.GetPossibleRandomEvents();
				yield return possible.Count == 0
					? "Raids that could start if the check passed right now: none."
					: $"Raids that could start if the check passed right now: {string.Join(", ", possible.Select(kv => kv.Key.m_name))}.";
			}
		}

		// ---------- logging vanilla's own checks ----------

		[HarmonyPatch(typeof(RandEventSystem), nameof(RandEventSystem.UpdateRandomEvent))]
		private static class Patch_Check
		{
			private static void Prefix(RandEventSystem __instance, out float __state) => __state = __instance.m_eventTimer;

			private static void Postfix(RandEventSystem __instance, float __state)
			{
				// The timer only goes down when vanilla's check came round this frame.
				if (__instance.m_eventTimer >= __state || ZNet.instance == null || !ZNet.instance.IsServer()) return;
				try
				{
					List<KeyValuePair<RandomEvent, Vector3>> possible = __instance.GetPossibleRandomEvents();
					RandomEvent now = __instance.GetActiveEvent() ?? __instance.m_randomEvent;
					Player p = Player.m_localPlayer;
					Plugin.Log.LogInfo($"[Raids] Vanilla raid check: chance {Mathf.Min(100f, __instance.m_eventChance / Mathf.Max(0.01f, Game.m_eventRate)):0}%. " +
					                   $"Possible now: {(possible.Count == 0 ? "none" : string.Join(", ", possible.Select(kv => kv.Key.m_name)))}. " +
					                   (p != null ? $"Your base value: {p.GetBaseValue()}. " : "") +
					                   (now != null ? $"Raid running: {now.m_name}." : "No raid started."));
				}
				catch (Exception ex) { Plugin.Debug($"[Raids] {ex.Message}"); }
			}
		}
	}
}
