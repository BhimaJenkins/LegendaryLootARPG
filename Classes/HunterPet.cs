using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using LegendaryLoot.Data;
using LegendaryLoot.Effects;
using LegendaryLoot.Powers;
using UnityEngine;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// Hunter's Bond: a Hunter always has a pet beside them (and a second one with Two of a Kind).
	///  - Chosen at the Hunter trainer from the pets unlocked so far (one more per boss beaten; classes.yml pets).
	///  - Its health and damage per hit come from the tier (bosses beaten) times the pet's own multipliers, the talents
	///    (PetHealth / PetDamage %, Alpha) and the Pet health / armor / damage settings. Its attacks are scaled so their
	///    average hit matches, whatever the creature's vanilla numbers.
	///  - It belongs to this session: it isn't saved in the world, and spawns again next to you when you log in.
	///  - If it dies it comes back after 10 minutes (5 with Alpha's Call). If you get far from it, it comes to you.
	///  - Hunger: a pet is happy for 30 minutes after it spawns or eats; then it's hungry and has half its health until
	///    you give it any food (use the food on it). A status icon and a message tell you. Each pet has its own timer.
	/// Survivalist talents (stat keys from talents.yml):
	///   PetQuickReturn   comes back in half the time          PetAssist      attacks what you attack (Alpha's Call)
	///   PetAlpha         +50% health, 30% of its hits stagger  FeralInstinct  % movement speed with a pet within 15 m
	///   PackTactics %    you and your pets on the same enemy   PetRegen %     pet heals this much a second out of combat
	///   PetSecond        a second pet (Two of a Kind)
	/// Call of the Wild (the Tamer ability) summons spirit wolves for a while: SummonSpirits.
	/// The pets are spawned and run by the hunter's own game (it owns them), so all of this is local.
	/// </summary>
	public static class HunterPet
	{
		private const string OwnerKey = "LLA_petOwner";       // on the pet: the owner's player ID
		private const string SlotKey = "LLA_petSlot";         // on the pet: 0 first pet, 1 second, -1 a spirit wolf
		private const string ChoiceKey = "LLA.pet.choice";      // on the player (+ "2" for the second pet): the chosen prefab
		private const string RespawnKey = "LLA.pet.respawnAt";  // on the player (+ "2"): world time the pet may come back
		private const string HappyKey = "LLA.pet.happyUntil";   // on the player (+ "2"): world time it gets hungry

		public const float AlphaHealth = 50f, AlphaStaggerChance = 30f, FeralRange = 15f, PackWindow = 5f;
		public const float CallDamage = 50f, CallSeconds = 15f;

		/// <summary>One pet slot: the first pet, or the second (Two of a Kind).</summary>
		private class Slot
		{
			public int Index;
			public Character Pet;
			public float NextMove;
			public float CarryHealth;
			public float NextGuard;
			public float CalmUntil;
			public PetDef Def;
			public float AvgHit = -1f;
			public bool HungryShown;
			public float LastHurt = -100f;
			public string Suffix => Index == 0 ? "" : "2";
		}

		private static readonly Slot[] Slots = { new Slot { Index = 0 }, new Slot { Index = 1 } };
		private static float _nextTick;

		/// <summary>The first pet, alive, or null.</summary>
		public static Character Pet => Alive(Slots[0].Pet);

		/// <summary>Every pet of yours that's alive (not the spirit wolves).</summary>
		public static IEnumerable<Character> Pets()
		{
			foreach (Slot s in Slots)
				if (Alive(s.Pet) != null) yield return s.Pet;
		}

		private static Character Alive(Character c) => c != null && !c.IsDead() ? c : null;

		private static Slot SlotOf(Character c)
		{
			if (c == null) return null;
			foreach (Slot s in Slots)
				if (s.Pet == c) return s;
			return null;
		}

		/// <summary>True for anyone's Hunter pet or spirit wolf (it carries an owner on it).</summary>
		public static bool IsAnyPet(Character c) =>
			c != null && !c.IsPlayer() && c.m_nview != null && c.m_nview.IsValid() && c.m_nview.GetZDO().GetLong(OwnerKey) != 0L;

		/// <summary>True for your pets and your spirit wolves.</summary>
		public static bool IsMine(Character c) => c != null && (SlotOf(c) != null || Spirits.Exists(w => w.C == c));

		private static PetFile Data => DataStore.Classes.Pets ?? new PetFile();
		private static double Now => ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : 0d;

		/// <summary>True when the local player is a Hunter with the class system on.</summary>
		private static bool IsHunter() => ClassSystem.Enabled && ClassSystem.Current != null && ClassSystem.Current.Id == "Hunter";

		private const string StableKey = "LLA.pet.stabled";     // on the player: pets stabled (Lone Wolf)

		/// <summary>A Marksman Hunter may stable their pets at the trainer (Lone Wolf).</summary>
		public static bool CanStable => IsHunter() && ClassAbility.AbilitySide() == 0;

		/// <summary>Pets stabled: no pets, Lone Wolf instead of Hunter's Bond. Only while specialized in Marksman.</summary>
		public static bool Stabled
		{
			get
			{
				Player p = Player.m_localPlayer;
				return CanStable && p != null && p.m_customData.ContainsKey(StableKey);
			}
		}

		public static void SetStabled(bool on)
		{
			Player p = Player.m_localPlayer;
			if (p == null) return;
			if (on) p.m_customData[StableKey] = "1";
			else p.m_customData.Remove(StableKey);
		}

		/// <summary>Two of a Kind: the second pet slot is open.</summary>
		public static bool SecondUnlocked => IsHunter() && Stat("PetSecond") > 0f;

		// ---------- pets and tiers ----------

		/// <summary>Bosses beaten, as a tier index (0 = none yet).</summary>
		public static int Tier()
		{
			Player p = Player.m_localPlayer;
			int tier = 0;
			List<PetTier> tiers = Data.Tiers;
			for (int i = 1; i < tiers.Count; i++)
			{
				string k = tiers[i].Key;
				if (string.IsNullOrEmpty(k)) continue;
				bool done = (ZoneSystem.instance != null && ZoneSystem.instance.GetGlobalKey(k)) || (p != null && p.HaveUniqueKey(k));
				if (done) tier = i;
			}
			return tier;
		}

		/// <summary>Every pet (built-in and from the Custom pets setting) whose prefab exists.</summary>
		public static List<PetDef> AllPets()
		{
			var list = new List<PetDef>();
			foreach (PetDef d in Data.Pets)
				if (ZNetScene.instance == null || ZNetScene.instance.GetPrefab(d.Prefab) != null) list.Add(d);
			foreach (PetDef d in CustomPets())
				if (ZNetScene.instance == null || ZNetScene.instance.GetPrefab(d.Prefab) != null) list.Add(d);
			return list;
		}

		public static List<PetDef> Unlocked()
		{
			int tier = Tier();
			var list = new List<PetDef>();
			foreach (PetDef d in AllPets())
				if (d.Unlock <= tier) list.Add(d);
			return list;
		}

		private static string _customText;
		private static List<PetDef> _custom = new List<PetDef>();

		/// <summary>Custom pets setting: Prefab:Size:Style:Unlocked by, comma-separated.</summary>
		private static List<PetDef> CustomPets()
		{
			string text = Plugin.CustomPets?.Value ?? "";
			if (text == _customText) return _custom;
			_customText = text;
			_custom = new List<PetDef>();
			foreach (string entry in text.Split(','))
			{
				string[] f = entry.Split(':');
				if (f.Length < 1 || string.IsNullOrWhiteSpace(f[0])) continue;
				var d = new PetDef { Prefab = f[0].Trim(), Name = f[0].Trim(), Style = f.Length > 2 ? f[2].Trim() : "All-rounder" };
				if (f.Length > 1 && float.TryParse(f[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float size)) d.Size = size;
				if (Data.Styles.TryGetValue(d.Style, out List<float> m) && m.Count >= 2) { d.Health = m[0]; d.Damage = m[1]; }
				if (f.Length > 3)
				{
					string boss = f[3].Trim();
					for (int i = 0; i < Data.Tiers.Count; i++)
						if (string.Equals(Data.Tiers[i].Boss, boss, StringComparison.OrdinalIgnoreCase)) d.Unlock = i;
				}
				_custom.Add(d);
			}
			return _custom;
		}

		/// <summary>The pet the player chose for a slot (or the first unlocked one).</summary>
		public static PetDef Chosen(int slot = 0)
		{
			List<PetDef> unlocked = Unlocked();
			if (unlocked.Count == 0) return null;
			Player p = Player.m_localPlayer;
			if (p != null && p.m_customData.TryGetValue(ChoiceKey + Slots[slot].Suffix, out string prefab))
				foreach (PetDef d in unlocked)
					if (d.Prefab == prefab) return d;
			return unlocked[0];
		}

		public static void Choose(PetDef d, int slot = 0)
		{
			Player p = Player.m_localPlayer;
			if (p == null || d == null) return;
			Slot s = Slots[slot];
			p.m_customData[ChoiceKey + s.Suffix] = d.Prefab;
			if (Alive(s.Pet) != null && s.Def != null && s.Def.Prefab != d.Prefab) Despawn(s);
		}

		// ---------- numbers ----------

		private static float Stat(string key) => PlayerStats.Get(Player.m_localPlayer, key);

		/// <summary>Every pet: +20% health.</summary>
		public const float BaseHealthBonus = 20f;

		/// <summary>Harder difficulties toughen pets too: +20% health and armor on Hard, +40% on Very Hard, +60% on Hel.</summary>
		public static float DifficultyBonus
		{
			get
			{
				switch (Plugin.Difficulty != null ? Plugin.Difficulty.Value : EnemyDifficulty.Normal)
				{
					case EnemyDifficulty.Hard: return 20f;
					case EnemyDifficulty.VeryHard: return 40f;
					case EnemyDifficulty.Hel: return 60f;
					default: return 0f;
				}
			}
		}

		/// <summary>"Armor" from the difficulty: pets take damage / (1 + bonus).</summary>
		[HarmonyPatch(typeof(Character), nameof(Character.ApplyDamage))]
		private static class Patch_PetArmor
		{
			private static void Prefix(Character __instance, HitData hit)
			{
				float bonus = DifficultyBonus;
				if (bonus <= 0f || hit == null || !IsAnyPet(__instance)) return;
				hit.ApplyModifier(1f / (1f + bonus / 100f));
			}
		}

		/// <summary>The tier's base pet health and damage per hit (bosses beaten; pets.yml tiers).</summary>
		internal static float TierHealth() { List<PetTier> t = Data.Tiers; return t.Count > 0 ? t[Mathf.Clamp(Tier(), 0, t.Count - 1)].Health : 100f; }
		internal static float TierDamage() { List<PetTier> t = Data.Tiers; return t.Count > 0 ? t[Mathf.Clamp(Tier(), 0, t.Count - 1)].Damage : 10f; }

		public static float MaxHealthFor(PetDef d, bool hungry)
		{
			List<PetTier> tiers = Data.Tiers;
			float baseHp = tiers.Count > 0 ? tiers[Mathf.Clamp(Tier(), 0, tiers.Count - 1)].Health : 100f;
			float hp = baseHp * d.Health * (1f + Stat("PetHealth") / 100f) * ((Plugin.PetHealth?.Value ?? 100f) / 100f);
			if (Stat("PetAlpha") > 0f) hp *= 1f + AlphaHealth / 100f;
			hp *= 1f + (BaseHealthBonus + DifficultyBonus) / 100f;
			if (hungry) hp *= 0.5f;
			return Mathf.Max(1f, Mathf.Round(hp));
		}

		public static float DamageFor(PetDef d)
		{
			List<PetTier> tiers = Data.Tiers;
			float baseDmg = tiers.Count > 0 ? tiers[Mathf.Clamp(Tier(), 0, tiers.Count - 1)].Damage : 10f;
			return baseDmg * d.Damage * (1f + Stat("PetDamage") / 100f) * ((Plugin.PetDamage?.Value ?? 100f) / 100f);
		}

		private static bool IsHungry(Slot s)
		{
			Player p = Player.m_localPlayer;
			if (p == null || !p.m_customData.TryGetValue(HappyKey + s.Suffix, out string v)) return false;
			return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double until) && Now > until;
		}

		/// <summary>True if your first pet is hungry.</summary>
		public static bool Hungry => IsHungry(Slots[0]);

		/// <summary>Your pets and spirit wolves that are alive, with their damage per hit (for the Character Sheet).</summary>
		public static IEnumerable<KeyValuePair<Character, float>> MineWithDamage()
		{
			foreach (Slot s in Slots)
				if (Alive(s.Pet) != null && s.Def != null) yield return new KeyValuePair<Character, float>(s.Pet, DamageFor(s.Def));
			foreach (Spirit w in Spirits)
				if (Alive(w.C) != null) yield return new KeyValuePair<Character, float>(w.C, -1f);
		}

		private static void MakeHappy(Slot s)
		{
			Player p = Player.m_localPlayer;
			if (p == null) return;
			p.m_customData[HappyKey + s.Suffix] = (Now + Data.HappyMinutes * 60f).ToString("0", CultureInfo.InvariantCulture);
			s.HungryShown = false;
		}

		private static double HappyLeft(Slot s)
		{
			Player p = Player.m_localPlayer;
			if (p == null || !p.m_customData.TryGetValue(HappyKey + s.Suffix, out string v)) return 0d;
			return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double until) ? Math.Max(0d, until - Now) : 0d;
		}

		// ---------- the pets' life: spawn, follow, keep up, heal, die, come back ----------

		[HarmonyPatch(typeof(Player), nameof(Player.Update))]
		private static class Patch_Tick
		{
			private static void Postfix(Player __instance)
			{
				if (__instance != Player.m_localPlayer || Time.time < _nextTick) return;
				_nextTick = Time.time + 1f;
				try
				{
					Tick(__instance, Slots[0]);
					Tick(__instance, Slots[1]);
					TickSpirits(__instance);
					_feral = FeralBonus(__instance);
				}
				catch (Exception e) { Plugin.Debug($"[Pet] {e.Message}"); }
			}
		}

		private static void Tick(Player p, Slot s)
		{
			if (s.Pet != null && s.Pet.IsDead()) s.Pet = null;
			bool wanted = IsHunter() && !Stabled && (s.Index == 0 || SecondUnlocked);
			if (!wanted || p.IsDead() || ZNetScene.instance == null)
			{
				if (s.Pet != null && !wanted) Despawn(s);
				return;
			}
			// Teleporting (portal, dungeon door): the pet is sent away and made fresh beside you once you arrive and the
			// area has loaded, with the health it had. Left behind, its network object keeps being claimed from far
			// away, which in multiplayer floods the connection and the portal never finishes loading.
			if (p.IsTeleporting())
			{
				if (s.Pet != null)
				{
					s.CarryHealth = s.Pet.GetMaxHealth() > 0f ? Mathf.Clamp01(s.Pet.GetHealth() / s.Pet.GetMaxHealth()) : 1f;
					Plugin.Debug($"[Pet] {s.Def?.Name ?? "pet"} waits while you teleport.");
					Despawn(s);
				}
				return;
			}
			if (s.Pet == null) s.Pet = FindMine(p, s);

			PetDef want = Chosen(s.Index);
			if (want == null) return;
			if (s.Pet != null && s.Def != null && s.Def.Prefab != want.Prefab) Despawn(s);

			if (s.Pet == null)
			{
				if (Now < RespawnAt(p, s)) return;
				// Not mid-teleport or while the world around you is still loading: a pet made then can be unloaded
				// again straight away (and another one made), or land where the ground isn't yet.
				if (p.IsTeleporting() || !ZNetScene.instance.IsAreaReady(p.transform.position)) return;
				Spawn(p, s, want);
				return;
			}

			ZNetView nv = s.Pet.m_nview;
			if (nv == null || !nv.IsValid()) { s.Pet = null; Plugin.Debug($"[Pet] pet {s.Index + 1} was unloaded by the game."); return; }
			if (!nv.IsOwner()) nv.ClaimOwnership();

			// Keep up: too far (or a portal later), it comes to you.
			// Not while you're still teleporting (into or out of a dungeon, through a portal): the ground there may not
			// exist yet, so it would land in nothing and keep being moved (it blinks in and out until it settles).
			if (Vector3.Distance(s.Pet.transform.position, p.transform.position) > 60f && !p.IsTeleporting() &&
			    ZNetScene.instance.IsAreaReady(p.transform.position) && Time.time >= s.NextMove)
			{
				Vector3 from = s.Pet.transform.position, to = NearPlayer(p);
				MovePet(s.Pet, to);
				s.NextMove = Time.time + 3f;   // once: give the move time to take before checking the distance again
				Plugin.Debug($"[Pet] {s.Def?.Name ?? "pet"} came to you: {from} -> {to} ({(p.InInterior() ? "inside" : "outside")}).");
			}

			// Health from the tier, talents and settings; halved while hungry.
			bool hungry = IsHungry(s);
			float max = MaxHealthFor(s.Def ?? want, hungry);
			if (!Mathf.Approximately(s.Pet.GetMaxHealth(), max))
			{
				float frac = s.Pet.GetMaxHealth() > 0f ? s.Pet.GetHealth() / s.Pet.GetMaxHealth() : 1f;
				s.Pet.SetMaxHealth(max);
				s.Pet.SetHealth(Mathf.Min(max, Mathf.Max(1f, frac * max)));
			}

			// Lick Your Wounds: out of combat (no target, not hurt for 5 s) it heals a share of its health each second.
			float regen = Stat("PetRegen");
			if (regen > 0f && Time.time - s.LastHurt > 5f && s.Pet.GetHealth() < max)
			{
				MonsterAI ai = s.Pet.GetComponent<MonsterAI>();
				if (ai == null || ai.GetTargetCreature() == null) s.Pet.Heal(max * regen / 100f, false);
			}
			Guard(p, s);
			RememberName(p, s);
			HungerCue(p, s, hungry);
		}

		// ---------- fighting for you ----------

		private const float GuardRange = 15f;      // enemies this close to you (or 10 m to the pet) get attacked
		private const float PetSeeRange = 10f;
		private const float LeashRange = 25f;      // a fight that takes it this far from you is dropped: it comes back
		private const float GuardInterval = 0.5f;

		/// <summary>
		/// Pets fight like Keen Combat's Primal Rally beasts: they go for an enemy near you (the one closest to you
		/// first, so they tank for you), keep at it while you stay within 25 m, then break off and come back.
		/// The game's own following would drop the fight as soon as you walked a couple of meters away.
		/// Only while it's following you (not when told to stay).
		/// </summary>
		private static void Guard(Player p, Slot s)
		{
			if (Time.time < s.NextGuard) return;
			s.NextGuard = Time.time + GuardInterval;
			MonsterAI ai = s.Pet.GetComponent<MonsterAI>();
			if (ai == null || ai.GetFollowTarget() != p.gameObject) return;
			ai.m_viewRange = Mathf.Max(ai.m_viewRange, 30f);
			ai.m_alertRange = Mathf.Max(ai.m_alertRange, 30f);
			ai.m_hearRange = Mathf.Max(ai.m_hearRange, 30f);
			ai.m_viewAngle = 180f;

			float fromYou = Vector3.Distance(s.Pet.transform.position, p.transform.position);
			Character target = ai.m_targetCreature;
			bool alive = target != null && !target.IsDead();

			// Too far from you: drop it and come back (and don't pick a new fight for a moment).
			if (fromYou > LeashRange)
			{
				if (alive || target != null)
				{
					ai.m_targetCreature = null;
					ai.SetAlerted(false);
					s.CalmUntil = Time.time + 3f;
					Plugin.Debug($"[Pet] {s.Def?.Name ?? "pet"} left the fight to come back to you ({fromYou:0} m away).");
				}
				return;
			}

			if (alive)
			{
				ai.m_updateTargetTimer = 1f;   // keep this fight: don't let the game swap to following
				return;
			}
			if (Time.time < s.CalmUntil) return;

			Character best = null;
			float bestDist = float.MaxValue;
			foreach (Character c in Character.GetAllCharacters())
			{
				if (c == null || c == s.Pet || c.IsPlayer() || c.IsDead() || c.IsTamed()) continue;
				if (c.m_faction == Character.Faction.AnimalsVeg && !(c.GetComponent<MonsterAI>() is MonsterAI m && m.m_targetCreature != null)) continue;
				if (!BaseAI.IsEnemy(s.Pet, c)) continue;
				float toYou = Vector3.Distance(c.transform.position, p.transform.position);
				float toPet = Vector3.Distance(c.transform.position, s.Pet.transform.position);
				if (toYou > GuardRange && toPet > PetSeeRange) continue;
				if (toYou < bestDist) { best = c; bestDist = toYou; }
			}
			if (best == null) return;
			ai.m_targetCreature = best;
			ai.SetAlerted(true);
			ai.m_updateTargetTimer = 1f;
			Plugin.Debug($"[Pet] {s.Def?.Name ?? "pet"} goes for {best.m_name} ({bestDist:0} m from you).");
		}

		// The name you give your pet (Rename) is kept with your character, per pet slot and kind of creature,
		// so it comes back with the same name after it dies, after a relog, or on another world.
		private const string NameKey = "LLA.pet.name";
		private static string DefaultName(Player p, PetDef d) => $"{p.GetPlayerName()}'s {d.Name}";
		private static string NameKeyFor(Slot s, PetDef d) => $"{NameKey}{s.Suffix}.{d.Prefab}";

		private static string SavedName(Player p, Slot s, PetDef d) =>
			d != null && p.m_customData.TryGetValue(NameKeyFor(s, d), out string n) && !string.IsNullOrWhiteSpace(n) ? n : null;

		private static void RememberName(Player p, Slot s)
		{
			if (s.Pet == null || s.Def == null || s.Pet.m_nview == null || !s.Pet.m_nview.IsValid()) return;
			string now = s.Pet.m_nview.GetZDO().GetString(ZDOVars.s_tamedName);
			if (string.IsNullOrWhiteSpace(now)) return;
			string key = NameKeyFor(s, s.Def);
			if (now == DefaultName(p, s.Def)) { p.m_customData.Remove(key); return; }
			if (!p.m_customData.TryGetValue(key, out string had) || had != now) p.m_customData[key] = now;
		}

		private static double RespawnAt(Player p, Slot s) =>
			p.m_customData.TryGetValue(RespawnKey + s.Suffix, out string v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double t) ? t : 0d;

		/// <summary>A pet of ours already in the world (after a reload, or when another script lost track of it).</summary>
		private static Character FindMine(Player p, Slot s)
		{
			long id = p.GetPlayerID();
			foreach (Character c in Character.GetAllCharacters())
			{
				if (c == null || c.IsPlayer() || c.IsDead() || c.m_nview == null || !c.m_nview.IsValid()) continue;
				ZDO z = c.m_nview.GetZDO();
				if (z.GetLong(OwnerKey) != id || z.GetInt(SlotKey) != s.Index) continue;
				s.Def = null;
				foreach (PetDef d in AllPets())
					if (Utils.GetPrefabName(c.gameObject) == d.Prefab) s.Def = d;
				s.AvgHit = AverageHit(c);
				EnsureTameable(c);
				return c;
			}
			return null;
		}

		/// <summary>
		/// Moves a pet in one go: its body, its position and its network position together. Setting only the position
		/// lets the body (and the synced position) pull it back for a moment, so it flickers between the two spots.
		/// </summary>
		internal static void MovePet(Character c, Vector3 pos)
		{
			if (c == null) return;
			Rigidbody body = c.GetComponent<Rigidbody>();
			if (body != null)
			{
				body.position = pos;
				body.velocity = Vector3.zero;
				body.angularVelocity = Vector3.zero;
			}
			c.transform.position = pos;
			if (c.m_nview != null && c.m_nview.IsValid() && c.m_nview.IsOwner()) c.m_nview.GetZDO().SetPosition(pos);
		}

		internal static Vector3 NearPlayer(Player p)
		{
			Vector2 r = UnityEngine.Random.insideUnitCircle.normalized * 2.5f;
			Vector3 pos = p.transform.position + new Vector3(r.x, 0.5f, r.y);
			// The floor near you: in a dungeon (they sit high above the world) the world's height would put it outside,
			// or on the dungeon's roof. Outdoors, the ground height as before.
			if (Physics.Raycast(pos + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit, 4f,
			                    LayerMask.GetMask("Default", "static_solid", "terrain", "piece", "vehicle")))
				pos.y = hit.point.y + 0.2f;
			else if (p.InInterior()) pos = p.transform.position + new Vector3(r.x * 0.4f, 0.3f, r.y * 0.4f);
			else if (ZoneSystem.instance != null && ZoneSystem.instance.GetSolidHeight(pos, out float h)) pos.y = h + 0.2f;
			return pos;
		}

		/// <summary>Spawns a creature as one of ours: not saved, tamed, following you, no breeding or loot.</summary>
		internal static Character Summon(Player p, string prefabName, int slot, string name, float size)
		{
			GameObject prefab = ZNetScene.instance.GetPrefab(prefabName);
			if (prefab == null) { Plugin.Debug($"[Pet] no prefab {prefabName}"); return null; }
			GameObject go = UnityEngine.Object.Instantiate(prefab, NearPlayer(p), Quaternion.LookRotation(p.transform.forward));
			Character c = go.GetComponent<Character>();
			if (c == null || c.m_nview == null || !c.m_nview.IsValid()) { UnityEngine.Object.Destroy(go); return null; }

			ZDO zdo = c.m_nview.GetZDO();
			zdo.Persistent = false; // not saved in the world: it comes back with you next time
			zdo.Set(OwnerKey, p.GetPlayerID());
			zdo.Set(SlotKey, slot);
			zdo.Set(ZDOVars.s_tamedName, name);
			c.SetLevel(1);
			c.SetTamed(true);
			if (c.GetComponent<MonsterAI>() is MonsterAI ai)
			{
				ai.SetFollowTarget(p.gameObject);
				zdo.Set(ZDOVars.s_follow, p.GetPlayerName());
				ai.m_consumeItems = null; // it eats what you give it, not what's on the ground
			}
			Procreation breed = go.GetComponent<Procreation>();
			if (breed != null) UnityEngine.Object.Destroy(breed);
			Friendly(c);
			CharacterDrop drop = go.GetComponent<CharacterDrop>();
			if (drop != null) UnityEngine.Object.Destroy(drop); // a pet that falls drops nothing (no free meat or trophies)
			if (!Mathf.Approximately(size, 1f)) c.m_nview.SetLocalScale(go.transform.localScale * size);
			EnsureTameable(c);
			return c;
		}

		private static void Spawn(Player p, Slot s, PetDef d)
		{
			Character c = Summon(p, d.Prefab, s.Index, SavedName(p, s, d) ?? DefaultName(p, d), d.Size);
			if (c == null) return;
			s.Pet = c;
			s.Def = d;
			s.AvgHit = AverageHit(c);
			s.LastHurt = -100f;
			MakeHappy(s); // a pet spawns happy
			float max = MaxHealthFor(d, false);
			c.SetMaxHealth(max);
			c.SetHealth(s.CarryHealth > 0f ? Mathf.Max(1f, max * s.CarryHealth) : max);   // back from a teleport: as hurt as it was
			s.CarryHealth = 0f;
			p.m_customData.Remove(RespawnKey + s.Suffix);
			Plugin.Debug($"[Pet] spawned {d.Name} (pet {s.Index + 1}): {max} health, {DamageFor(d):0} per hit (its average hit was {s.AvgHit:0}).");
		}

		/// <summary>
		/// Creatures the game can't tame (Bear, Abomination, Seeker...) get the game's own taming component on our
		/// side, so every pet has the same hover (Pet, Rename, hunger) and can be fed and told to follow or stay.
		/// </summary>
		private static void EnsureTameable(Character c)
		{
			if (c == null || c.GetComponent<Tameable>() != null || c.GetComponent<PetFeeder>() != null) return;
			try
			{
				Tameable t = c.gameObject.AddComponent<Tameable>();
				t.m_commandable = true;
			}
			catch (Exception e)
			{
				Plugin.Debug($"[Pet] couldn't add taming to {c.name}: {e.Message}");
				c.gameObject.AddComponent<PetFeeder>(); // still feedable
			}
		}

		private static void Despawn(Slot s)
		{
			Destroy(s.Pet);
			s.Pet = null;
			s.Def = null;
		}

		/// <summary>Sends every pet away (and the spirit wolves).</summary>
		public static void Despawn()
		{
			foreach (Slot s in Slots) Despawn(s);
			foreach (Spirit w in Spirits) Destroy(w.C);
			Spirits.Clear();
		}

		internal static void Destroy(Character c)
		{
			if (c == null || c.m_nview == null || !c.m_nview.IsValid()) return;
			if (!c.m_nview.IsOwner()) c.m_nview.ClaimOwnership();
			ZNetScene.instance.Destroy(c.gameObject);
		}

		[HarmonyPatch(typeof(Character), nameof(Character.OnDeath))]
		private static class Patch_Death
		{
			private static void Prefix(Character __instance)
			{
				Slot s = SlotOf(__instance);
				if (s == null) return;
				Player p = Player.m_localPlayer;
				if (p == null) return;
				float minutes = Data.RespawnMinutes * (Stat("PetQuickReturn") > 0f ? 0.5f : 1f);
				p.m_customData[RespawnKey + s.Suffix] = (Now + minutes * 60f).ToString("0", CultureInfo.InvariantCulture);
				p.Message(MessageHud.MessageType.Center, $"Your {s.Def?.Name ?? "pet"} fell. It returns in {minutes:0} minutes.");
				s.Pet = null;
			}
		}

		// ---------- friendly on every client ----------

		/// <summary>
		/// Our pets and spirit wolves count as the players' side (like Keen Combat's own summons): area skills and powers
		/// that spare players' allies (Keen Combat's unique skills...) spare them too, and they leave crops and builds alone.
		/// </summary>
		private static void Friendly(Character c)
		{
			c.m_faction = Character.Faction.Players;
			if (c.GetComponent<MonsterAI>() is MonsterAI ai) ai.m_attackPlayerObjects = false;
		}

		/// <summary>Everyone's copy of someone's pet (the faction isn't saved on the creature, so each game sets it).</summary>
		[HarmonyPatch(typeof(Character), nameof(Character.Awake))]
		private static class Patch_FriendlyEverywhere
		{
			private static void Postfix(Character __instance)
			{
				if (__instance.IsPlayer() || __instance.m_nview == null || !__instance.m_nview.IsValid()) return;
				if (__instance.m_nview.GetZDO().GetLong(OwnerKey) != 0L) Friendly(__instance);
			}
		}

		// ---------- Feral Instinct: faster with a pet close by ----------

		private static float _feral;

		private static float FeralBonus(Player p)
		{
			float pct = IsHunter() ? Stat("FeralInstinct") : 0f;
			if (pct <= 0f) return 0f;
			foreach (Character c in Pets())
				if (Vector3.Distance(c.transform.position, p.transform.position) <= FeralRange) return pct;
			return 0f;
		}

		[HarmonyPatch(typeof(Player), nameof(Player.GetEquipmentMovementModifier))]
		private static class Patch_Feral
		{
			private static void Postfix(Player __instance, ref float __result)
			{
				if (_feral > 0f && __instance == Player.m_localPlayer) __result += _feral / 100f;
			}
		}

		// ---------- fighting together: Alpha's Call, Pack Tactics ----------

		private static readonly Dictionary<ZDOID, float> PlayerHits = new Dictionary<ZDOID, float>();
		private static readonly Dictionary<ZDOID, float> PetHits = new Dictionary<ZDOID, float>();

		private static void Note(Dictionary<ZDOID, float> map, Character target)
		{
			if (map.Count > 100) map.Clear();
			map[target.GetZDOID()] = Time.time;
		}

		private static bool Recent(Dictionary<ZDOID, float> map, Character target) =>
			map.TryGetValue(target.GetZDOID(), out float t) && Time.time - t <= PackWindow;

		/// <summary>
		/// The local player hit a creature (TalentEffects): Alpha's Call sends the pets after it, and the return value is
		/// Pack Tactics' damage bonus (%) if a pet is on that enemy too.
		/// </summary>
		public static float OnPlayerHit(Character target)
		{
			if (target == null || !IsHunter() || IsMine(target) || target.IsTamed()) return 0f;
			Note(PlayerHits, target);
			if (Stat("PetAssist") > 0f)
			{
				foreach (Character c in Pets()) Attack(c, target);
				foreach (Spirit w in Spirits) Attack(w.C, target);
			}
			float pack = Stat("PackTactics");
			if (pack <= 0f) return 0f;
			if (Recent(PetHits, target)) return pack;
			foreach (Character c in Pets())
				if (c.GetComponent<MonsterAI>() is MonsterAI ai && ai.GetTargetCreature() == target) return pack;
			return 0f;
		}

		private static void Attack(Character pet, Character target)
		{
			if (Alive(pet) == null || !(pet.GetComponent<MonsterAI>() is MonsterAI ai) || ai.GetTargetCreature() == target) return;
			ai.SetTarget(target);
			ai.SetAlerted(true);
		}

		// ---------- damage: the pets' hits are scaled to their target; armor setting on hits they take ----------

		/// <summary>The average total damage of the creature's attacks (its weapons), for scaling.</summary>
		internal static float AverageHit(Character c)
		{
			var h = c as Humanoid;
			if (h == null) return -1f;
			float sum = 0f;
			int n = 0;
			var items = new List<GameObject>();
			if (h.m_defaultItems != null) items.AddRange(h.m_defaultItems);
			if (h.m_randomWeapon != null) items.AddRange(h.m_randomWeapon);
			foreach (GameObject go in items)
			{
				ItemDrop drop = go != null ? go.GetComponent<ItemDrop>() : null;
				if (drop == null) continue;
				float d = drop.m_itemData.m_shared.m_damages.GetTotalDamage();
				if (d <= 0f) continue;
				sum += d;
				n++;
			}
			return n > 0 ? sum / n : -1f;
		}

		[HarmonyPatch(typeof(Character), nameof(Character.Damage))]
		private static class Patch_Damage
		{
			private static void Prefix(Character __instance, HitData hit)
			{
				if (hit == null) return;

				// Hits on our pets: the Pet armor setting.
				Slot hurt = SlotOf(__instance);
				if (hurt != null || Spirits.Exists(w => w.C == __instance))
				{
					if (hurt != null) hurt.LastHurt = Time.time;
					float armor = Mathf.Clamp(Plugin.PetArmor?.Value ?? 0f, 0f, 90f);
					if (armor > 0f) hit.m_damage.Modify(1f - armor / 100f);
					return;
				}

				Character attacker = hit.GetAttacker();
				if (attacker == null) return;
				Slot s = SlotOf(attacker);
				Spirit spirit = s == null ? Spirits.Find(w => w.C == attacker) : null;
				if (s == null && spirit == null) return;

				// Scale the hit to the pet's damage per hit.
				PetDef def = s != null ? s.Def : spirit.Def;
				float avg = s != null ? s.AvgHit : spirit.AvgHit;
				if (def == null) return;
				if (avg <= 0f) avg = hit.GetTotalDamage();
				float scale = avg > 0f ? DamageFor(def) / avg : 1f;

				if (__instance.IsPlayer() || __instance.IsTamed()) { hit.m_damage.Modify(scale); return; }

				float pct = 0f;
				pct += TalentEffects.MarkedPreyBonus(__instance);          // Marked Prey: "you and your pet"
				float pack = Stat("PackTactics");
				if (pack > 0f && Recent(PlayerHits, __instance)) pct += pack; // Pack Tactics: you're on it too
				if (s != null && Buffs.Has("callwild")) pct += CallDamage;  // Call of the Wild
				hit.m_damage.Modify(scale * (1f + pct / 100f));
				Note(PetHits, __instance);
				// Instinct from your pets' hits, only when your ability is the Survivalist's (Call of the Wild).
				if (s != null && ClassAbility.AbilityName == "Call of the Wild") ClassAbility.Gain(ClassAbility.InstinctPerHit, "Hunter");

				// Alpha: some of the pet's hits stagger (not bosses).
				if (s != null && Stat("PetAlpha") > 0f && !__instance.IsBoss() && UnityEngine.Random.value * 100f < AlphaStaggerChance)
					__instance.Stagger(hit.m_dir);
			}
		}

		// ---------- Call of the Wild: spirit wolves for a while ----------

		private class Spirit
		{
			public Character C;
			public PetDef Def;
			public float AvgHit;
			public float Until;
		}

		private static readonly List<Spirit> Spirits = new List<Spirit>();

		/// <summary>Call of the Wild: your pets heal to full, and spirit wolves fight beside you for a while.</summary>
		public static void CallOfTheWild(Player p, int wolves, float seconds)
		{
			foreach (Character c in Pets())
			{
				c.SetHealth(c.GetMaxHealth());
				Fx.Play("vfx_HealthUpgrade", c.GetCenterPoint(), 1f);
			}
			PetDef wolf = AllPets().Find(d => d.Prefab == "Wolf") ?? new PetDef { Prefab = "Wolf", Name = "Wolf", Health = 0.8f, Damage = 1.25f };
			for (int i = 0; i < wolves; i++)
			{
				Character c = Summon(p, "Wolf", -1, "Spirit Wolf", 1f);
				if (c == null) continue;
				float max = MaxHealthFor(wolf, false);
				c.SetMaxHealth(max);
				c.SetHealth(max);
				Fx.Play("vfx_ghost_death", c.GetCenterPoint(), 1f);
				Spirits.Add(new Spirit { C = c, Def = wolf, AvgHit = AverageHit(c), Until = Time.time + seconds });
				// Straight into the fight if you're in one.
				foreach (Character pet in Pets())
					if (pet.GetComponent<MonsterAI>() is MonsterAI ai && ai.GetTargetCreature() != null) { Attack(c, ai.GetTargetCreature()); break; }
			}
		}

		private static void TickSpirits(Player p)
		{
			for (int i = Spirits.Count - 1; i >= 0; i--)
			{
				Spirit w = Spirits[i];
				if (Alive(w.C) != null && Time.time < w.Until && IsHunter() && !p.IsDead()) continue;
				if (Alive(w.C) != null) Fx.Play("vfx_ghost_death", w.C.GetCenterPoint(), 1f);
				Destroy(w.C);
				Spirits.RemoveAt(i);
			}
		}

		// ---------- hunger: the cue, the hover text, feeding ----------

		private static void HungerCue(Player p, Slot s, bool hungry)
		{
			string seName = "LLA_PetHungry" + s.Suffix;
			int hash = seName.GetStableHashCode();
			SEMan seman = p.GetSEMan();
			if (hungry)
			{
				if (!seman.HaveStatusEffect(hash))
				{
					var se = ScriptableObject.CreateInstance<StatusEffect>();
					se.name = seName;
					se.m_name = $"Your {s.Def?.Name ?? "pet"} is hungry";
					se.m_tooltip = $"Your {s.Def?.Name ?? "pet"} has half its health until it eats. Use any food on it.";
					se.m_ttl = 0f; // until fed
					se.m_icon = HungryIcon(s);
					seman.AddStatusEffect(se, true, 0, 0f, 0);
				}
				if (!s.HungryShown)
				{
					s.HungryShown = true;
					p.Message(MessageHud.MessageType.Center, $"Your {s.Def?.Name ?? "pet"} is hungry. Give it any food.");
				}
			}
			else if (seman.HaveStatusEffect(hash)) seman.RemoveStatusEffect(hash, true);
		}

		/// <summary>The icon for "hungry": the pet's trophy if it has one, else cooked meat.</summary>
		private static Sprite HungryIcon(Slot s)
		{
			string trophy = s.Def != null ? Trophy(s.Def.Prefab) : null;
			return ItemIcon(trophy) ?? ItemIcon("CookedMeat");
		}

		/// <summary>The pet's trophy item name (TrophyBoar...; "moose" -> TrophyMoose).</summary>
		public static string Trophy(string prefab) =>
			string.IsNullOrEmpty(prefab) ? null : "Trophy" + char.ToUpperInvariant(prefab[0]) + prefab.Substring(1);

		public static Sprite ItemIcon(string prefab)
		{
			if (string.IsNullOrEmpty(prefab) || ObjectDB.instance == null) return null;
			GameObject go = ObjectDB.instance.GetItemPrefab(prefab);
			ItemDrop d = go != null ? go.GetComponent<ItemDrop>() : null;
			return d != null && d.m_itemData.m_shared.m_icons.Length > 0 ? d.m_itemData.m_shared.m_icons[0] : null;
		}

		public static bool IsFood(ItemDrop.ItemData item) =>
			item != null && (item.m_shared.m_food > 0f || item.m_shared.m_foodStamina > 0f || item.m_shared.m_foodEitr > 0f);

		/// <summary>Feeds a pet one of that food. True if it ate.</summary>
		public static bool Feed(Character pet, Humanoid user, ItemDrop.ItemData item)
		{
			Slot s = SlotOf(pet);
			if (s == null || !(user is Player p) || p != Player.m_localPlayer || !IsFood(item)) return false;
			p.GetInventory().RemoveItem(item, 1);
			MakeHappy(s);
			p.Message(MessageHud.MessageType.Center, $"Your {s.Def?.Name ?? "pet"} is happy ({Data.HappyMinutes:0} minutes).");
			Tameable t = pet.GetComponent<Tameable>();
			if (t != null) t.m_sootheEffect.Create(pet.GetCenterPoint(), Quaternion.identity);
			Tick(p, s);
			return true;
		}

		/// <summary>The pet's hover line: hungry, or how long it stays happy.</summary>
		public static string HoverLine(Character pet)
		{
			Slot s = SlotOf(pet);
			if (s == null) return "";
			string health = $"\n<color=#C8C8C8>Health {Mathf.Ceil(pet.GetHealth()):0} / {Mathf.Ceil(pet.GetMaxHealth()):0}</color>";
			if (IsHungry(s)) return health + "\n<color=#E0A040>Hungry: use any food on it</color>";
			return health + $"\n<color=#A0D080>Happy ({Math.Ceiling(HappyLeft(s) / 60d):0} min)</color>";
		}

		[HarmonyPatch(typeof(Tameable), nameof(Tameable.UseItem))]
		private static class Patch_TameableFeed
		{
			private static bool Prefix(Tameable __instance, Humanoid user, ItemDrop.ItemData item, ref bool __result)
			{
				Character c = __instance.GetComponent<Character>();
				if (SlotOf(c) == null || !IsFood(item)) return true;
				__result = Feed(c, user, item);
				return false;
			}
		}

		/// <summary>The game's own tame hunger doesn't apply to ours (ours is the 30-minute happy timer).</summary>
		[HarmonyPatch(typeof(Tameable), nameof(Tameable.IsHungry))]
		private static class Patch_VanillaHunger
		{
			private static void Postfix(Tameable __instance, ref bool __result)
			{
				if (__result && IsMine(__instance.GetComponent<Character>())) __result = false;
			}
		}

		[HarmonyPatch(typeof(Tameable), nameof(Tameable.GetHoverText))]
		private static class Patch_TameableHover
		{
			private static void Postfix(Tameable __instance, ref string __result)
			{
				Character c = __instance.GetComponent<Character>();
				if (SlotOf(c) != null) __result += HoverLine(c);
			}
		}
	}

	/// <summary>Hover text and feeding for a pet with no Tameable (Abomination, Seeker...).</summary>
	public class PetFeeder : MonoBehaviour, Hoverable, Interactable
	{
		private Character _c;
		private void Awake() => _c = GetComponent<Character>();

		public string GetHoverText() => _c == null ? "" : _c.GetHoverName() + HunterPet.HoverLine(_c);
		public string GetHoverName() => _c != null ? _c.GetHoverName() : "";
		public float GetHoverOffset() => 0f;
		public bool Interact(Humanoid user, bool hold, bool alt) => false;
		public bool UseItem(Humanoid user, ItemDrop.ItemData item) => HunterPet.Feed(_c, user, item);
	}
}
