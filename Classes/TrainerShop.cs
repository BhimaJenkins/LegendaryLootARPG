using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using LegendaryLoot.Data;
using UnityEngine;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// What a class trainer offers, in the vanilla trade window (so it works with a controller):
	///  - Become a [class]: free. Your other classes keep their levels but stop counting.
	///  - Train level N: the level's gold (classes.yml trainCost x the Training cost multiplier), once its XP is banked.
	/// The Sell gear button works like at every other vendor.
	/// </summary>
	public static class TrainerShop
	{
		private enum Action { Become, Train, Talents, Respec, Pet, Stable }

		private static readonly Dictionary<Trader.TradeItem, Action> Actions = new Dictionary<Trader.TradeItem, Action>();
		private static readonly Dictionary<Trader.TradeItem, string> ClassFor = new Dictionary<Trader.TradeItem, string>();
		private static readonly Dictionary<Trader.TradeItem, PetDef> PetFor = new Dictionary<Trader.TradeItem, PetDef>();
		private static readonly Dictionary<Trader.TradeItem, int> PetSlot = new Dictionary<Trader.TradeItem, int>(); // 1 = second pet

		public static int RespecPrice() =>
			Mathf.Max(0, Mathf.RoundToInt(ClassSystem.TrainCost(ClassSystem.Mine?.Level ?? 1) * (Plugin.RespecCostMultiplier?.Value ?? 1f)));

		public static int TrainPrice(int level) =>
			Mathf.Max(0, Mathf.RoundToInt(ClassSystem.TrainCost(level) * (Plugin.TrainingCostMultiplier?.Value ?? 1f)));

		[HarmonyPatch(typeof(Trader), nameof(Trader.GetAvailableItems))]
		private static class Patch_Items
		{
			[HarmonyPriority(Priority.Last)]
			private static void Postfix(Trader __instance, ref List<Trader.TradeItem> __result)
			{
				TrainerNpc v = TrainerNpc.Of(__instance);
				if (v == null) return;
				__result = Entries(v);
			}
		}

		private static List<Trader.TradeItem> _entries;
		private static string _builtKey;

		/// <summary>
		/// The same list (same entries) until something changes: the trade window finds the selected entry in this
		/// list, so a fresh list every call loses the selection (the controller couldn't get past the second row).
		/// </summary>
		private static List<Trader.TradeItem> Entries(TrainerNpc v)
		{
			ClassSystem.Progress mine = ClassSystem.Mine;
			string key = $"{v.GetInstanceID()}|{ClassSystem.Current?.Id}|{mine?.Level}|{(int)(mine?.Xp ?? 0f)}|{ClassSystem.ReadyToTrain}|{TrainPrice(mine?.Level ?? 1)}|{mine?.Talents}|{RespecPrice()}|{DataStore.Classes.GetHashCode()}|{HunterPet.Chosen()?.Prefab}|{HunterPet.SecondUnlocked}|{HunterPet.Chosen(1)?.Prefab}|{HunterPet.Tier()}|{Plugin.CustomPets?.Value}|{HunterPet.CanStable}|{HunterPet.Stabled}";
			if (_entries != null && key == _builtKey) return _entries;
			_builtKey = key;
			_entries = Build(v);
			return _entries;
		}

		private static List<Trader.TradeItem> Build(TrainerNpc v)
		{
			Actions.Clear();
			ClassFor.Clear();
			PetFor.Clear();
			PetSlot.Clear();
			var list = new List<Trader.TradeItem>();
			ClassDef c = v.Class;
			if (c == null || !ClassSystem.Enabled || Player.m_localPlayer == null) return list;
			Sprite icon = v.GetComponentInParent<Piece>()?.m_icon;
			ClassDef current = ClassSystem.Current;

			// This trainer's own class first: train it if it's yours, else become it.
			if (current != null && current.Id == c.Id)
			{
				AddTrain(list, c, icon);
				int left = ClassSystem.PointsLeft, spent = ClassSystem.SpentPoints();
				Add(list, Action.Talents, $"Talent tree ({left} to spend)", icon, 0,
					$"Open your {c.Name} talent tree.\n\n<color=#A8A8A8>You can also open it anywhere with {Plugin.TalentKey.Value} (or {Plugin.TalentPadButton.Value} on a controller with the inventory open).</color>", c.Id);
				if (spent > 0)
					Add(list, Action.Respec, "Reset talents", icon, RespecPrice(), $"Refunds all {spent} of your {c.Name} talent points so you can spend them again.", c.Id);
				if (c.Id == "Hunter")
				{
					if (HunterPet.CanStable)
					{
						if (HunterPet.Stabled)
							Add(list, Action.Stable, "Call your pets back", HunterPet.ItemIcon(HunterPet.Trophy(HunterPet.Chosen()?.Prefab ?? "")) ?? icon, 0,
								"Take your pets out of the stable: they fight beside you again, and Lone Wolf ends (Hunter's Bond returns).", c.Id);
						else
							Add(list, Action.Stable, "Stable your pets (Lone Wolf)", icon, 0,
								"Leave your pets here and hunt alone. Lone Wolf replaces Hunter's Bond:\n\n" + LoneWolf.Text().Replace("Pets stabled. ", "") +
								"\n\n<color=#A8A8A8>Marksman only. Switch back any time here, for free.</color>", c.Id);
					}
					if (!HunterPet.Stabled)
					{
						AddPets(list, icon, 0);
						if (HunterPet.SecondUnlocked) AddPets(list, icon, 1); // Two of a Kind
					}
				}
			}
			else AddBecome(list, c, current, icon);
			// Then every other class: you switch class at your trainer (and can then build that class's trainer).
			foreach (ClassDef other in DataStore.Classes.Classes)
				if (other.Id != c.Id && (current == null || other.Id != current.Id))
					AddBecome(list, other, current, Trainers.IconOf(other) ?? icon);
			return list;
		}

		/// <summary>Hunter's Bond: every pet, the unlocked ones to choose from, the rest greyed out with their boss.</summary>
		private static void AddPets(List<Trader.TradeItem> list, Sprite fallback, int slot)
		{
			PetDef chosen = HunterPet.Chosen(slot);
			string label = slot == 0 ? "Pet" : "Second pet", which = slot == 0 ? "your pet" : "your second pet";
			int tier = HunterPet.Tier();
			List<PetTier> tiers = DataStore.Classes.Pets.Tiers;
			foreach (PetDef d in HunterPet.AllPets())
			{
				bool unlocked = d.Unlock <= tier;
				bool mine = chosen != null && chosen.Prefab == d.Prefab;
				string name = mine ? $"{label}: {d.Name} ({which})" : $"{label}: {d.Name}";
				string tip = unlocked
					? $"{(mine ? $"{char.ToUpper(which[0])}{which.Substring(1)}." : $"Make the {d.Name} {which}.")}\n\n{HunterPet.MaxHealthFor(d, false):0} health, about {HunterPet.DamageFor(d):0} damage per hit" +
					  (string.IsNullOrEmpty(d.Style) ? "" : $" ({d.Style})") + ".\n\n<color=#A8A8A8>Every pet grows stronger with each boss you beat.</color>"
					: $"Unlocked by beating {(d.Unlock < tiers.Count ? tiers[d.Unlock].Boss : "a later boss")}.";
				Trader.TradeItem ti = Add(list, Action.Pet, name, HunterPet.ItemIcon(HunterPet.Trophy(d.Prefab)) ?? fallback, 0, tip, "Hunter");
				PetFor[ti] = d;
				PetSlot[ti] = slot;
			}
		}

		private static void AddBecome(List<Trader.TradeItem> list, ClassDef c, ClassDef current, Sprite icon)
		{
			ClassSystem.Progress pr = ClassSystem.For(c.Id);
			var tip = new StringBuilder();
			if (!string.IsNullOrEmpty(c.Description)) tip.Append(c.Description).Append("\n\n");
			tip.Append(Bonuses(c));
			string more = ClassInfo.ForTrainer(c);
			if (!string.IsNullOrEmpty(more)) tip.Append("\n\n").Append(more);
			if (pr != null) tip.Append($"\n\nYour {c.Name} is level {pr.Level}.");
			if (current != null)
			{
				ClassSystem.Progress mine = ClassSystem.Mine;
				tip.Append($"\n\n<color=#A8A8A8>Your {current.Name} (level {mine?.Level ?? 1}) keeps its level and XP, but its bonuses stop until you switch back.</color>");
			}
			tip.Append($"\n\n<color=#A8A8A8>You'll be able to build the {c.Name} Trainer.</color>");
			Add(list, Action.Become, $"Become a {c.Name}", icon, 0, tip.ToString(), c.Id);
		}

		private static void AddTrain(List<Trader.TradeItem> list, ClassDef c, Sprite icon)
		{
			ClassSystem.Progress pr = ClassSystem.Mine;
			if (pr.Level >= ClassSystem.MaxLevel)
			{
				Add(list, Action.Train, $"{c.Name} level {pr.Level} (max)", icon, 0, "You've reached the highest level.", c.Id);
				return;
			}
			float need = ClassSystem.XpToNext(pr.Level);
			string tip = ClassSystem.ReadyToTrain
				? $"Train {c.Name} level {pr.Level + 1}.\n\nYou'll have {ClassSystem.TalentPoints(pr.Level + 1)} talent points in all."
				: $"Needs {need:N0} XP banked: you have {pr.Xp:N0}.\n\n<color=#A8A8A8>Kills, quests and world events give XP.</color>";
			Add(list, Action.Train, $"Train level {pr.Level + 1}", icon, TrainPrice(pr.Level), tip, c.Id);
		}

		internal static string Bonuses(ClassDef c)
		{
			var sb = new StringBuilder();
			foreach (KeyValuePair<string, float> kv in c.Skills)
				sb.Append($"+{kv.Value:0} {Pretty(kv.Key)}\n");
			foreach (KeyValuePair<string, float> kv in c.Stats)
				sb.Append(StatText(kv.Key, kv.Value)).Append('\n');
			return sb.ToString().TrimEnd('\n');
		}

		private static string StatText(string id, float v)
		{
			switch (id)
			{
				case "IncreaseHealth": return $"+{v:0} Health";
				case "IncreaseStamina": return $"+{v:0} Stamina";
				case "IncreaseEitr": return $"+{v:0} Eitr";
				case "ModifyEitrRegen": return $"+{v:0}% Eitr regeneration";
				case "ModifyMovementSpeed": return $"+{v:0}% movement speed";
				default: return $"+{v:0} {Pretty(id)}";
			}
		}

		internal static string Pretty(string s)
		{
			var sb = new StringBuilder();
			for (int i = 0; i < s.Length; i++)
			{
				if (i > 0 && char.IsUpper(s[i]) && !char.IsUpper(s[i - 1])) sb.Append(' ');
				sb.Append(s[i]);
			}
			return sb.ToString();
		}

		private static Trader.TradeItem Add(List<Trader.TradeItem> list, Action a, string name, Sprite icon, int price, string tooltip, string classId)
		{
			var ti = new Trader.TradeItem
			{
				m_requiredGlobalKey = "", m_buyKey = "", m_incrementKey = "",   // no nulls: other mods' item managers "repair" (and log) them
				m_prefab = null,
				m_stack = 1,
				m_price = price,
				m_name = name,
				m_icon = icon,
				m_tooltip = tooltip,
				m_buyPlayerEffects = new EffectList(),
			};
			Actions[ti] = a;
			ClassFor[ti] = classId;
			list.Add(ti);
			return ti;
		}

		/// <summary>Train greys out until the level's XP is banked (or at the max level).</summary>
		[HarmonyPatch(typeof(StoreGui), nameof(StoreGui.CanAfford))]
		private static class Patch_CanAfford
		{
			private static void Postfix(Trader.TradeItem item, ref bool __result)
			{
				if (__result && item != null && Actions.TryGetValue(item, out Action a) && a == Action.Train && !ClassSystem.ReadyToTrain)
					__result = false;
				if (__result && item != null && PetFor.TryGetValue(item, out PetDef d) && d.Unlock > HunterPet.Tier())
					__result = false; // not unlocked yet
			}
		}

		[HarmonyPatch(typeof(StoreGui), nameof(StoreGui.BuySelectedItem))]
		private static class Patch_Buy
		{
			[HarmonyPriority(Priority.First)]
			private static bool Prefix(StoreGui __instance)
			{
				Trader.TradeItem ti = __instance.m_selectedItem;
				if (ti == null || !Actions.TryGetValue(ti, out Action a)) return true;
				TrainerNpc v = TrainerNpc.Of(__instance.m_trader);
				Player p = Player.m_localPlayer;
				if (v == null || p == null) return false;
				if (a == Action.Become) Become(v, p, ClassFor.TryGetValue(ti, out string id) ? id : v.ClassId);
				else if (a == Action.Train) Train(__instance, p);
				else if (a == Action.Talents) { TalentScreen.Open(); return false; }
				else if (a == Action.Stable)
				{
					bool on = !HunterPet.Stabled;
					HunterPet.SetStabled(on);
					p.Message(MessageHud.MessageType.Center, on ? "Your pets wait in the stable. You hunt alone: Lone Wolf." : "Your pets are back at your side.");
				}
				else if (a == Action.Pet) ChoosePet(p, PetFor.TryGetValue(ti, out PetDef d) ? d : null, PetSlot.TryGetValue(ti, out int slot) ? slot : 0);
				else Respec(__instance, p);
				__instance.FillList();
				return false;
			}
		}

		private static void Become(TrainerNpc v, Player p, string classId)
		{
			ClassDef c = DataStore.Classes.Find(classId);
			if (c == null || !ClassSystem.SetClass(c.Id)) return;
			ClassSystem.Progress pr = ClassSystem.Mine;
			p.Message(MessageHud.MessageType.Center, $"You are now a {c.Name} (level {pr.Level}).");
			p.UpdateAvailablePiecesList(); // its trainer can now be built
			v.GetComponent<Trader>()?.Say($"Welcome, {c.Name}.", "");
		}

		private static void ChoosePet(Player p, PetDef d, int slot)
		{
			if (d == null) return;
			if (d.Unlock > HunterPet.Tier()) { p.Message(MessageHud.MessageType.Center, "Not unlocked yet."); return; }
			HunterPet.Choose(d, slot);
			p.Message(MessageHud.MessageType.Center, $"Your {(slot == 0 ? "pet" : "second pet")} is now a {d.Name}.");
		}

		private static void Respec(StoreGui store, Player p)
		{
			int price = RespecPrice();
			Inventory inv = p.GetInventory();
			string coinName = store.m_coinPrefab.m_itemData.m_shared.m_name;
			if (inv.CountItems(coinName) < price) { p.Message(MessageHud.MessageType.Center, "Not enough coins."); return; }
			if (price > 0) inv.RemoveItem(coinName, price);
			int points = ClassSystem.SpentPoints();
			ClassSystem.Respec();
			p.Message(MessageHud.MessageType.Center, $"{points} talent points refunded.");
			store.m_buyEffects.Create(store.transform.position, Quaternion.identity);
		}

		private static void Train(StoreGui store, Player p)
		{
			ClassSystem.Progress pr = ClassSystem.Mine;
			if (pr == null) return;
			if (pr.Level >= ClassSystem.MaxLevel) { p.Message(MessageHud.MessageType.Center, "You're at the highest level."); return; }
			if (!ClassSystem.ReadyToTrain)
			{
				p.Message(MessageHud.MessageType.Center, $"You need {ClassSystem.XpToNext(pr.Level):N0} XP to train the next level.");
				return;
			}
			int price = TrainPrice(pr.Level);
			Inventory inv = p.GetInventory();
			string coinName = store.m_coinPrefab.m_itemData.m_shared.m_name;
			if (inv.CountItems(coinName) < price)
			{
				p.Message(MessageHud.MessageType.Center, "Not enough coins.");
				return;
			}
			if (price > 0) inv.RemoveItem(coinName, price);
			ClassSystem.Train();
			store.m_buyEffects.Create(store.transform.position, Quaternion.identity);
		}
	}
}
