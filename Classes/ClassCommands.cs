using System.Text;
using HarmonyLib;
using LegendaryLoot.Data;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// Test commands for the class system (console, devcommands not needed):
	///   lla-class [class|none]  - show your class, or switch to one
	///   lla-xp &lt;amount&gt;          - add XP to your class
	///   lla-train               - train the next level if its XP is banked (free; trainers come later)
	///   lla-level &lt;level&gt;        - set your class's level
	/// </summary>
	[HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
	public static class ClassCommands
	{
		private static void Postfix()
		{
			new Terminal.ConsoleCommand("lla-class", "[class|none] - Legendary Loot: show your class, or switch class", args =>
			{
				Terminal t = args.Context;
				if (!Check(t)) return;
				if (args.Args.Length < 2) { t.AddString(Info()); return; }
				string id = args.Args[1];
				if (!ClassSystem.SetClass(id))
				{
					t.AddString($"No class '{id}'. Classes: {Names()}, or none.");
					return;
				}
				t.AddString(ClassSystem.Current == null ? "No class." : Info());
			});

			new Terminal.ConsoleCommand("lla-items", "<text> - Legendary Loot: list item prefab names containing the text", args =>
			{
				Terminal t = args.Context;
				if (ObjectDB.instance == null || args.Args.Length < 2) { t.AddString("Usage: lla-items <part of a name>, e.g. lla-items flametal"); return; }
				string q = args.Args[1].ToLowerInvariant();
				var found = new System.Collections.Generic.List<string>();
				foreach (UnityEngine.GameObject i in ObjectDB.instance.m_items)
				{
					if (i == null) continue;
					ItemDrop d = i.GetComponent<ItemDrop>();
					string shown = d != null ? Localization.instance.Localize(d.m_itemData.m_shared.m_name) : "";
					if (i.name.ToLowerInvariant().Contains(q) || shown.ToLowerInvariant().Contains(q)) found.Add($"{i.name} ({shown})");
				}
				found.Sort();
				t.AddString(found.Count == 0 ? "None." : string.Join("\n", found));
			});

			new Terminal.ConsoleCommand("lla-pool", "<text> - Legendary Loot: which biome's drops each matching weapon or armor is in, and why", args =>
			{
				Terminal t = args.Context;
				if (ObjectDB.instance == null || args.Args.Length < 2) { t.AddString("Usage: lla-pool <part of a name>, e.g. lla-pool T9_"); return; }
				foreach (string line in Loot.ItemPool.Explain(args.Args[1])) t.AddString(line);
			});

			new Terminal.ConsoleCommand("lla-summons", "- Legendary Loot: your summons, their health and damage", args =>
			{
				foreach (string line in SeidrEffects.Report()) args.Context.AddString(line);
			});

			new Terminal.ConsoleCommand("lla-speed", "- Legendary Loot: log your attack speed while you swing (run again to stop)", args =>
			{
				Terminal t = args.Context;
				Powers.AttackSpeed.Trace = !Powers.AttackSpeed.Trace;
				if (Powers.AttackSpeed.Trace && Player.m_localPlayer != null)
				{
					foreach (string line in Powers.AttackSpeed.Breakdown(Player.m_localPlayer)) t.AddString(line);
					t.AddString("Logging every swing-speed change to LogOutput.log. Swing, then run lla-speed again to stop.");
				}
				else t.AddString("lla-speed logging off.");
			});

			new Terminal.ConsoleCommand("lla-xp", "<amount> - Legendary Loot: add class XP", args =>
			{
				Terminal t = args.Context;
				if (!Check(t) || !HaveClass(t)) return;
				if (args.Args.Length < 2 || !float.TryParse(args.Args[1], out float xp)) { t.AddString("Usage: lla-xp <amount>"); return; }
				ClassSystem.AddXp(xp);
				t.AddString(Info());
			});

			new Terminal.ConsoleCommand("lla-train", "- Legendary Loot: train your next class level (free, for testing)", args =>
			{
				Terminal t = args.Context;
				if (!Check(t) || !HaveClass(t)) return;
				if (!ClassSystem.Train()) t.AddString("Not enough XP banked for the next level yet.");
				t.AddString(Info());
			});

			new Terminal.ConsoleCommand("lla-level", "<level> - Legendary Loot: set your class level", args =>
			{
				Terminal t = args.Context;
				if (!Check(t) || !HaveClass(t)) return;
				if (args.Args.Length < 2 || !int.TryParse(args.Args[1], out int level)) { t.AddString("Usage: lla-level <level>"); return; }
				ClassSystem.SetLevel(level);
				t.AddString(Info());
			});
		}

		private static bool Check(Terminal t)
		{
			if (Player.m_localPlayer == null) { t.AddString("Load into a world first."); return false; }
			if (!ClassSystem.Enabled) { t.AddString("The class system is off. Turn on 6 - Classes / Enabled in the configuration manager."); return false; }
			return true;
		}

		private static bool HaveClass(Terminal t)
		{
			if (ClassSystem.Current != null) return true;
			t.AddString($"Pick a class first: lla-class <{Names()}>");
			return false;
		}

		private static string Names()
		{
			var sb = new StringBuilder();
			foreach (ClassDef c in DataStore.Classes.Classes)
			{
				if (sb.Length > 0) sb.Append(", ");
				sb.Append(c.Id);
			}
			return sb.ToString();
		}

		private static string Info()
		{
			ClassDef c = ClassSystem.Current;
			if (c == null) return $"No class. Pick one: lla-class <{Names()}>";
			ClassSystem.Progress pr = ClassSystem.Mine;
			float need = ClassSystem.XpToNext(pr.Level);
			return $"{c.Name}, level {pr.Level}: {pr.Xp:0} / {need:0} XP" +
			       (ClassSystem.ReadyToTrain ? " (ready to train)" : "") +
			       $", {ClassSystem.TalentPoints(pr.Level)} talent points.";
		}
	}
}
