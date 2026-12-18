using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using LegendaryLoot.Data;
using UnityEngine;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// The local player's class, level and XP (classes.yml, configuration section 6 - Classes).
	/// Every class keeps its own level, XP and talents; only the current class counts. Saved on the character
	/// (customData LLA.class and LLA.classes), so it travels with the character between worlds.
	/// XP is banked: reaching a level's XP makes it ready to train, and training spends that XP.
	/// </summary>
	public static class ClassSystem
	{
		private const string CurrentKey = "LLA.class";
		private const string ProgressKey = "LLA.classes";

		public class Progress
		{
			public int Level = 1;
			public float Xp;            // banked toward the next level
			public string Talents = ""; // phase 5
		}

		private static readonly Dictionary<string, Progress> All = new Dictionary<string, Progress>(StringComparer.OrdinalIgnoreCase);
		private static string _current = "";
		private static Player _loadedFor;

		public static bool Enabled => Plugin.ClassesEnabled != null && Plugin.ClassesEnabled.Value;

		/// <summary>Raised when the class, level or XP changes (for the XP bar).</summary>
		public static event Action Changed;

		// ---------- reading ----------

		private static void EnsureLoaded()
		{
			Player p = Player.m_localPlayer;
			if (p == _loadedFor) return;
			_loadedFor = p;
			All.Clear();
			_current = "";
			if (p == null) return;
			if (p.m_customData.TryGetValue(CurrentKey, out string cur)) _current = cur ?? "";
			if (p.m_customData.TryGetValue(ProgressKey, out string text) && !string.IsNullOrEmpty(text))
			{
				foreach (string entry in text.Split(';'))
				{
					string[] f = entry.Split(',');
					if (f.Length < 3 || f[0].Length == 0) continue;
					var pr = new Progress();
					int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out pr.Level);
					float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out pr.Xp);
					if (f.Length > 3) pr.Talents = f[3];
					pr.Level = Mathf.Max(1, pr.Level);
					All[f[0]] = pr;
				}
			}
		}

		private static void Save()
		{
			Player p = Player.m_localPlayer;
			if (p == null) return;
			p.m_customData[CurrentKey] = _current;
			var sb = new StringBuilder();
			foreach (KeyValuePair<string, Progress> kv in All)
			{
				if (sb.Length > 0) sb.Append(';');
				sb.Append(kv.Key).Append(',')
				  .Append(kv.Value.Level.ToString(CultureInfo.InvariantCulture)).Append(',')
				  .Append(kv.Value.Xp.ToString("0.##", CultureInfo.InvariantCulture)).Append(',')
				  .Append(kv.Value.Talents ?? "");
			}
			p.m_customData[ProgressKey] = sb.ToString();
			Changed?.Invoke();
		}

		/// <summary>The current class, or null (no class chosen, or the class system is off).</summary>
		public static ClassDef Current
		{
			get
			{
				if (!Enabled) return null;
				EnsureLoaded();
				return DataStore.Classes.Find(_current);
			}
		}

		/// <summary>The current class's progress (null with no class).</summary>
		public static Progress Mine
		{
			get
			{
				ClassDef c = Current;
				if (c == null) return null;
				if (!All.TryGetValue(c.Id, out Progress pr)) { pr = new Progress(); All[c.Id] = pr; }
				return pr;
			}
		}

		public static Progress For(string classId)
		{
			EnsureLoaded();
			return All.TryGetValue(classId, out Progress pr) ? pr : null;
		}

		/// <summary>True if this character has ever picked the class (it has a level saved).</summary>
		public static bool HasPlayed(string classId)
		{
			EnsureLoaded();
			return !string.IsNullOrEmpty(classId) && All.ContainsKey(classId);
		}

		public static bool AnyPlayed()
		{
			EnsureLoaded();
			return All.Count > 0;
		}

		public static int MaxLevel => Mathf.Clamp(Math.Min(DataStore.Classes.MaxLevel, Plugin.LevelCap?.Value ?? 60), 1, 60);

		/// <summary>XP needed to reach the level after this one (0 at the cap).</summary>
		public static float XpToNext(int level)
		{
			if (level >= MaxLevel) return 0f;
			List<int> t = DataStore.Classes.LevelXp;
			int i = level - 1; // level 1 -> index 0 (XP for level 2)
			if (t == null || t.Count == 0) return 1000f;
			return t[Mathf.Clamp(i, 0, t.Count - 1)];
		}

		public static int TrainCost(int level)
		{
			List<int> t = DataStore.Classes.TrainCost;
			if (t == null || t.Count == 0) return 0;
			return t[Mathf.Clamp(level - 1, 0, t.Count - 1)];
		}

		public static bool ReadyToTrain
		{
			get
			{
				Progress pr = Mine;
				return pr != null && pr.Level < MaxLevel && pr.Xp >= XpToNext(pr.Level);
			}
		}

		/// <summary>Talent points by level: 2 at level 2, then 1 a level (60 at level 60).</summary>
		public static int TalentPoints(int level) => level < 2 ? 0 : level;

		// ---------- changing ----------

		/// <summary>Switch to a class (each class keeps its own level). Null or "none" clears the class.</summary>
		public static bool SetClass(string id)
		{
			EnsureLoaded();
			if (string.IsNullOrEmpty(id) || id.Equals("none", StringComparison.OrdinalIgnoreCase))
			{
				_current = "";
				Save();
				return true;
			}
			ClassDef c = DataStore.Classes.Find(id);
			if (c == null) return false;
			_current = c.Id;
			if (!All.ContainsKey(c.Id)) All[c.Id] = new Progress();
			Save();
			return true;
		}

		/// <summary>Adds XP to the current class (scaled by the XP multiplier). Says when a level is ready to train.</summary>
		public static void AddXp(float amount, string why = null)
		{
			Progress pr = Mine;
			Player p = Player.m_localPlayer;
			if (pr == null || p == null || amount <= 0f) return;
			if (pr.Level >= MaxLevel) return;
			bool wasReady = ReadyToTrain;
			amount *= Plugin.XpMultiplier?.Value ?? 1f;
			pr.Xp += amount;
			Save();
			XpBar.Gained(amount);
			if (!string.IsNullOrEmpty(why))
				p.Message(MessageHud.MessageType.TopLeft, $"+{amount:0} XP ({why})");
			if (!wasReady && ReadyToTrain)
				p.Message(MessageHud.MessageType.Center, $"Level {pr.Level + 1} is ready! Train it at a {Current.Name} trainer.");
			Plugin.Debug($"[Classes] +{amount:0.#} XP{(why != null ? " (" + why + ")" : "")}: {Current.Name} level {pr.Level}, {pr.Xp:0}/{XpToNext(pr.Level):0}");
		}

		/// <summary>Trains one level if its XP is banked (the trainer's gold is charged by the caller).</summary>
		public static bool Train()
		{
			Progress pr = Mine;
			if (pr == null || !ReadyToTrain) return false;
			pr.Xp -= XpToNext(pr.Level);
			pr.Level++;
			Save();
			Player.m_localPlayer?.Message(MessageHud.MessageType.Center, $"{Current.Name} level {pr.Level}!");
			return true;
		}

		/// <summary>Debug: set the current class's level (XP starts at 0).</summary>
		public static void SetLevel(int level)
		{
			Progress pr = Mine;
			if (pr == null) return;
			pr.Level = Mathf.Clamp(level, 1, MaxLevel);
			pr.Xp = 0f;
			Save();
		}

		// ---------- talents ----------

		/// <summary>The current class's talent tree (talents.yml), or null.</summary>
		public static TalentTree Tree => Current != null ? DataStore.Talents.For(Current.Id) : null;

		/// <summary>Points put into each talent, for the current class (the root is free and not stored).</summary>
		public static Dictionary<string, int> Talents()
		{
			var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
			Progress pr = Mine;
			if (pr == null || string.IsNullOrEmpty(pr.Talents)) return d;
			foreach (string part in pr.Talents.Split('/'))
			{
				int eq = part.IndexOf('=');
				if (eq <= 0) continue;
				if (int.TryParse(part.Substring(eq + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int r) && r > 0)
					d[part.Substring(0, eq)] = r;
			}
			return d;
		}

		private static void SetTalents(Dictionary<string, int> d)
		{
			Progress pr = Mine;
			if (pr == null) return;
			var sb = new StringBuilder();
			foreach (KeyValuePair<string, int> kv in d)
			{
				if (kv.Value <= 0) continue;
				if (sb.Length > 0) sb.Append('/');
				sb.Append(kv.Key).Append('=').Append(kv.Value.ToString(CultureInfo.InvariantCulture));
			}
			pr.Talents = sb.ToString();
			Save();
		}

		public static int Rank(string id)
		{
			TalentNode n = Tree?.Get(id);
			if (n != null && n.Kind == TalentKind.Root) return Mine != null ? 1 : 0;
			return Talents().TryGetValue(id, out int r) ? r : 0;
		}

		public static int SpentPoints()
		{
			int sum = 0;
			foreach (int v in Talents().Values) sum += v;
			return sum;
		}

		public static int SpentOnSide(int side)
		{
			TalentTree tree = Tree;
			if (tree == null) return 0;
			int sum = 0;
			foreach (KeyValuePair<string, int> kv in Talents())
			{
				TalentNode n = tree.Get(kv.Key);
				if (n != null && n.Side == side) sum += kv.Value;
			}
			return sum;
		}

		public static int PointsLeft => Mine == null ? 0 : Mathf.Max(0, TalentPoints(Mine.Level) - SpentPoints());

		/// <summary>Where a class bonus or major sits in its side's chain: class, class, major, four times (0 .. 11).</summary>
		public static int ChainIndex(TalentNode n)
		{
			if (n == null) return -1;
			if (n.Kind == TalentKind.Major) return 3 * (n.Segment - 1) + 2;
			if (n.Kind == TalentKind.ClassBonus) return 3 * (n.Segment - 1) + n.Pair;
			return -1;
		}

		/// <summary>
		/// Points a class bonus or major needs spent on its side before it opens. Inside a segment each step needs 5 more
		/// (the class bonus and its minors): class a, then class b at +5, then the major at +5. The next segment's class a
		/// only needs the major (its one point). So: 0, 5, 10, 11, 16, 21, 22 ... the last major at 43 (the 44th point).
		/// </summary>
		public static int SidePointsFor(TalentNode n)
		{
			if (n == null) return 0;
			int segBase = 11 * (n.Segment - 1);
			if (n.Kind == TalentKind.Major) return segBase + 10;
			if (n.Kind == TalentKind.ClassBonus) return segBase + 5 * n.Pair;
			return 0;
		}

		/// <summary>The node above this one in its side's chain (null for the first class bonus, which hangs from the root).</summary>
		public static string ChainParent(TalentNode n)
		{
			if (n == null) return null;
			if (n.Kind == TalentKind.Minor) return n.ClassBonusId(n.Segment, n.Pair);
			if (n.Kind == TalentKind.Major) return n.ClassBonusId(n.Segment, 1);
			if (n.Kind == TalentKind.ClassBonus)
			{
				if (n.Pair == 1) return n.ClassBonusId(n.Segment, 0);
				if (n.Segment > 1) return n.MajorId(n.Segment - 1);
			}
			return null;
		}

		/// <summary>
		/// A side whose ability isn't built yet (the Mage's Seidr for now) can't take points: its talents don't do
		/// anything yet, so points there would be wasted.
		/// </summary>
		public static bool SideLocked(int side)
		{
			ClassDef c = Current;
			if (c == null || c.Abilities == null) return false;
			foreach (AbilityDef a in c.Abilities)
				if (a.Side == side) return !a.Built;
			return false;
		}

		/// <summary>Can one more point go into this talent? If not, why not.</summary>
		public static bool CanSpend(string id, out string why)
		{
			why = null;
			TalentTree tree = Tree;
			TalentNode n = tree?.Get(id);
			if (n == null) { why = "Unknown talent."; return false; }
			if (n.Kind == TalentKind.Root) { why = "Your class gives you this one."; return false; }
			if (SideLocked(n.Side)) { why = $"{tree.SideName(n.Side)} is coming in a later build."; return false; }
			int rank = Rank(id);
			if (rank >= n.MaxRank) { why = "Fully learned."; return false; }
			string parent = ChainParent(n);
			if (parent != null && Rank(parent) <= 0)
			{ why = $"Needs {tree.Get(parent)?.Title ?? "the talent above it"} first."; return false; }
			int need = SidePointsFor(n);
			if (need > 0)
			{
				int have = SpentOnSide(n.Side);
				if (have < need) { why = $"Needs {need} points spent on {tree.SideName(n.Side)} (you have {have})."; return false; }
			}
			if (PointsLeft <= 0) { why = "No talent points left. Train a level at your trainer for more."; return false; }
			return true;
		}

		public static bool Spend(string id)
		{
			if (!CanSpend(id, out _)) return false;
			Dictionary<string, int> d = Talents();
			d.TryGetValue(id, out int r);
			d[id] = r + 1;
			SetTalents(d);
			return true;
		}

		// ---------- planning: points added on the talent screen before they're confirmed ----------

		/// <summary>
		/// Can one more point go into this talent, with the talents in plan (learned + not yet confirmed)? The same rules
		/// as CanSpend, counted from the plan.
		/// </summary>
		public static bool CanAdd(Dictionary<string, int> plan, string id, out string why)
		{
			why = null;
			TalentTree tree = Tree;
			TalentNode n = tree?.Get(id);
			if (n == null || Mine == null) { why = "Unknown talent."; return false; }
			if (n.Kind == TalentKind.Root) { why = "Your class gives you this one."; return false; }
			if (SideLocked(n.Side)) { why = $"{tree.SideName(n.Side)} is coming in a later build."; return false; }
			if (RankIn(plan, id) >= n.MaxRank) { why = "Fully learned."; return false; }
			string parent = ChainParent(n);
			if (parent != null && RankIn(plan, parent) <= 0)
			{ why = $"Needs {tree.Get(parent)?.Title ?? "the talent above it"} first."; return false; }
			int need = SidePointsFor(n);
			if (need > 0)
			{
				int have = SideIn(plan, n.Side);
				if (have < need) { why = $"Needs {need} points spent on {tree.SideName(n.Side)} (you have {have})."; return false; }
			}
			int used = 0;
			foreach (int v in plan.Values) used += v;
			if (used >= TalentPoints(Mine.Level)) { why = "No talent points left. Train a level at your trainer for more."; return false; }
			return true;
		}

		public static int RankIn(Dictionary<string, int> plan, string id)
		{
			TalentNode n = Tree?.Get(id);
			if (n != null && n.Kind == TalentKind.Root) return Mine != null ? 1 : 0;
			return plan != null && plan.TryGetValue(id, out int r) ? r : 0;
		}

		public static int SideIn(Dictionary<string, int> plan, int side)
		{
			TalentTree tree = Tree;
			if (tree == null || plan == null) return 0;
			int sum = 0;
			foreach (KeyValuePair<string, int> kv in plan)
			{
				TalentNode n = tree.Get(kv.Key);
				if (n != null && n.Side == side) sum += kv.Value;
			}
			return sum;
		}

		/// <summary>
		/// The order points can always go in: per side, segment by segment: class bonus a, its minors, class bonus b,
		/// its minors, the major. Every rule only looks at nodes earlier in this order.
		/// </summary>
		private static IEnumerable<TalentNode> ChainOrder(TalentTree tree)
		{
			for (int side = 0; side <= 1; side++)
			for (int seg = 1; seg <= 4; seg++)
			{
				for (int pair = 0; pair <= 1; pair++)
				{
					string cid = ClassBonusOf(tree, side, seg, pair);
					TalentNode c = cid != null ? tree.Get(cid) : null;
					if (c == null) continue;
					yield return c;
					foreach (TalentNode m in tree.Nodes)
						if (m.Kind == TalentKind.Minor && m.Side == side && m.Segment == seg && m.Pair == pair) yield return m;
				}
				foreach (TalentNode m in tree.Nodes)
					if (m.Kind == TalentKind.Major && m.Side == side && m.Segment == seg) yield return m;
			}
		}

		private static string ClassBonusOf(TalentTree tree, int side, int seg, int pair)
		{
			foreach (TalentNode n in tree.Nodes)
				if (n.Kind == TalentKind.ClassBonus && n.Side == side && n.Segment == seg && n.Pair == pair) return n.Id;
			return null;
		}

		/// <summary>
		/// Puts the pending points on top of the learned ones, one at a time in chain order, checking every rule.
		/// Fails (with the reason) if any point can't go in.
		/// </summary>
		public static bool TryPlan(Dictionary<string, int> pending, out Dictionary<string, int> result, out string why)
		{
			why = null;
			result = Talents();
			TalentTree tree = Tree;
			if (tree == null) { why = "No talent tree."; return false; }
			if (pending == null) return true;
			foreach (TalentNode n in ChainOrder(tree))
			{
				if (!pending.TryGetValue(n.Id, out int add) || add <= 0) continue;
				for (int i = 0; i < add; i++)
				{
					if (!CanAdd(result, n.Id, out why)) { why = $"{n.Title}: {why}"; return false; }
					result.TryGetValue(n.Id, out int r);
					result[n.Id] = r + 1;
				}
			}
			return true;
		}

		/// <summary>Learns the pending points for real (the Confirm button on the talent screen).</summary>
		public static bool Commit(Dictionary<string, int> pending, out string why)
		{
			if (!TryPlan(pending, out Dictionary<string, int> result, out why)) return false;
			SetTalents(result);
			return true;
		}

		/// <summary>Refunds every talent point of the current class.</summary>
		public static void Respec() => SetTalents(new Dictionary<string, int>());

		// ---------- bonuses ----------

		/// <summary>The current class's stat bonuses, added to the player's gear totals (PlayerStats).</summary>
		public static void AddStats(Humanoid h, Dictionary<string, float> totals)
		{
			if (h == null || h != Player.m_localPlayer) return;
			ClassDef c = Current;
			if (c == null) return;
			if (c.Stats != null)
				foreach (KeyValuePair<string, float> kv in c.Stats)
				{
					totals.TryGetValue(kv.Key, out float v);
					totals[kv.Key] = v + kv.Value;
				}
			TalentEffects.AddStats(totals); // learned talents
		}

		private static readonly Dictionary<string, Skills.SkillType> SkillNames = new Dictionary<string, Skills.SkillType>(StringComparer.OrdinalIgnoreCase);

		/// <summary>The current class's bonus to a skill (added on top of the real skill, past 100 too).</summary>
		public static float SkillBonus(Player p, Skills.SkillType skill)
		{
			if (p == null || p != Player.m_localPlayer) return 0f;
			ClassDef c = Current;
			if (c == null) return 0f;
			float bonus = TalentEffects.SkillBonus(skill); // learned talents
			if (c.Skills != null)
				foreach (KeyValuePair<string, float> kv in c.Skills)
					if (TryParseSkill(kv.Key, out Skills.SkillType s) && s == skill) bonus += kv.Value;
			return bonus;
		}

		internal static bool TryParseSkill(string name, out Skills.SkillType skill)
		{
			if (SkillNames.TryGetValue(name, out skill)) return true;
			string n = name.Replace(" ", "").Replace("-", "");
			if (n.Equals("Fists", StringComparison.OrdinalIgnoreCase) || n.Equals("Fist", StringComparison.OrdinalIgnoreCase)) n = "Unarmed";
			if (Enum.TryParse(n, true, out skill)) { SkillNames[name] = skill; return true; }
			return false;
		}
	}
}
