using System.Collections.Generic;
using System.Globalization;
using System.Text;
using LegendaryLoot.Data;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// What a class is, in words: its starting bonuses, its class passive (the tree's root), its resource and its two
	/// abilities, plus your specialization and talent bonuses. Shown on the talent screen's Class page, in the trainer's
	/// "Become a ..." tooltip and in the Character Sheet. The resource and ability texts come from classes.yml.
	/// </summary>
	public static class ClassInfo
	{
		private const string Gold = "#FFD040", Muted = "#A8A8A8", Heading = "#FFB21E";

		public static TalentTree TreeOf(ClassDef c) => c == null ? null : DataStore.Talents?.For(c.Id);

		public static TalentNode Root(ClassDef c)
		{
			if (c != null && c.Id == "Hunter" && IsCurrent(c) && LoneWolf.Active) return LoneWolf.Node();
			TalentTree tree = TreeOf(c);
			if (tree == null) return null;
			foreach (TalentNode n in tree.Nodes)
				if (n.Kind == TalentKind.Root) return n;
			return null;
		}

		private static bool IsCurrent(ClassDef c) => c != null && ClassSystem.Current != null && ClassSystem.Current.Id == c.Id;

		/// <summary>The side you're specialized in: the side your ability comes from (-1: none yet).</summary>
		public static int SpecSide(ClassDef c) => IsCurrent(c) ? ClassAbility.AbilitySide() : -1;

		/// <summary>Your specialization, in words.</summary>
		public static string Specialization(ClassDef c)
		{
			TalentTree tree = TreeOf(c);
			int side = SpecSide(c);
			if (tree == null) return "-";
			if (side >= 0) return tree.SideName(side);
			return $"None yet <color={Muted}>(take the first major of {tree.SideName(0)} or {tree.SideName(1)})</color>";
		}

		private static string Key() =>
			ZInput.IsGamepadActive() ? "RT" : (Plugin.ClassAbilityKey != null ? Plugin.ClassAbilityKey.Value.MainKey.ToString() : "Z");

		/// <summary>The full Class page for the talent screen.</summary>
		public static string Overview(ClassDef c)
		{
			var sb = new StringBuilder();
			TalentTree tree = TreeOf(c);
			bool mine = IsCurrent(c);
			sb.Append($"<size=130%><color={Heading}>{c.Name}</color></size>   <color={Muted}>{c.Description}</color>\n");
			if (mine)
			{
				ClassSystem.Progress pr = ClassSystem.Mine;
				sb.Append($"Level {pr?.Level ?? 1}.   Specialization: <color={Gold}>{Specialization(c)}</color>\n");
			}

			sb.Append($"\n<color={Heading}>Starting bonuses</color>   <color={Muted}>(always on while you're a {c.Name})</color>\n");
			sb.Append(TrainerShop.Bonuses(c).Replace("\n", "     ")).Append('\n');

			TalentNode root = Root(c);
			if (root != null) sb.Append($"\n<color={Heading}>Class passive: {root.Title}</color>\n{root.Text(1)}\n");

			ResourceDef r = c.Resource;
			if (r != null && !string.IsNullOrEmpty(r.Name))
			{
				string range = c.Id == "Rogue" ? $"the circles above your XP bar, up to {ClassAbility.ComboMax}" : "the bar above your XP bar, 0 to 100";
				sb.Append($"\n<color={Heading}>{r.Name}</color>   <color={Muted}>({range})</color>\n");
				if (!string.IsNullOrEmpty(r.Fills)) sb.Append($"Fills from: {r.Fills}\n");
				if (!string.IsNullOrEmpty(r.Empties)) sb.Append($"{r.Empties}\n");
				sb.Append($"When it's full, press <color={Gold}>{Key()}</color> to use your class ability.\n");
			}

			if (c.Abilities != null && c.Abilities.Count > 0)
			{
				int side = SpecSide(c);
				sb.Append($"\n<color={Heading}>Class abilities</color>   <color={Muted}>(one per side of the tree)</color>\n");
				foreach (AbilityDef a in c.Abilities)
				{
					string sideName = tree != null ? tree.SideName(a.Side) : (a.Side == 0 ? "Side A" : "Side B");
					string yours = mine && side == a.Side ? $"  <color={Gold}>(yours)</color>" : "";
					string later = a.Built ? "" : $"  <color=#808080>(coming in a later build)</color>";
					sb.Append($"<color={Gold}>{a.Name}</color> <color={Muted}>({sideName})</color>{yours}{later}: {a.Text}\n");
				}
				sb.Append($"<color={Muted}>You get the ability of the side whose first major talent you take. With both, the side you've spent more points on (a tie goes to {(tree != null ? tree.SideName(0) : "side A")}).</color>\n");
			}
			return sb.ToString().TrimEnd('\n');
		}

		/// <summary>A shorter version for the trainer's "Become a ..." tooltip.</summary>
		public static string ForTrainer(ClassDef c)
		{
			var sb = new StringBuilder();
			TalentTree tree = TreeOf(c);
			TalentNode root = Root(c);
			if (root != null) sb.Append($"<color={Heading}>{root.Title}</color>: {root.Text(1)}\n");
			ResourceDef r = c.Resource;
			if (r != null && !string.IsNullOrEmpty(r.Name))
				sb.Append($"\n<color={Heading}>{r.Name}</color> fills from {Lower(r.Fills)} When it's full, it powers your class ability:\n");
			if (c.Abilities != null)
				foreach (AbilityDef a in c.Abilities)
				{
					string sideName = tree != null ? tree.SideName(a.Side) : "";
					sb.Append($"- <color={Gold}>{a.Name}</color> ({sideName}): {a.Text}{(a.Built ? "" : " <color=#808080>(later build)</color>")}\n");
				}
			return sb.ToString().TrimEnd('\n');
		}

		private static string Lower(string s) => string.IsNullOrEmpty(s) ? "" : char.ToLowerInvariant(s[0]) + s.Substring(1);

		// ---------- your talents, for the Character Sheet ----------

		/// <summary>Your learned class bonuses, majors and class passive, by name ("Name: what it does").</summary>
		public static List<KeyValuePair<string, string>> NamedTalents()
		{
			var list = new List<KeyValuePair<string, string>>();
			TalentTree tree = ClassSystem.Tree;
			if (tree == null) return list;
			Dictionary<string, int> ranks = ClassSystem.Talents();
			foreach (TalentNode n in tree.Nodes)
			{
				if (n.Kind == TalentKind.Minor || n.Kind == TalentKind.Root) continue;
				if (!ranks.TryGetValue(n.Id, out int r) || r <= 0) continue;
				string where = n.Side >= 0 ? $" <color={Muted}>({tree.SideName(n.Side)})</color>" : "";
				list.Add(new KeyValuePair<string, string>(n.Title + where, n.Text(r) + (n.Active ? "" : $" <color=#808080>(not active yet)</color>")));
			}
			return list;
		}

		/// <summary>Your minor talents, added up ("+10 Bows", "+15% pet health").</summary>
		public static List<string> MinorTotals()
		{
			var skills = new Dictionary<string, float>();
			var stats = new Dictionary<string, float>();
			var order = new List<string>();
			TalentTree tree = ClassSystem.Tree;
			if (tree == null) return new List<string>();
			Dictionary<string, int> ranks = ClassSystem.Talents();
			foreach (TalentNode n in tree.Nodes)
			{
				if (n.Kind != TalentKind.Minor || !ranks.TryGetValue(n.Id, out int r) || r <= 0) continue;
				if (n.Skills != null)
					foreach (KeyValuePair<string, List<float>> kv in n.Skills)
					{
						if (!skills.ContainsKey(kv.Key)) { skills[kv.Key] = 0f; order.Add("s:" + kv.Key); }
						skills[kv.Key] += TalentNode.At(kv.Value, r);
					}
				if (n.Stats != null)
					foreach (KeyValuePair<string, List<float>> kv in n.Stats)
					{
						if (!stats.ContainsKey(kv.Key)) { stats[kv.Key] = 0f; order.Add("t:" + kv.Key); }
						stats[kv.Key] += TalentNode.At(kv.Value, r);
					}
			}
			var lines = new List<string>();
			foreach (string k in order)
			{
				string id = k.Substring(2);
				if (k[0] == 's') lines.Add($"+{Num(skills[id])} {SkillName(id)}");
				else lines.Add(StatText(id, stats[id]));
			}
			return lines;
		}

		private static string Num(float v) => v.ToString("0.#", CultureInfo.InvariantCulture);

		private static string SkillName(string id)
		{
			switch (id)
			{
				case "Knives": return "Knives (and Dual Knives)";
				case "Axes": return "Axes (and Dual Axes)";
				case "Unarmed": return "Fists";
				default: return TrainerShop.Pretty(id);
			}
		}

		private static string StatText(string id, float v)
		{
			switch (id)
			{
				case "IncreaseHealth": return $"+{Num(v)} health";
				case "IncreaseStamina": return $"+{Num(v)} stamina";
				case "ForagerYield": return $"+{Num(v)}% from berries, mushrooms and thistle (Forager)";
				case "IncreaseEitr": return $"+{Num(v)} Eitr";
				case "PetHealth": return $"+{Num(v)}% pet health";
				case "PetDamage": return $"+{Num(v)}% pet damage";
				case "RangedDamage": return $"+{Num(v)}% ranged damage";
				case "SpearDamage": return $"+{Num(v)}% spear damage";
				case "PierceDamage": return $"+{Num(v)}% pierce damage";
				case "MeleeDamage": return $"+{Num(v)}% melee damage";
				case "MeleeStaminaUse": return $"-{Num(v)}% stamina for melee attacks";
				case "CritDamage": return $"+{Num(v)}% critical strike damage";
				case "TalentArmor": return $"+{Num(v)} armor";
				case "ArmorPercent": return $"+{Num(v)}% armor";
				case "HealthPercent": return $"+{Num(v)}% maximum health";
				case "TalentBlockPower": return $"+{Num(v)}% block power";
				case "CritChance": return $"+{Num(v)}% critical strike chance";
				case "StaminaPercent": return $"+{Num(v)}% maximum stamina";
				case "ModifyStaminaRegen": return $"+{Num(v)}% stamina regeneration";
				case "ModifyEitrRegen": return $"+{Num(v)}% Eitr regeneration";
				case "ModifySprintStaminaUse": return $"-{Num(v)}% stamina while running";
				case "ModifyMovementSpeed": return $"+{Num(v)}% movement speed";
				default: return $"+{Num(v)} {TrainerShop.Pretty(id)}";
			}
		}
	}
}
