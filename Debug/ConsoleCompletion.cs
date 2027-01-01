using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LegendaryLoot.Core;
using LegendaryLoot.Data;
using UnityEngine;

namespace LegendaryLoot
{
	/// <summary>
	/// Tab completion for the lla- console commands: after the command, Tab fills in (and cycles through) what can go
	/// in the word you're typing: tiers, biomes, affixes, Unique ids, creatures, enemy affixes, classes, events...
	/// The game only completes the first word after a command, so this takes over for lla- commands and completes the
	/// last word, wherever it is ("lla-enemy 4 2 greyd" + Tab). Numbers (counts, stars) are skipped when working out
	/// which word you're on. Names with spaces are offered with hyphens, which every lla- command accepts.
	/// </summary>
	[HarmonyPatch(typeof(Terminal), nameof(Terminal.tabCycle))]
	public static class ConsoleCompletion
	{
		private static readonly System.Reflection.FieldInfo InputField = AccessTools.Field(typeof(Terminal), "m_input");
		private static readonly string[] Events = { "Horde", "Champion", "Ambush", "Shrine", "Defend", "Boss" };

		private static void Prefix(Terminal __instance, ref string word, ref List<string> options, bool usePrefix)
		{
			if (usePrefix || ServerDevcommands) return; // the command itself: the game's own list. Server Devcommands: its own (below)
			try
			{
				// The console box (read by reflection: its type lives in a game assembly this mod doesn't reference).
				var input = InputField.GetValue(__instance) as TMPro.TMP_InputField;
				string text = input != null ? input.text : null;
				if (string.IsNullOrEmpty(text) || !text.StartsWith("lla-", StringComparison.OrdinalIgnoreCase)) return;
				string[] parts = text.Split(' ');
				if (parts.Length < 2) return;
				var before = new List<string>();
				for (int i = 1; i < parts.Length - 1; i++)
					if (parts[i].Length > 0 && !int.TryParse(parts[i], out _)) before.Add(parts[i]);
				List<string> opts = For(parts[0].ToLowerInvariant(), before);
				if (opts == null) return;
				word = parts[parts.Length - 1];
				options = opts;
			}
			catch (Exception ex) { Plugin.Debug($"Console completion: {ex.Message}"); }
		}

		// ---------- Server Devcommands ----------
		// That mod replaces the console's autocomplete with its own (and shows "No autocomplete available." for commands
		// it doesn't know). When it's installed, the same lists are handed to it instead, through its public
		// AutoComplete.Register (found by name, so it isn't needed to build or run this mod).

		private static readonly string[] Commands =
		{
			"lla-class", "lla-drop", "lla-tier", "lla-unique", "lla-affix", "lla-kill100", "lla-enemy", "lla-uniqueenemy",
			"lla-boss", "lla-event", "lla-hunted", "lla-chestpings", "lla-procs", "lla-proctext", "lla-raids", "lla-armor", "lla-pool", "lla-speed", "lla-summons", "lla-aura",
		};

		private static bool? _sdc;
		private static bool ServerDevcommands => _sdc ?? (_sdc = AccessTools.TypeByName("ServerDevcommands.AutoComplete") != null).Value;
		private static bool _registered;

		[HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
		private static class Patch_Init
		{
			[HarmonyPriority(Priority.Last)]
			private static void Postfix()
			{
				if (_registered || !ServerDevcommands) return;
				try
				{
					Type ac = AccessTools.TypeByName("ServerDevcommands.AutoComplete");
					var fn = typeof(Func<int, int, string[], List<string>>);
					var register = AccessTools.Method(ac, "Register", new[] { typeof(string), fn });
					if (register == null) { Plugin.Debug("Server Devcommands: no AutoComplete.Register to hand the lla- lists to."); return; }
					foreach (string cmd in Commands)
					{
						string c = cmd;
						Func<int, int, string[], List<string>> options = (index, sub, args) => ForSdc(c, index, args);
						register.Invoke(null, new object[] { c, options });
					}
					_registered = true;
					Plugin.Debug("Server Devcommands: lla- autocomplete registered.");
				}
				catch (Exception ex) { Plugin.Debug($"Server Devcommands autocomplete: {ex.Message}"); }
			}
		}

		/// <summary>Server Devcommands asks for the options of word 'index' (0 = the first after the command).</summary>
		private static List<string> ForSdc(string cmd, int index, string[] args)
		{
			try
			{
				var words = new List<string>(args ?? new string[0]);
				if (words.Count > 0 && words[0].StartsWith("lla-", StringComparison.OrdinalIgnoreCase)) words.RemoveAt(0);
				var before = new List<string>();
				for (int i = 0; i < index && i < words.Count; i++)
					if (words[i].Length > 0 && !int.TryParse(words[i], out _)) before.Add(words[i]);
				return For(cmd, before);
			}
			catch (Exception ex) { Plugin.Debug($"lla- autocomplete: {ex.Message}"); return null; }
		}

		/// <summary>What can go in the next word of this command, given the words before it (numbers left out).</summary>
		private static List<string> For(string cmd, List<string> before)
		{
			int n = before.Count; // which word (after the command, not counting numbers) is being typed
			switch (cmd)
			{
				case "lla-class": return n == 0 ? Classes().Concat(new[] { "none" }).ToList() : null;
				case "lla-drop":
					if (n == 0) return new[] { "boss" }.Concat(Biomes()).ToList();
					return n == 1 && Is(before[0], "boss") ? Biomes() : null;
				case "lla-tier":
					if (n == 0) return Tiers(true);
					return n == 1 ? Biomes() : null;
				case "lla-unique": return n == 0 ? Uniques() : null;
				case "lla-affix":
					if (n == 0) return Affixes();
					return n == 1 ? Tiers(false) : null;
				case "lla-kill100": return n == 0 ? Biomes() : null;
				case "lla-enemy": return Creatures(false).Concat(EnemyAffixes(false)).ToList();
				case "lla-uniqueenemy":
					if (n == 0) return new[] { "timer" }.Concat(Creatures(false)).ToList();
					return Is(before[0], "timer") ? null : EnemyAffixes(true);
				case "lla-boss":
					if (n == 0) return Creatures(true);
					return EnemyAffixes(true);
				case "lla-event": return n == 0 ? Events.ToList() : null;
				case "lla-hunted": return n == 0 ? new List<string> { "apex", "normal" } : null;
				case "lla-chestpings": return n == 0 ? new List<string> { "clear" } : null;
				case "lla-procs": return n == 0 ? new List<string> { "reset" } : null;
				case "lla-proctext": return n == 0 ? ProcText.Styles.Keys.ToList() : null;
			}
			return null;
		}

		private static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

		private static string Word(string s) => (s ?? "").Trim().Replace(' ', '-');

		private static List<string> Classes() =>
			DataStore.Classes.Classes.Where(c => c != null && !string.IsNullOrEmpty(c.Id)).Select(c => Word(c.Id)).ToList();

		private static List<string> Biomes() => DataStore.Loot.BiomeOrder.Select(Word).ToList();

		private static List<string> Tiers(bool unique) =>
			Enum.GetNames(typeof(Tier)).Where(t => t != "None" && (unique || t != "Unique")).ToList();

		private static List<string> Uniques() => DataStore.UniqueById.Keys.Select(Word).Distinct().ToList();

		private static List<string> Affixes() =>
			DataStore.Affixes.Where(a => a != null && !string.IsNullOrEmpty(a.Id)).Select(a => Word(a.Id)).Distinct().ToList();

		private static List<string> EnemyAffixes(bool boss)
		{
			var list = new List<string>();
			if (boss) list.AddRange(DataStore.Enemies.BossAffixes.Keys);
			list.AddRange(DataStore.Enemies.Effects.Keys);
			list.AddRange(DataStore.Enemies.Infusions.Keys);
			return list.Select(Word).Distinct().ToList();
		}

		private static List<string> _creatures, _bosses;

		/// <summary>Every creature in the game (bosses on their own), looked up once.</summary>
		private static List<string> Creatures(bool bosses)
		{
			if (_creatures == null && ZNetScene.instance != null)
			{
				_creatures = new List<string>();
				_bosses = new List<string>();
				foreach (GameObject go in ZNetScene.instance.m_prefabs)
				{
					if (go == null) continue;
					Character c = go.GetComponent<Character>();
					if (c == null || c is Player) continue;
					_creatures.Add(go.name);
					if (c.m_boss) _bosses.Add(go.name);
				}
			}
			return (bosses ? _bosses : _creatures) ?? new List<string>();
		}
	}
}
