using System;
using System.Collections.Generic;
using HarmonyLib;
using LegendaryLoot.Effects;
using LegendaryLoot.Powers;
using UnityEngine;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// The Mage's Seidr side: blood magic and summons. "Your summons" are your Blood Pact skeletons, the Army of the
	/// Dead and Lord of Darkness skeletons, and the creatures your blood magic staffs raise (the game's Dead Raiser...).
	/// Stat keys (talents.yml):
	///   BloodPact        a skeleton always fights beside you (two with ThrallMaster); it grows, and changes, per boss beaten
	///   ThrallMaster     +1 summon: a second Blood Pact skeleton, and one more from each blood magic staff
	///   SummonDamage %   your summons hit harder          SummonHealth %   your summons have more health (+20% with Blood Pact)
	///   BloodCost %      blood magic costs less health    DarkTithe n      your kills heal n health and restore n Eitr
	///   NecroticTouch %  summon hits slow enemies (3 s)   DeathsEcho %     a fallen summon bursts for this % of its hit (5 m; 200)
	///   BoneShield %     blood magic shields on you absorb more
	///   LingeringDead %  staff summons last longer        SoulHarvest n    every n kills (you or summons): next blood cast free
	///   Leech %          your magic hits heal you this %  Hex %            enemies within 5 m of a summon take more damage
	///   LordOfDarkness   next staff summon: every summon gets a twin for 5 min, summons 20% faster (10 min cooldown)
	/// Army of the Dead (the Seidr ability): your summons heal to full, +30% damage for 25 s, and 2 skeletons rise.
	/// Ether (Seidr): 1 per 2 health spent on blood magic, and 4 per hit your summons land.
	/// Everything here runs on the Mage's own game: it owns its summons, so their hits and deaths happen there.
	/// </summary>
	public static class SeidrEffects
	{
		// The wild melee skeleton, tamed and made friendly by HunterPet.Summon. Not the Dead Raiser's Skeleton_Friendly:
		// the staff counts every Skeleton_Friendly near you toward its limit and would take our Blood Pact skeleton away.
		private const string SkeletonPrefab = "Skeleton_NoArcher", SkeletonFallback = "Skeleton";
		private const int PactSlot = -2, TempSlot = -3;   // HunterPet's slot key on the creature (pets are 0/1, wolves -1)
		public const float PactRespawnSeconds = 10f, PactHealth = 0.9f, PactDamage = 1f, BloodPactHealth = 20f;
		public const float ArmyDamage = 30f, ArmySeconds = 25f, HexRange = 5f, EchoRadius = 5f, SlowSeconds = 3f;
		public const float LordSeconds = 300f, LordCooldown = 600f, LordSpeed = 20f, EtherPerSummonHit = 4f;
		public const int ArmySkeletons = 2;
		public const string EchoFx = "vfx_draugrpile_destroyed", EchoSound = "sfx_barnacle_destroyed";   // Death's Echo, where the summon fell

		private static float Stat(string key) => PlayerStats.Get(Player.m_localPlayer, key);
		private static bool IsMage => ClassSystem.Enabled && ClassSystem.Current != null && ClassSystem.Current.Id == "Mage";

		// ---------- your summons ----------

		private class Summoned
		{
			public Character C;
			public float AvgHit = -1f;
			public float Until;          // temporary ones (Army of the Dead, twins); 0 = Blood Pact
			public float RespawnAt;      // Blood Pact: when it may rise again
			public float CarryHealth;    // Blood Pact: its health through a teleport
			public float NextGuard, NextMove;
			public int Tier = -1;
			public Vector3 BaseScale = Vector3.zero;
		}

		private static readonly Summoned[] Pacts = { new Summoned(), new Summoned() };
		private static readonly List<Summoned> Temps = new List<Summoned>();
		private static readonly HashSet<Character> Staff = new HashSet<Character>();   // raised by your blood magic staffs
		private static readonly HashSet<ZDOID> StaffSeen = new HashSet<ZDOID>();
		private static float _nextTick, _nextScan;

		private static Character Alive(Character c) => c != null && !c.IsDead() && c.m_nview != null && c.m_nview.IsValid() ? c : null;

		/// <summary>Every summon of yours that's alive.</summary>
		public static IEnumerable<Character> Mine()
		{
			foreach (Summoned s in Pacts) if (Alive(s.C) != null) yield return s.C;
			foreach (Summoned s in Temps) if (Alive(s.C) != null) yield return s.C;
			foreach (Character c in Staff) if (Alive(c) != null) yield return c;
		}

		public static bool IsMine(Character c) => c != null && (Array.Exists(Pacts, s => s.C == c) || Temps.Exists(s => s.C == c) || Staff.Contains(c));

		private static Summoned Ours(Character c)
		{
			if (c == null) return null;
			foreach (Summoned s in Pacts) if (s.C == c) return s;
			return Temps.Find(s => s.C == c);
		}

		/// <summary>Health of our skeletons: the pet tier's health (bosses beaten), the talents, and the difficulty.</summary>
		public static float SkeletonHealth()
		{
			float pct = Stat("SummonHealth") + (Stat("BloodPact") > 0f ? BloodPactHealth : 0f);
			float hp = HunterPet.TierHealth() * PactHealth * (1f + pct / 100f) * (1f + HunterPet.DifficultyBonus / 100f);
			return Mathf.Max(1f, Mathf.Round(hp));
		}

		/// <summary>Damage per hit of our skeletons (before the Army of the Dead and Hex bonuses).</summary>
		public static float SkeletonDamage() => HunterPet.TierDamage() * PactDamage * (1f + Stat("SummonDamage") / 100f);

		// What each boss beaten does to a Blood Pact skeleton's look: a little bigger, and a glow in the boss's colour.
		private static readonly Color[] TierGlow =
		{
			new Color(0f, 0f, 0f, 0f),           // none yet
			new Color(0.75f, 0.85f, 1f, 1f),     // Eikthyr: pale blue
			new Color(0.45f, 0.9f, 0.35f, 1f),   // the Elder: green
			new Color(0.7f, 0.9f, 0.2f, 1f),     // Bonemass: sickly yellow-green
			new Color(0.55f, 0.8f, 1f, 1f),      // Moder: ice blue
			new Color(1f, 0.55f, 0.15f, 1f),     // Yagluth: ember orange
			new Color(0.7f, 0.35f, 1f, 1f),      // the Queen: violet
			new Color(1f, 0.2f, 0.1f, 1f),       // Fader: red
		};

		private static void Dress(Summoned s, int tier)
		{
			if (s.C == null || s.Tier == tier) return;
			s.Tier = tier;
			float size = 1f + 0.05f * tier;
			if (s.BaseScale == Vector3.zero) s.BaseScale = s.C.transform.localScale;
			s.C.m_nview.SetLocalScale(s.BaseScale * size);
			Light light = s.C.GetComponentInChildren<Light>(true);
			Color col = TierGlow[Mathf.Clamp(tier, 0, TierGlow.Length - 1)];
			if (col.a <= 0f) { if (light != null && light.name == "LLA_PactGlow") UnityEngine.Object.Destroy(light.gameObject); return; }
			if (light == null || light.name != "LLA_PactGlow")
			{
				var go = new GameObject("LLA_PactGlow");
				go.transform.SetParent(s.C.transform, false);
				go.transform.localPosition = new Vector3(0f, 1.2f, 0f);
				light = go.AddComponent<Light>();
				light.type = LightType.Point;
				light.shadows = LightShadows.None;
			}
			light.color = col;
			light.range = 2.5f + 0.2f * tier;
			light.intensity = 1.2f + 0.1f * tier;
		}

		// The name you give a Blood Pact skeleton (Rename) is kept with your character, so it comes back with it.
		private const string PactNameKey = "LLA.pact.name.";
		private static string PactDefaultName(Player p, int index) => $"{p.GetPlayerName()}'s Skeleton{(index > 0 ? " II" : "")}";

		private static string PactName(Player p, int index) =>
			p.m_customData.TryGetValue(PactNameKey + index, out string n) && !string.IsNullOrWhiteSpace(n) ? n : PactDefaultName(p, index);

		private static void RememberPactName(Player p, Summoned s, int index)
		{
			string now = s.C.m_nview.GetZDO().GetString(ZDOVars.s_tamedName);
			if (string.IsNullOrWhiteSpace(now)) return;
			string key = PactNameKey + index;
			if (now == PactDefaultName(p, index)) { p.m_customData.Remove(key); return; }
			if (!p.m_customData.TryGetValue(key, out string had) || had != now) p.m_customData[key] = now;
		}

		private static Character Raise(Player p, string name, int slot)
		{
			string prefab = ZNetScene.instance.GetPrefab(SkeletonPrefab) != null ? SkeletonPrefab : SkeletonFallback;
			Character c = HunterPet.Summon(p, prefab, slot, name, 1f);
			if (c == null) return null;
			// The game's friendly skeleton crumbles after a while: not ours (Blood Pact stays; the others are timed here).
			CharacterTimedDestruction timer = c.GetComponent<CharacterTimedDestruction>();
			if (timer != null) { timer.CancelInvoke(); UnityEngine.Object.Destroy(timer); }
			float max = SkeletonHealth();
			c.SetMaxHealth(max);
			c.SetHealth(max);
			Fx.Broadcast("vfx_ghost_death", c.GetCenterPoint(), 1f);
			return c;
		}

		// ---------- the tick: Blood Pact, temporary skeletons, staff summons, Lord of Darkness ----------

		[HarmonyPatch(typeof(Player), nameof(Player.Update))]
		private static class Patch_Tick
		{
			private static void Postfix(Player __instance)
			{
				if (__instance != Player.m_localPlayer || Time.time < _nextTick) return;
				_nextTick = Time.time + 0.5f;
				try
				{
					int wanted = IsMage && Stat("BloodPact") > 0f ? (Stat("ThrallMaster") > 0f ? 2 : 1) : 0;
					for (int i = 0; i < Pacts.Length; i++) TickPact(__instance, Pacts[i], i < wanted, i);
					TickTemps(__instance);
					if (Time.time >= _nextScan) { _nextScan = Time.time + 1f; ScanStaff(__instance); }
					TickLord(__instance);
					TickSoulIcon(__instance);
				}
				catch (Exception e) { Plugin.Debug($"[Seidr] {e.Message}"); }
			}
		}

		private static void TickPact(Player p, Summoned s, bool wanted, int index)
		{
			if (s.C != null && Alive(s.C) == null && (s.C == null || s.C.IsDead())) s.C = null;
			if (!wanted || p.IsDead() || ZNetScene.instance == null)
			{
				if (s.C != null) { HunterPet.Destroy(s.C); s.C = null; }
				return;
			}
			if (p.IsTeleporting())
			{
				if (s.C != null)
				{
					s.CarryHealth = s.C.GetMaxHealth() > 0f ? Mathf.Clamp01(s.C.GetHealth() / s.C.GetMaxHealth()) : 1f;
					HunterPet.Destroy(s.C);
					s.C = null;
				}
				return;
			}
			if (s.C == null)
			{
				if (Time.time < s.RespawnAt || !ZNetScene.instance.IsAreaReady(p.transform.position)) return;
				s.C = Raise(p, PactName(p, index), PactSlot);
				if (s.C == null) return;
				s.AvgHit = HunterPet.AverageHit(s.C);
				s.Tier = -1;
				s.BaseScale = Vector3.zero;
				if (s.CarryHealth > 0f) { s.C.SetHealth(Mathf.Max(1f, s.C.GetMaxHealth() * s.CarryHealth)); s.CarryHealth = 0f; }
				Plugin.Debug($"[Seidr] Blood Pact skeleton {index + 1} rose: {s.C.GetMaxHealth():0} health, {SkeletonDamage():0} per hit.");
			}
			ZNetView nv = s.C.m_nview;
			if (nv == null || !nv.IsValid()) { s.C = null; return; }
			if (!nv.IsOwner()) nv.ClaimOwnership();
			Dress(s, HunterPet.Tier());
			RememberPactName(p, s, index);
			float max = SkeletonHealth();
			if (!Mathf.Approximately(s.C.GetMaxHealth(), max))
			{
				float frac = s.C.GetMaxHealth() > 0f ? s.C.GetHealth() / s.C.GetMaxHealth() : 1f;
				s.C.SetMaxHealth(max);
				s.C.SetHealth(Mathf.Min(max, Mathf.Max(1f, frac * max)));
			}
			KeepUp(p, s);
			Guard(p, s);
		}

		private static void TickTemps(Player p)
		{
			for (int i = Temps.Count - 1; i >= 0; i--)
			{
				Summoned s = Temps[i];
				if (Alive(s.C) != null && Time.time < s.Until && !p.IsDead())
				{
					KeepUp(p, s);
					Guard(p, s);
					continue;
				}
				if (Alive(s.C) != null) { Fx.Broadcast("vfx_ghost_death", s.C.GetCenterPoint(), 1f); HunterPet.Destroy(s.C); }
				Temps.RemoveAt(i);
			}
		}

		private static void KeepUp(Player p, Summoned s)
		{
			if (Time.time < s.NextMove || Vector3.Distance(s.C.transform.position, p.transform.position) <= 60f) return;
			if (!ZNetScene.instance.IsAreaReady(p.transform.position)) return;
			HunterPet.MovePet(s.C, HunterPet.NearPlayer(p));
			s.NextMove = Time.time + 3f;
		}

		/// <summary>Our skeletons go for the enemy closest to you (within 15 m of you or 10 m of them), like the Hunter's pets.</summary>
		private static void Guard(Player p, Summoned s)
		{
			if (Time.time < s.NextGuard) return;
			s.NextGuard = Time.time + 0.5f;
			MonsterAI ai = s.C.GetComponent<MonsterAI>();
			if (ai == null) return;
			ai.m_viewRange = Mathf.Max(ai.m_viewRange, 30f);
			ai.m_alertRange = Mathf.Max(ai.m_alertRange, 30f);
			ai.m_viewAngle = 180f;
			if (Vector3.Distance(s.C.transform.position, p.transform.position) > 25f)
			{
				if (ai.m_targetCreature != null) { ai.m_targetCreature = null; ai.SetAlerted(false); }
				return;
			}
			Character target = ai.m_targetCreature;
			if (target != null && !target.IsDead()) { ai.m_updateTargetTimer = 1f; return; }
			Character best = null;
			float bestDist = float.MaxValue;
			foreach (Character c in Character.GetAllCharacters())
			{
				if (c == null || c == s.C || c.IsPlayer() || c.IsDead() || c.IsTamed() || !BaseAI.IsEnemy(s.C, c)) continue;
				if (c.m_faction == Character.Faction.AnimalsVeg && !(c.GetComponent<MonsterAI>() is MonsterAI m && m.m_targetCreature != null)) continue;
				float toYou = Vector3.Distance(c.transform.position, p.transform.position);
				if (toYou > 15f && Vector3.Distance(c.transform.position, s.C.transform.position) > 10f) continue;
				if (toYou < bestDist) { best = c; bestDist = toYou; }
			}
			if (best == null) return;
			ai.m_targetCreature = best;
			ai.SetAlerted(true);
			ai.m_updateTargetTimer = 1f;
		}

		/// <summary>Skeletons that rise for a while (Army of the Dead, Lord of Darkness's twins), into the fight if there is one.</summary>
		public static void RaiseTemporary(Player p, int count, float seconds, string name)
		{
			Character fight = null;
			foreach (Character c in Mine())
				if (c.GetComponent<MonsterAI>() is MonsterAI ai && ai.GetTargetCreature() != null) { fight = ai.GetTargetCreature(); break; }
			for (int i = 0; i < count; i++)
			{
				Character c = Raise(p, name, TempSlot);
				if (c == null) continue;
				Temps.Add(new Summoned { C = c, AvgHit = HunterPet.AverageHit(c), Until = Time.time + seconds });
				if (fight != null && c.GetComponent<MonsterAI>() is MonsterAI ai) { ai.SetTarget(fight); ai.SetAlerted(true); }
			}
		}

		/// <summary>
		/// Creatures your blood magic staffs raised: tamed, following you, and not ours. On first sight they get the
		/// summon health talents and Lingering Dead's longer life.
		/// </summary>
		private static void ScanStaff(Player p)
		{
			Staff.RemoveWhere(c => Alive(c) == null);
			if (StaffSeen.Count > 500) StaffSeen.Clear();
			foreach (Character c in Followers(p))
			{
				if (Staff.Contains(c) || !c.m_nview.IsOwner()) continue;
				// A staff summon: the game gives it a summon limit (and it crumbles after a while). Tamed animals and other
				// mods' companions follow you too, but the summon talents are for blood magic only.
				bool staff = c.GetComponent<CharacterTimedDestruction>() != null || c.m_nview.GetZDO().GetInt(ZDOVars.s_maxInstances) > 0;
				if (!staff) continue;
				Staff.Add(c);
				if (!StaffSeen.Add(c.GetZDOID())) continue;
				float hp = Stat("SummonHealth") + (Stat("BloodPact") > 0f ? BloodPactHealth : 0f);
				if (hp > 0f)
				{
					float max = c.GetMaxHealth() * (1f + hp / 100f);
					c.SetMaxHealth(max);
					c.SetHealth(max);
				}
				float linger = Stat("LingeringDead");
				CharacterTimedDestruction timer = c.GetComponent<CharacterTimedDestruction>();
				if (linger > 0f && timer != null)
				{
					timer.CancelInvoke("DestroyNow");
					timer.InvokeRepeating("DestroyNow", UnityEngine.Random.Range(timer.m_timeoutMin, timer.m_timeoutMax) * (1f + linger / 100f), 1f);
				}
				Plugin.Debug($"[Seidr] your {c.m_name} counts as a summon ({c.GetMaxHealth():0} health).");
			}
		}

		/// <summary>
		/// Everything following you that isn't a Hunter pet or one of our skeletons: staff summons, Keen Combat's Primal
		/// Rally ally, tamed animals told to follow, other mods' companions. Friendly to you, alive, nearby.
		/// </summary>
		public static IEnumerable<Character> Followers(Player p)
		{
			if (p == null) yield break;
			string name = p.GetPlayerName();
			foreach (Character c in Character.GetAllCharacters())
			{
				if (c == null || c.IsPlayer() || c.IsDead() || c.m_nview == null || !c.m_nview.IsValid()) continue;
				if (Ours(c) != null || HunterPet.IsAnyPet(c) || HunterPet.IsMine(c) || BaseAI.IsEnemy(p, c)) continue;
				MonsterAI ai = c.GetComponent<MonsterAI>();
				bool follows = ai != null && ai.GetFollowTarget() == p.gameObject;
				if (!follows && c.m_nview.GetZDO().GetString(ZDOVars.s_follow) != name) continue;
				if (Vector3.Distance(c.transform.position, p.transform.position) > 100f) continue;
				yield return c;
			}
		}

		/// <summary>Where a follower comes from, for the Character Sheet.</summary>
		public static string FollowerKind(Character c)
		{
			if (Staff.Contains(c)) return "staff summon";
			ZDO z = c.m_nview != null ? c.m_nview.GetZDO() : null;
			if (z != null && z.GetBool("KeenCombat_PrimalRally")) return "Primal Rally";
			return c.IsTamed() ? "tamed" : "ally";
		}

		// ---------- damage: your summons' hits, Hex, Leech, Necrotic Touch, Ether ----------

		[HarmonyPatch(typeof(Character), nameof(Character.Damage))]
		private static class Patch_Damage
		{
			private static void Prefix(Character __instance, HitData hit)
			{
				if (hit == null || __instance == null || Player.m_localPlayer == null) return;
				Character attacker = hit.GetAttacker();
				if (attacker == null || __instance.IsPlayer() || __instance.IsTamed() || IsMine(__instance)) return;
				Player me = Player.m_localPlayer;
				bool summon = IsMine(attacker);
				if (!summon && attacker != me) return;

				float pct = HexBonus(__instance);
				if (summon)
				{
					Summoned s = Ours(attacker);
					float scale = 1f;
					if (s != null)
					{
						float avg = s.AvgHit > 0f ? s.AvgHit : hit.GetTotalDamage();
						scale = avg > 0f ? SkeletonDamage() / avg : 1f;   // our skeletons: their damage per hit (talents in it)
					}
					else pct += Stat("SummonDamage");                     // staff summons: their own hit, plus the talents
					if (Buffs.Has("armydead")) pct += ArmyDamage;
					hit.m_damage.Modify(scale * (1f + pct / 100f));
					LastHit[attacker.GetInstanceID()] = hit.GetTotalDamage();   // for Death's Echo
					float slow = Stat("NecroticTouch");
					if (slow > 0f && !__instance.IsBoss()) Debuffs.Send(__instance, DebuffKind.Slow, slow, SlowSeconds);
					if (ClassAbility.AbilityName == "Army of the Dead") ClassAbility.Gain(EtherPerSummonHit, "Mage");
					return;
				}
				if (pct > 0f) hit.m_damage.Modify(1f + pct / 100f);
				// Leech: your magic hits heal you.
				float leech = Stat("Leech");
				if (leech > 0f && (hit.m_skill == Skills.SkillType.ElementalMagic || hit.m_skill == Skills.SkillType.BloodMagic))
				{
					float heal = hit.GetTotalDamage() * leech / 100f;
					if (heal >= 0.5f) me.Heal(heal, true);
				}
			}
		}

		private static readonly Dictionary<int, float> LastHit = new Dictionary<int, float>();

		/// <summary>A summon's damage per hit: its last hit if it has landed one, else what it would hit for.</summary>
		private static float HitOf(Character c)
		{
			if (LastHit.TryGetValue(c.GetInstanceID(), out float last) && last > 0f) return last;
			if (Ours(c) != null) return SkeletonDamage();
			float avg = HunterPet.AverageHit(c);
			if (avg <= 0f) return HunterPet.TierDamage();
			return avg * (1f + Mathf.Max(0, c.GetLevel() - 1) * 0.5f) * (1f + Stat("SummonDamage") / 100f);   // each level above 1: +50% damage, as the game does
		}

		private static float HexBonus(Character target)
		{
			float hex = Stat("Hex");
			if (hex <= 0f) return 0f;
			foreach (Character c in Mine())
				if (Vector3.Distance(c.transform.position, target.transform.position) <= HexRange) return hex;
			return 0f;
		}

		// ---------- deaths: Blood Pact rises again, Death's Echo, Dark Tithe, Soul Harvest ----------

		private static int _kills, _freeCasts;

		[HarmonyPatch(typeof(Character), nameof(Character.OnDeath))]
		private static class Patch_Death
		{
			private static void Prefix(Character __instance)
			{
				Player me = Player.m_localPlayer;
				if (me == null || __instance == null || __instance.IsPlayer()) return;
				if (IsMine(__instance))
				{
					Summoned pact = Array.Find(Pacts, s => s.C == __instance);
					if (pact != null)
					{
						pact.RespawnAt = Time.time + PactRespawnSeconds;
						pact.C = null;
						me.Message(MessageHud.MessageType.TopLeft, $"Your skeleton fell. It rises again in {PactRespawnSeconds:0} s.");
					}
					Staff.Remove(__instance);
					float echo = Stat("DeathsEcho");
					if (echo > 0f)
					{
						float per = HitOf(__instance), dmg = per * echo / 100f;
						Plugin.Log.LogInfo($"[Death's Echo] {__instance.GetHoverName()} fell: {dmg:0} damage around it ({echo:0}% of its {per:0} per hit).");
						Areas.Nova(me, __instance.GetCenterPoint(), EchoRadius, Areas.Typed("blunt", dmg), 0f, EchoFx, Skills.SkillType.BloodMagic, EchoSound);
						LastHit.Remove(__instance.GetInstanceID());
					}
					return;
				}
				Character killer = __instance.m_lastHit != null ? __instance.m_lastHit.GetAttacker() : null;
				if (killer == null || !(killer == me || IsMine(killer))) return;
				float tithe = killer == me ? Stat("DarkTithe") : 0f;
				if (tithe > 0f)
				{
					me.Heal(tithe, true);
					me.AddEitr(tithe);
				}
				float every = Stat("SoulHarvest");
				if (every > 0f && _freeCasts == 0 && ++_kills >= every)   // the count waits while a free cast is ready
				{
					_kills = 0;
					_freeCasts = 1;
					me.Message(MessageHud.MessageType.TopLeft, "Soul Harvest: your next blood magic cast is free.");
				}
			}
		}

		// ---------- blood magic casts: Sanguine, Soul Harvest, Ether from health, Thrall Master, Lord of Darkness ----------

		private static bool IsBlood(ItemDrop.ItemData w) => w != null && w.m_shared.m_skillType == Skills.SkillType.BloodMagic;

		[HarmonyPatch(typeof(Attack), nameof(Attack.GetAttackHealth))]
		private static class Patch_HealthCost
		{
			private static void Postfix(Attack __instance, ref float __result)
			{
				if (__result <= 0f || __instance.m_character != Player.m_localPlayer || !IsBlood(__instance.m_weapon)) return;
				if (_freeCasts > 0 || __instance == _freeAttack) { __result = 0f; return; }
				float less = Stat("BloodCost");
				if (less > 0f) __result *= 1f - Mathf.Clamp(less, 0f, 90f) / 100f;
			}
		}

		[HarmonyPatch(typeof(Attack), nameof(Attack.GetAttackEitr), new[] { typeof(Character), typeof(ItemDrop.ItemData) })]
		private static class Patch_EitrCost
		{
			private static void Postfix(Character character, ItemDrop.ItemData weapon, ref float __result)
			{
				if (character != Player.m_localPlayer || !IsBlood(weapon)) return;
				if (_freeCasts > 0 || (_freeAttack != null && _freeAttack.m_weapon == weapon)) __result = 0f;
			}
		}

		/// <summary>The attack's own Eitr cost too (the game may inline the static one into it, skipping that patch).</summary>
		[HarmonyPatch(typeof(Attack), nameof(Attack.GetAttackEitr), new Type[0])]
		private static class Patch_EitrCostAttack
		{
			private static void Postfix(Attack __instance, ref float __result)
			{
				if (__result <= 0f || __instance.m_character != Player.m_localPlayer || !IsBlood(__instance.m_weapon)) return;
				if (_freeCasts > 0 || __instance == _freeAttack) __result = 0f;
			}
		}

		/// <summary>
		/// A blood magic cast that went off uses up Soul Harvest's free cast. The cast stays free until it ends: the game
		/// takes the health (and sometimes the Eitr) when the spell fires, a moment after it starts.
		/// </summary>
		private static Attack _freeAttack;

		[HarmonyPatch(typeof(Attack), nameof(Attack.Start))]
		private static class Patch_CastStart
		{
			private static void Postfix(Attack __instance, bool __result)
			{
				if (!__result || _freeCasts <= 0 || __instance.m_character != Player.m_localPlayer || !IsBlood(__instance.m_weapon)) return;
				_freeCasts = 0;
				_freeAttack = __instance;
			}
		}

		[HarmonyPatch(typeof(Attack), nameof(Attack.Stop))]
		private static class Patch_CastStop
		{
			private static void Postfix(Attack __instance)
			{
				if (__instance == _freeAttack) _freeAttack = null;
			}
		}

		/// <summary>Ether: 1 per 2 health you spend on blood magic.</summary>
		[HarmonyPatch(typeof(Character), nameof(Character.UseHealth))]
		private static class Patch_UseHealth
		{
			private static void Prefix(Character __instance, float hp)
			{
				if (hp <= 0f || __instance != Player.m_localPlayer || !IsMage) return;
				Player p = Player.m_localPlayer;
				if (p.InAttack() && IsBlood(p.GetCurrentWeapon())) ClassAbility.Gain(hp / 2f, "Mage");
			}
		}

		/// <summary>A blood magic staff's summon: Lord of Darkness when it's ready.</summary>
		[HarmonyPatch(typeof(SpawnAbility), nameof(SpawnAbility.Setup))]
		private static class Patch_StaffSummon
		{
			private static void Postfix(SpawnAbility __instance, Character owner, ItemDrop.ItemData item)
			{
				if (owner != Player.m_localPlayer || !IsBlood(item)) return;
				if (Stat("LordOfDarkness") > 0f && Time.time >= _lordReadyAt && _lordUntil <= Time.time) StartLord(Player.m_localPlayer);
			}
		}

		/// <summary>
		/// Thrall Master: one more from each staff. The game's real limit is on each summon as it rises (the Dead Raiser:
		/// its upgrade level), checked when the new one is told to follow you; the oldest past it crumble. Raise it by one.
		/// </summary>
		[HarmonyPatch(typeof(Tameable), nameof(Tameable.UnsummonMaxInstances))]
		private static class Patch_StaffLimit
		{
			private static void Prefix(Tameable __instance, ref int maxInstances)
			{
				Player me = Player.m_localPlayer;
				if (me == null || maxInstances <= 0 || Stat("ThrallMaster") <= 0f) return;
				MonsterAI ai = __instance.GetComponent<MonsterAI>();
				if (ai != null && ai.GetFollowTarget() == me.gameObject) maxInstances += 1;
			}
		}

		/// <summary>Bone Shield: blood magic shields on you absorb more.</summary>
		[HarmonyPatch(typeof(SE_Shield), nameof(SE_Shield.SetLevel))]
		private static class Patch_Shield
		{
			private static void Postfix(SE_Shield __instance)
			{
				if (__instance.m_character != Player.m_localPlayer) return;
				float more = Stat("BoneShield");
				if (more > 0f) __instance.m_totalAbsorbDamage *= 1f + more / 100f;
			}
		}

		// ---------- Soul Harvest's HUD icon: grey with the kill count, in colour when the free cast is ready ----------

		private const string SoulIconName = "LLA_SoulHarvest", SoulIconFile = "soulharvest.png";   // textures folder
		private static Sprite _soulColor, _soulGrey;
		private static bool _soulLoaded;

		/// <summary>The icon shows the kills so far (none once the free cast is ready).</summary>
		public class SoulIcon : StatusEffect
		{
			public override string GetIconText() => _freeCasts > 0 ? "" : _kills.ToString();
		}

		private static void LoadSoulIcons()
		{
			if (_soulLoaded) return;
			_soulLoaded = true;
			_soulColor = Weathering.LoadOverride(SoulIconFile, 0, quiet: true);
			if (_soulColor == null)
			{
				LegendaryLoot.Data.TalentNode node = ClassSystem.Tree?.Get("M-BM3");   // until soulharvest.png is there
				_soulColor = node != null ? TalentScreen.IconFor(node) : null;
			}
			_soulGrey = Greyscale(_soulColor);
		}

		/// <summary>A grey copy of the icon (one picture to draw; the game makes the grey one).</summary>
		private static Sprite Greyscale(Sprite s)
		{
			if (s == null) return null;
			try
			{
				Texture2D src = s.texture;
				Rect r = s.textureRect;
				Color[] px = src.GetPixels((int)r.x, (int)r.y, (int)r.width, (int)r.height);
				for (int i = 0; i < px.Length; i++)
				{
					float g = (px[i].r * 0.3f + px[i].g * 0.59f + px[i].b * 0.11f) * 0.6f;   // grey, and a little darker
					px[i] = new Color(g, g, g, px[i].a);
				}
				var tex = new Texture2D((int)r.width, (int)r.height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
				tex.SetPixels(px);
				tex.Apply();
				return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), s.pixelsPerUnit);
			}
			catch { return null; }   // a texture the game won't let us read: the HUD tints it grey instead
		}

		private static void TickSoulIcon(Player p)
		{
			SEMan se = p.GetSEMan();
			int hash = SoulIconName.GetStableHashCode();
			bool want = IsMage && Stat("SoulHarvest") > 0f;
			bool has = se.HaveStatusEffect(hash);
			if (!want) { if (has) se.RemoveStatusEffect(hash, true); return; }
			if (has) return;
			LoadSoulIcons();
			var icon = ScriptableObject.CreateInstance<SoulIcon>();
			icon.name = SoulIconName;
			icon.m_name = "Soul Harvest";
			icon.m_tooltip = $"Every {Stat("SoulHarvest"):0} kills by you or your summons makes your next blood magic cast free (no health or Eitr).";
			icon.m_icon = _soulColor;
			icon.m_ttl = 0f;
			se.AddStatusEffect(icon, true, 0, 0f, 0);
		}

		[HarmonyPatch(typeof(Hud), nameof(Hud.UpdateStatusEffects))]
		private static class Patch_SoulIconLook
		{
			private static void Postfix(Hud __instance, List<StatusEffect> statusEffects)
			{
				if (statusEffects == null || __instance.m_statusEffects == null) return;
				for (int i = 0; i < statusEffects.Count && i < __instance.m_statusEffects.Count; i++)
				{
					if (!(statusEffects[i] is SoulIcon)) continue;
					UnityEngine.UI.Image img = __instance.m_statusEffects[i].Find("Icon")?.GetComponent<UnityEngine.UI.Image>();
					if (img == null) return;
					bool ready = _freeCasts > 0;
					if (_soulGrey != null) { img.sprite = ready ? _soulColor : _soulGrey; img.color = Color.white; }
					else img.color = ready ? Color.white : new Color(0.35f, 0.35f, 0.35f, 1f);
					return;
				}
			}
		}

		// ---------- Lord of Darkness ----------

		private static float _lordUntil, _lordReadyAt;
		private static Sprite _lordIcon;
		public static bool LordActive => Time.time < _lordUntil;

		private static void StartLord(Player p)
		{
			_lordUntil = Time.time + LordSeconds;
			_lordReadyAt = Time.time + LordCooldown;
			// Every summon you have gets a twin for the duration (the new staff summon is counted when it rises: one extra).
			int twins = 1;
			foreach (Character c in Mine()) twins++;
			RaiseTemporary(p, twins, LordSeconds, $"{p.GetPlayerName()}'s Thrall");
			p.Message(MessageHud.MessageType.Center, "Lord of Darkness!");
			Fx.BroadcastOn("vfx_ghost_death", p, null, 3f, 1.5f, chest: true);
			// The buff icon: textures/lordofdarkness.png, else the talent's icon (talents/M-BM4.png).
			if (_lordIcon == null) _lordIcon = Weathering.LoadOverride("lordofdarkness.png", 0, quiet: true);
			LegendaryLoot.Data.TalentNode node = ClassSystem.Tree?.Get("M-BM4");
			ClassAbility.ShowIcon(p, "Lord of Darkness", $"Twice the summons; they move and attack {LordSpeed:0}% faster.", LordSeconds,
				_lordIcon != null ? _lordIcon : node != null ? TalentScreen.IconFor(node) : null);
		}

		private static void TickLord(Player p)
		{
			bool on = LordActive;
			foreach (Character c in Mine())
			{
				SummonHaste h = c.GetComponent<SummonHaste>();
				if (on && h == null) c.gameObject.AddComponent<SummonHaste>();
				else if (!on && h != null) UnityEngine.Object.Destroy(h);
			}
		}

		/// <summary>A summon 20% faster: movement, and its attacks (scaled once per attack, like faster enemies).</summary>
		public class SummonHaste : MonoBehaviour
		{
			private Character _c;
			private Animator _anim;
			private float _speed, _walk, _run;
			private bool _boosted;

			private void Awake()
			{
				_c = GetComponent<Character>();
				_anim = GetComponentInChildren<Animator>();
				if (_c == null) return;
				_speed = _c.m_speed; _walk = _c.m_walkSpeed; _run = _c.m_runSpeed;
				float k = 1f + LordSpeed / 100f;
				_c.m_speed *= k; _c.m_walkSpeed *= k; _c.m_runSpeed *= k;
			}

			private void LateUpdate()
			{
				if (_c == null || _anim == null) return;
				bool attacking = _c.InAttack();
				float k = 1f + LordSpeed / 100f;
				if (attacking && !_boosted) { _anim.speed *= k; _boosted = true; }
				else if (!attacking && _boosted) { _anim.speed /= k; _boosted = false; }
			}

			private void OnDestroy()
			{
				if (_c == null) return;
				_c.m_speed = _speed; _c.m_walkSpeed = _walk; _c.m_runSpeed = _run;
				if (_boosted && _anim != null) _anim.speed /= 1f + LordSpeed / 100f;
			}
		}

		// ---------- seeing the numbers: hover and lla-summons ----------

		/// <summary>A summon's health, and for our skeletons their damage per hit.</summary>
		public static string Describe(Character c)
		{
			string line = $"{Mathf.Ceil(c.GetHealth()):0} / {Mathf.Ceil(c.GetMaxHealth()):0} health";
			if (Ours(c) != null) line += $", {SkeletonDamage() * (1f + (Buffs.Has("armydead") ? ArmyDamage : 0f) / 100f):0} per hit";
			else if (Staff.Contains(c)) line += $", +{Stat("SummonDamage") + (Buffs.Has("armydead") ? ArmyDamage : 0f):0}% damage (staff summon)";
			return line;
		}

		[HarmonyPatch(typeof(Tameable), nameof(Tameable.GetHoverText))]
		private static class Patch_Hover
		{
			private static void Postfix(Tameable __instance, ref string __result)
			{
				Character c = __instance.GetComponent<Character>();
				if (IsMine(c)) __result += $"\n<color=#C8C8C8>{Describe(c)}</color>";
			}
		}

		/// <summary>One line on what your talents add to every summon, or null if nothing.</summary>
		public static string TalentLine()
		{
			float hp = Stat("SummonHealth") + (Stat("BloodPact") > 0f ? BloodPactHealth : 0f), dmg = Stat("SummonDamage");
			if (hp <= 0f && dmg <= 0f && !Buffs.Has("armydead")) return null;
			return $"talents +{hp:0}% health, +{dmg:0}% damage" + (Buffs.Has("armydead") ? $", Army of the Dead +{ArmyDamage:0}% damage" : "");
		}

		/// <summary>lla-summons: every summon you have, with its health (and the talent totals behind it).</summary>
		public static IEnumerable<string> Report()
		{
			yield return $"Summon talents: +{Stat("SummonHealth") + (Stat("BloodPact") > 0f ? BloodPactHealth : 0f):0}% health, +{Stat("SummonDamage"):0}% damage" +
			             $"; Blood Pact skeleton: {SkeletonHealth():0} health, {SkeletonDamage():0} per hit (bosses beaten tier {HunterPet.Tier()}).";
			int n = 0;
			foreach (Character c in Mine()) { n++; yield return $"  {c.GetHoverName()}: {Describe(c)}"; }
			if (n == 0) yield return "  No summons right now.";
		}

		// ---------- Army of the Dead ----------

		public static void ArmyOfTheDead(Player p)
		{
			Buffs.Add("armydead", 1f, ArmySeconds, 1);
			foreach (Character c in Mine())
			{
				c.SetHealth(c.GetMaxHealth());
				Fx.Play("vfx_HealthUpgrade", c.GetCenterPoint(), 1f);
			}
			RaiseTemporary(p, ArmySkeletons, ArmySeconds, "Risen Dead");
			p.Message(MessageHud.MessageType.Center, "Army of the Dead!");
			Fx.BroadcastOn("vfx_ghost_death", p, null, 3f, 1.5f, chest: true);
			ClassAbility.ShowIcon(p, "Army of the Dead", $"Your summons deal +{ArmyDamage:0}% damage, and the dead fight beside you.", ArmySeconds, ArmyIcon());
		}

		// The buff icon: textures/armyofthedead.png, else the ability's own icon (talents/M-B-ability.png), else the Seidr side's.
		private const string ArmyIconFile = "armyofthedead.png";
		private static Sprite _armyIcon;

		private static Sprite ArmyIcon()
		{
			if (_armyIcon == null) _armyIcon = Weathering.LoadOverride(ArmyIconFile, 0, quiet: true);
			if (_armyIcon != null) return _armyIcon;
			return TalentScreen.AbilityIconFor("M", 1) ?? Weathering.LoadOverride(System.IO.Path.Combine("talents", "M-B.png"), 0, quiet: true);
		}

		/// <summary>Everything raised here goes away (class change, logout).</summary>
		public static void DespawnAll()
		{
			foreach (Summoned s in Pacts) { if (s.C != null) HunterPet.Destroy(s.C); s.C = null; }
			foreach (Summoned s in Temps) if (s.C != null) HunterPet.Destroy(s.C);
			Temps.Clear();
		}
	}
}
