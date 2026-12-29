using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using LegendaryLoot.Classes;
using LegendaryLoot.Vendors;
using UnityEngine;

namespace LegendaryLoot.Compat
{
	/// <summary>
	/// shudnal's TradersExtended (in modpacks like Savheim) rebuilds the game's store window: its own panel, item
	/// lists, prices and currency. Our class trainers, Boogie and Grillo, and Haldor, Hildir and the Bog Witch (with
	/// our quest boards and shops) are built on that same window, so it took them over. Here every one of its store
	/// window hooks steps aside while one of OUR traders' windows is open (and its item-list rewrite skips our traders),
	/// so the game's own code runs and ours on top of it. Any other trader keeps TradersExtended. Only active when
	/// TradersExtended is installed.
	/// </summary>
	public static class TradersExtendedCompat
	{
		private const string Guid = "LegendaryLoot.TradersExtendedCompat";
		private static bool _ours;   // one of our traders' windows is open

		/// <summary>Our traders: class trainers, Boogie and Grillo, and Haldor, Hildir and the Bog Witch.</summary>
		public static bool Ours(Trader t)
		{
			if (t == null) return false;
			if (TrainerNpc.Of(t) != null || StallVendor.Of(t) != null) return true;
			string n = Utils.GetPrefabName(t.gameObject);
			foreach (string v in new[] { "Haldor", "Hildir", "BogWitch" })
				if (n.IndexOf(v, StringComparison.OrdinalIgnoreCase) >= 0) return true;
			return false;
		}

		/// <summary>Called once after every mod has loaded.</summary>
		public static void Apply()
		{
			Assembly te = null;
			foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
				if (a.GetName().Name == "TradersExtended") { te = a; break; }
			if (te == null) return;

			var harmony = new Harmony(Guid);
			int stepped = 0;
			Type[] types;
			try { types = te.GetTypes(); }
			catch (ReflectionTypeLoadException e) { types = Array.FindAll(e.Types, x => x != null); }
			foreach (Type t in types)
			{
				// Its patch classes for the store window and traders: StoreGui_*, Trader_* (nested, Harmony-attributed).
				if (!t.IsNested || !(t.Name.StartsWith("StoreGui_") || t.Name.StartsWith("Trader_"))) continue;
				foreach (MethodInfo m in t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
				{
					HarmonyMethod skip = SkipFor(m);
					if (skip == null) continue;
					try { harmony.Patch(m, prefix: skip); stepped++; }
					catch (Exception e) { Plugin.Debug($"[Compat] TradersExtended {t.Name}.{m.Name}: {e.Message}"); }
				}
			}
			// Its store-window rebuild (once, when the window is made): snapshot the layout just before and just after it.
			foreach (Type t in types)
			{
				if (!t.IsNested || t.Name != "StoreGui_Awake_InitializePanel") continue;
				MethodInfo post = t.GetMethod("Postfix", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
				if (post == null) continue;
				harmony.Patch(post, prefix: new HarmonyMethod(typeof(TradersExtendedCompat), nameof(BeforeRebuild)),
					postfix: new HarmonyMethod(typeof(TradersExtendedCompat), nameof(AfterRebuild)));
			}
			Plugin.Log.LogInfo($"TradersExtended found: it steps aside for our traders ({stepped} hooks).");
		}

		/// <summary>The right "step aside" for one of its hook methods, by what it returns.</summary>
		private static HarmonyMethod SkipFor(MethodInfo m)
		{
			switch (m.Name)
			{
				case "Prefix" when m.ReturnType == typeof(bool):
					return new HarmonyMethod(typeof(TradersExtendedCompat), nameof(SkipBoolPrefix));
				case "Prefix":
				case "Postfix":
					return m.ReturnType == typeof(void) ? new HarmonyMethod(typeof(TradersExtendedCompat), nameof(SkipVoid)) : null;
				case "Finalizer" when m.ReturnType == typeof(Exception):
					return new HarmonyMethod(typeof(TradersExtendedCompat), nameof(SkipFinalizer));
				default:
					return null;
			}
		}

		// ---------- the store window's layout ----------

		/// <summary>One piece of the store window: where it sits, how big, and whether it shows.</summary>
		private struct State
		{
			public Transform Parent;
			public int Sibling;
			public bool Active;
			public bool Rect;
			public Vector2 AnchorMin, AnchorMax, Position, Size, Pivot;
			public Vector3 Scale;
		}

		private static Dictionary<Transform, State> _before, _after;   // the window before / after TradersExtended's rebuild
		private static bool? _showingOurs;

		private static Dictionary<Transform, State> Snapshot(Component root)
		{
			var d = new Dictionary<Transform, State>();
			if (root == null) return d;
			foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
			{
				var st = new State { Parent = t.parent, Sibling = t.GetSiblingIndex(), Active = t.gameObject.activeSelf, Scale = t.localScale };
				if (t is RectTransform r)
				{
					st.Rect = true;
					st.AnchorMin = r.anchorMin; st.AnchorMax = r.anchorMax; st.Position = r.anchoredPosition;
					st.Size = r.sizeDelta; st.Pivot = r.pivot;
				}
				d[t] = st;
			}
			return d;
		}

		private static void Restore(Dictionary<Transform, State> layout)
		{
			foreach (KeyValuePair<Transform, State> kv in layout)
			{
				Transform t = kv.Key;
				if (t == null) continue;
				State st = kv.Value;
				if (t.parent != st.Parent && st.Parent != null) t.SetParent(st.Parent, false);
				if (st.Rect && t is RectTransform r)
				{
					r.anchorMin = st.AnchorMin; r.anchorMax = st.AnchorMax; r.pivot = st.Pivot;
					r.sizeDelta = st.Size; r.anchoredPosition = st.Position;
				}
				t.localScale = st.Scale;
				if (t.gameObject.activeSelf != st.Active) t.gameObject.SetActive(st.Active);
			}
			foreach (KeyValuePair<Transform, State> kv in layout)
				if (kv.Key != null && kv.Key.GetSiblingIndex() != kv.Value.Sibling) kv.Key.SetSiblingIndex(kv.Value.Sibling);
		}

		private static void BeforeRebuild(object[] __args) { foreach (object a in __args ?? new object[0]) if (a is StoreGui g) _before = Snapshot(g); }
		private static void AfterRebuild(object[] __args) { foreach (object a in __args ?? new object[0]) if (a is StoreGui g) { _after = Snapshot(g); _showingOurs = null; } }

		/// <summary>
		/// Our trader: the window as the game built it, TradersExtended's extra panels hidden. Any other trader: the window
		/// as TradersExtended rebuilt it.
		/// </summary>
		private static void Layout(bool ours)
		{
			if (_before == null || _after == null || _showingOurs == ours) return;
			_showingOurs = ours;
			try
			{
				if (ours)
				{
					Restore(_before);
					foreach (Transform t in _after.Keys)
						if (t != null && !_before.ContainsKey(t) && t.gameObject.activeSelf) t.gameObject.SetActive(false);
				}
				else Restore(_after);
			}
			catch (Exception e) { Plugin.Debug($"[Compat] TradersExtended layout: {e.Message}"); }
		}

		/// <summary>A void hook: skipped while our trader's window is open.</summary>
		private static bool SkipVoid() => !_ours;

		/// <summary>A hook that can stop the game's own code: skipped, and the game's code runs.</summary>
		private static bool SkipBoolPrefix(ref bool __result)
		{
			if (!_ours) return true;
			__result = true;
			return false;
		}

		/// <summary>Its item-list rewrite (a finalizer): skipped for our traders, passing any error on unchanged.</summary>
		private static bool SkipFinalizer(object[] __args, ref Exception __result)
		{
			Trader t = null;
			Exception ex = null;
			if (__args != null)
				foreach (object a in __args)
				{
					if (a is Trader tr) t = tr;
					else if (a is Exception e) ex = e;
				}
			if (!_ours && !Ours(t)) return true;
			__result = ex;
			return false;
		}

		private static bool _applied;

		/// <summary>Once every mod has loaded (the start screen), when TradersExtended's hooks exist.</summary>
		[HarmonyPatch(typeof(FejdStartup), nameof(FejdStartup.Awake))]
		private static class Patch_Startup
		{
			private static void Postfix()
			{
				if (_applied) return;
				_applied = true;
				try { Apply(); }
				catch (Exception e) { Plugin.Log.LogWarning($"TradersExtended compatibility: {e.Message}"); }
			}
		}

		/// <summary>Marks our trader's window open, before anything else sees it opening.</summary>
		[HarmonyPatch(typeof(StoreGui), nameof(StoreGui.Show))]
		private static class Patch_Show
		{
			[HarmonyPriority(Priority.First + 1)]
			private static void Prefix(Trader trader)
			{
				_ours = Ours(trader);
				Layout(_ours);
			}
		}

		[HarmonyPatch(typeof(StoreGui), nameof(StoreGui.Hide))]
		private static class Patch_Hide
		{
			[HarmonyPriority(Priority.Last)]
			private static void Postfix() => _ours = false;
		}
	}
}
