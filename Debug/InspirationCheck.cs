using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace LegendaryLoot
{
	/// <summary>
	/// Test command for Dreanegade's Magic Supremacy (only does anything when it's installed): lla-inspiration prints
	/// the state of its Inspiration system, read by reflection, so a fresh login can be compared with after a config edit.
	/// </summary>
	public static class InspirationCheck
	{
		[HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
		private static class Patch_Command
		{
			private static void Postfix()
			{
				new Terminal.ConsoleCommand("lla-inspiration", "[trace] - Legendary Loot test: Magic Supremacy's Inspiration state for your weapon", args =>
				{
					if (args.Length > 1 && args[1].Equals("trace", StringComparison.OrdinalIgnoreCase))
					{
						_trace = !_trace;
						args.Context.AddString("Heavy attack tracing " + (_trace ? "on: every heavy attack goes to the log." : "off."));
						return;
					}
					foreach (string line in Report()) args.Context.AddString(line);
					foreach (string line in Report()) Plugin.Log.LogInfo("[Inspiration] " + line);
				});
			}
		}

		// ---------- tracing heavy attacks (on while lla-inspiration trace is on) ----------
		private static bool _trace;
		private static int _beforePoints;

		private static int Points()
		{
			try
			{
				Type sys = AccessTools.TypeByName("Magic_Supremacy.InspirationSystem");
				Player p = Player.m_localPlayer;
				if (sys == null || p == null) return -1;
				object ctrl = AccessTools.Method(sys, "GetOrCreateController").Invoke(null, new object[] { p });
				return ctrl == null ? -1 : (int)AccessTools.Method(ctrl.GetType(), "GetCurrentPoints").Invoke(ctrl, null);
			}
			catch { return -1; }
		}

		[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack))]
		private static class Patch_Trace
		{
			[HarmonyPriority(Priority.First)]
			private static void Prefix(Humanoid __instance, bool secondaryAttack)
			{
				if (!_trace || !secondaryAttack || __instance != Player.m_localPlayer) return;
				_beforePoints = Points();
				Plugin.Log.LogInfo($"[Inspiration] heavy attack asked for: inAttack={__instance.InAttack()}, points={_beforePoints}, " +
				                   $"weapon={__instance.GetCurrentWeapon()?.m_dropPrefab?.name}\n{Environment.StackTrace}");
			}

			[HarmonyPriority(Priority.Last)]
			private static void Postfix(Humanoid __instance, bool secondaryAttack, bool __result, bool __runOriginal)
			{
				if (!_trace || !secondaryAttack || __instance != Player.m_localPlayer) return;
				Plugin.Log.LogInfo($"[Inspiration] heavy attack result: started={__result}, original ran={__runOriginal}, points {_beforePoints} -> {Points()}");
			}
		}

		private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

		private static object Get(Type t, object o, string name)
		{
			FieldInfo f = t.GetField(name, All);
			if (f != null) return f.GetValue(o);
			PropertyInfo p = t.GetProperty(name, All);
			return p != null ? p.GetValue(o, null) : "(no " + name + ")";
		}

		private static object Call(Type t, object o, string name, params object[] args)
		{
			MethodInfo m = AccessTools.Method(t, name);
			return m != null ? m.Invoke(o, args) : "(no " + name + ")";
		}

		private static IEnumerable<string> Report()
		{
			Type sys = AccessTools.TypeByName("Magic_Supremacy.InspirationSystem");
			if (sys == null) { yield return "Magic Supremacy isn't installed."; yield break; }
			var lines = new List<string>();
			try
			{
				lines.Add($"initialized={Get(sys, null, "_initialized")}, enabled={Call(sys, null, "IsSystemEnabled")}, " +
				          $"base max={Call(sys, null, "GetBaseMaxPoints")}, gain/s={Call(sys, null, "GetBaseGainPerSecond")}");
				var sources = Get(sys, null, "InspirationSourceDefs") as IList;
				var usages = Get(sys, null, "InspirationUsageDefs") as IList;
				lines.Add($"definitions: {sources?.Count} sources, {usages?.Count} consumers");

				Player p = Player.m_localPlayer;
				ItemDrop.ItemData w = p != null ? p.GetCurrentWeapon() : null;
				string prefab = w != null && w.m_dropPrefab != null ? w.m_dropPrefab.name : "(none)";
				lines.Add($"weapon: {prefab}, secondary attack: {(w != null && w.m_shared.m_secondaryAttack != null ? w.m_shared.m_secondaryAttack.m_attackAnimation : "-")}");
				object usage = w != null ? Call(sys, null, "GetUsageDef", w) : null;
				if (usage == null) lines.Add("its Inspiration use: none found for this weapon");
				else
				{
					Type u = usage.GetType();
					lines.Add($"its Inspiration use: primary={Get(u, usage, "PrimaryUsesInspiration")} cost {Get(u, usage, "PrimaryInspirationCost")}, " +
					          $"secondary={Get(u, usage, "SecondaryUsesInspiration")} cost {Get(u, usage, "SecondaryInspirationCost")}");
				}
				if (p != null)
				{
					object ctrl = Call(sys, null, "GetOrCreateController", p);
					if (ctrl == null) lines.Add("controller: none");
					else
					{
						Type c = ctrl.GetType();
						lines.Add($"controller: active={Call(c, ctrl, "IsActive")}, points={Call(c, ctrl, "GetCurrentPoints")}/{Call(c, ctrl, "GetCurrentMaxPoints")}, " +
						          $"progress={Call(c, ctrl, "GetCurrentProgress")}");
						var active = Call(c, ctrl, "CollectActiveSources") as IList;
						var names = new List<string>();
						if (active != null) foreach (object s in active) names.Add(Call(sys, null, "GetSourceDisplayName", s)?.ToString());
						lines.Add("active sources: " + (names.Count == 0 ? "none" : string.Join(", ", names)));
					}
				}
				// Who patches StartAttack, in the order Harmony runs them.
				MethodInfo start = AccessTools.Method(typeof(Humanoid), nameof(Humanoid.StartAttack));
				Patches info = Harmony.GetPatchInfo(start);
				if (info != null)
				{
					var pre = new List<string>();
					foreach (Patch pt in info.Prefixes) pre.Add($"{pt.owner}({pt.priority})");
					lines.Add("StartAttack prefixes: " + string.Join(", ", pre));
				}
			}
			catch (Exception ex) { lines.Add("error: " + (ex.InnerException ?? ex).Message); }
			foreach (string l in lines) yield return l;
		}
	}
}
