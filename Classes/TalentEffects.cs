using System;
using System.Collections.Generic;
using HarmonyLib;
using LegendaryLoot.Data;
using LegendaryLoot.Effects;
using LegendaryLoot.Powers;
using UnityEngine;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// What learned talents do. Each talent in talents.yml lists stat keys and skill bonuses per point; their totals
	/// join the gear totals (PlayerStats), so the usual keys just work (CritChance, IncreaseHealth, QuickDraw,
	/// ModifyStaminaRegen, ImmuneCold...). The talent-only keys are handled here:
	///   RangedDamage %      bow and crossbow hits          SpearDamage %        spear hits (thrust or throw)
	///   PierceDamage %      more pierce damage (the pierce part of any hit)
	///   LongShot %          max bonus: +1% per 2 m to the target (bows and crossbows)
	///   StaggeredCritChance crit chance vs staggered enemies (Powers/Crits.cs)
	///   ClawsCritChance / ClawsCritDamage   crit with knives, axes or fists (Powers/Crits.cs)
	///   ProjectileSpeed %   arrows and bolts fly faster     RangedStaminaUse %   less stamina for bows and crossbows
	///   SpearThrowStamina % less stamina to throw a spear   KillRhythm           stamina back on a projectile kill
	///   ArmorPercent %      more armor                      FoodDuration %       food stays full for longer
///   FrenziedSlashes %   each knife, axe or fist hit: this much attack speed for 5 s (up to 5 stacks)
	///   ForagerYield %      more berries, mushrooms and thistle when you pick them
	/// Hunter majors and Piercing Shots (bows and crossbows):
	///   PierceCount         arrows and bolts pass through this many enemies
	///   ArrowRefund %       chance to get the arrow or bolt back when you shoot
	///   MarkedPrey %        hits mark the enemy for 8 s; your hits on a marked enemy deal this much more
	///   Volley N            every Nth shot fires 2 extra arrows in a spread
	///   Deadeye             aim 2 s standing still: the next shot always crits
	///   RainOfArrows %      every 30 s, a full-draw shot rains arrows where it lands (6 m, 3 s, this % of its damage)
/// Survivalist pet talents (Alpha's Call, Alpha, Feral Instinct, Pack Tactics, Lick Your Wounds, Two of a Kind): HunterPet.
	/// Only the local player's own talents count (each player's game runs its own).
	/// </summary>
	public static class TalentEffects
	{
		private static string _key;
		private static readonly Dictionary<string, float> StatTotals = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
		private static readonly Dictionary<Skills.SkillType, float> SkillTotals = new Dictionary<Skills.SkillType, float>();

		/// <summary>Recounts when the class or its talents change.</summary>
		private static void Refresh()
		{
			ClassDef c = ClassSystem.Current;
			ClassSystem.Progress pr = c != null ? ClassSystem.Mine : null;
			string key = c == null || pr == null ? "" : c.Id + "|" + pr.Talents + "|" + DataStore.Talents?.GetHashCode();
			if (key == _key) return;
			_key = key;
			StatTotals.Clear();
			SkillTotals.Clear();
			TalentTree tree = ClassSystem.Tree;
			if (key == "" || tree == null) return;
			Dictionary<string, int> ranks = ClassSystem.Talents();
			foreach (TalentNode n in tree.Nodes)
			{
				int r = n.Kind == TalentKind.Root ? 1 : ranks.TryGetValue(n.Id, out int v) ? v : 0;
				if (r <= 0) continue;
				if (n.Stats != null)
					foreach (KeyValuePair<string, List<float>> kv in n.Stats)
					{
						StatTotals.TryGetValue(kv.Key, out float t);
						StatTotals[kv.Key] = t + TalentNode.At(kv.Value, r);
					}
				if (n.Skills != null)
					foreach (KeyValuePair<string, List<float>> kv in n.Skills)
					{
						if (!ClassSystem.TryParseSkill(kv.Key, out Skills.SkillType s)) continue;
						SkillTotals.TryGetValue(s, out float t);
						SkillTotals[s] = t + TalentNode.At(kv.Value, r);
					}
			}
		}

		/// <summary>Adds the learned talents' stats to a player's totals (called with the gear totals).</summary>
		public static void AddStats(Dictionary<string, float> totals)
		{
			Refresh();
			foreach (KeyValuePair<string, float> kv in StatTotals)
			{
				totals.TryGetValue(kv.Key, out float v);
				totals[kv.Key] = v + kv.Value;
			}
		}

		public static float SkillBonus(Skills.SkillType skill)
		{
			Refresh();
			return SkillTotals.TryGetValue(skill, out float v) ? v : 0f;
		}

		private static bool IsLocal(Character c) => c != null && c == Player.m_localPlayer;
		private static float Stat(string key) => PlayerStats.Get(Player.m_localPlayer, key);
		private static bool IsRanged(Skills.SkillType s) => s == Skills.SkillType.Bows || s == Skills.SkillType.Crossbows;

		/// <summary>A thrown spear's hit (not a thrust).</summary>
		private static bool ThrownSpear(HitData hit) => hit.m_skill == Skills.SkillType.Spears && Projectiles.InHit;

		private static bool HoldingRanged(Humanoid h)
		{
			ItemDrop.ItemData w = h != null ? h.GetCurrentWeapon() : null;
			return w != null && IsRanged(w.m_shared.m_skillType);
		}

		// ---------- damage: ranged, spears, long shot (the local player's hits, before they're sent) ----------

		private static ZDOID _lastShotTarget = ZDOID.None;
		private static float _lastShotTime = -10f;

		[HarmonyPatch(typeof(Character), nameof(Character.Damage))]
		private static class Patch_Damage
		{
			private static void Prefix(Character __instance, HitData hit)
			{
				if (hit == null || hit.m_hitType != HitData.HitType.PlayerHit) return;
				if (!(hit.GetAttacker() is Player self) || !IsLocal(self) || __instance == self || __instance.IsPlayer()) return;
				if (!ClassSystem.Enabled) return;

				float pct = HunterPet.OnPlayerHit(__instance); // Alpha's Call sends the pets; Pack Tactics' bonus
				// Marked Prey: more damage to an enemy your arrows marked (any of your hits); arrows renew the mark.
				float marked = Stat("MarkedPrey");
				if (marked > 0f)
				{
					ZDOID id = __instance.GetZDOID();
					if (Marks.TryGetValue(id, out float until) && Time.time < until) pct += marked;
					if (IsRanged(hit.m_skill) || ThrownSpear(hit))
					{
						MarkFx(__instance); // shows it, or restarts its timer
						Marks[id] = Time.time + MarkSeconds;
						if (Marks.Count > 100) Marks.Clear();
					}
				}
				// Instinct: bow, crossbow, spear, knife, fist and axe hits (dual knives and dual axes use the same skills).
				if (IsRanged(hit.m_skill) || hit.m_skill == Skills.SkillType.Spears || hit.m_skill == Skills.SkillType.Knives
				    || hit.m_skill == Skills.SkillType.Unarmed || hit.m_skill == Skills.SkillType.Axes)
					ClassAbility.Gain(ClassAbility.InstinctPerHit, "Hunter");
				// Frenzied Slashes: claw-weapon hits (knives, axes, fists) stack attack speed.
				float frenzy = Stat("FrenziedSlashes");
				if (frenzy > 0f && (hit.m_skill == Skills.SkillType.Knives || hit.m_skill == Skills.SkillType.Axes || hit.m_skill == Skills.SkillType.Unarmed))
				{
					Buffs.Add("frenzy", frenzy, FrenzySeconds, FrenzyStacks);
					FrenzyFx(self);
				}
				if (IsRanged(hit.m_skill) || ThrownSpear(hit))
				{
					float longShot = Stat("LongShot"); // arrows, bolts and thrown spears
					if (longShot > 0f)
						pct += Mathf.Min(longShot, Vector3.Distance(self.transform.position, __instance.transform.position) / 2f);
					_lastShotTarget = __instance.GetZDOID();
					_lastShotTime = Time.time;
				}
				if (IsRanged(hit.m_skill)) pct += Stat("RangedDamage");
				else if (hit.m_skill == Skills.SkillType.Spears) pct += Stat("SpearDamage");
				if (pct > 0f) hit.m_damage.Modify(1f + pct / 100f);
				float pierceDmg = Stat("PierceDamage"); // the pierce part of any hit (arrows, bolts, spears, knives...)
				if (pierceDmg > 0f) hit.m_damage.m_pierce *= 1f + pierceDmg / 100f;
			}
		}

		private const float FrenzySeconds = 5f;
		private const int FrenzyStacks = 5;

		// Frenzied Slashes' cue: the Eitr potion's swirl, its last 3 seconds played backward, in grey, on you.
		private const string FrenzyVfx = "vfx_Potion_eitr_minor";
		private const float FrenzyFxSeconds = 3f;  // of the effect's own time: at double speed, 1.5 s on screen
		private const float FrenzyFxSpeed = 2f;
		private const float FrenzyFxOpacity = 0.7f;
		private const float FrenzyFxSkip = 1f; // the effect's last second is empty: start from a second before its end
		private static ReverseVfx _frenzyFx;

		private static void FrenzyFx(Player p) => Swirl(p, ref _frenzyFx, null);

		/// <summary>
		/// The swirl on you (Frenzied Slashes, Momentum...), grey or tinted. One at a time per talent: a new one starts
		/// once the last has played.
		/// </summary>
		public static void Swirl(Player p, ref ReverseVfx playing, Color? tint)
		{
			if (p == null || playing != null) return;
			try { playing = ReverseVfx.Play(FrenzyVfx, p.transform.position, p.transform, FrenzyFxSpeed, FrenzyFxSkip, last: FrenzyFxSeconds, grey: true, opacity: FrenzyFxOpacity, tint: tint); }
			catch (System.Exception e) { Plugin.Debug($"[Talents] swirl fx: {e.Message}"); }
		}

		// ---------- Marked Prey ----------

		private const float MarkSeconds = 8f;
		private static readonly Dictionary<ZDOID, float> Marks = new Dictionary<ZDOID, float>();

		/// <summary>Marked Prey's bonus (%) for a hit on this creature, if your arrows have marked it (your pets use it too).</summary>
		public static float MarkedPreyBonus(Character c)
		{
			if (c == null || !ClassSystem.Enabled) return 0f;
			float marked = Stat("MarkedPrey");
			return marked > 0f && Marks.TryGetValue(c.GetZDOID(), out float until) && Time.time < until ? marked : 0f;
		}

		/// <summary>A red target reticle over a marked enemy's head while the mark lasts (your game only).</summary>
		private static void MarkFx(Character c)
		{
			try { MarkReticle.Show(c, MarkSeconds); }
			catch (Exception e) { Plugin.Debug($"[Talents] mark reticle: {e.Message}"); }
		}

		// ---------- Volley, Deadeye, Rain of Arrows, Piercing Shots: set up as a bow or crossbow fires ----------

		private static int _volleyCount;
		private static float _aim;
		private static bool _deadeyeReady;
		private const float RainCooldown = 30f;
		private const float DeadeyeAim = 2f; // seconds of standing still while aiming

		/// <summary>Spawns one of the game's effect prefabs by name (optionally following a transform).</summary>
		private static void Vfx(string name, Vector3 pos, Quaternion rot, Transform follow = null)
		{
			GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(name) : null;
			if (prefab == null) { Plugin.Debug($"[Talents] effect {name} not found"); return; }
			GameObject go = UnityEngine.Object.Instantiate(prefab, pos, rot);
			if (follow != null) go.transform.SetParent(follow, true);
		}

		/// <summary>Called as the local player fires (Projectiles.Patch_Fire), after the gear powers have had their say.</summary>
		public static void OnShoot(PowerContext ctx, Attack attack)
		{
			if (!ClassSystem.Enabled || attack?.m_weapon == null) return;
			bool ranged = IsRanged(attack.m_weapon.m_shared.m_skillType);
			bool spear = attack.m_weapon.m_shared.m_skillType == Skills.SkillType.Spears && attack.m_attackType == Attack.AttackType.Projectile;
			if (!ranged && !spear) return; // Volley, Deadeye and Rain of Arrows also work with thrown spears

			// Fletcher's Eye: a chance to get the arrow or bolt back.
			float refund = Stat("ArrowRefund");
			ItemDrop.ItemData ammo = attack.m_ammoItem;
			if (ranged && refund > 0f && ammo != null && ammo.m_dropPrefab != null && UnityEngine.Random.value * 100f < refund
			    && attack.m_character is Player shooter && shooter.GetInventory().CanAddItem(ammo.m_dropPrefab, 1))
				shooter.GetInventory().AddItem(ammo.m_dropPrefab, 1);

			int pierce = !ranged ? 0 : Mathf.RoundToInt(Stat("PierceCount")) + (Buffs.Has("hawkeye") ? ClassAbility.HawkeyePierce : 0);
			if (pierce > 0)
			{
				if (!ctx.Pierce) { ctx.Pierce = true; ctx.PierceMax = pierce; }
				else if (ctx.PierceMax > 0) ctx.PierceMax += pierce; // 0 = gear already pierces without limit
				Plugin.Debug($"Pierce: shot pierces {(ctx.PierceMax <= 0 ? "without limit" : ctx.PierceMax.ToString())}.");
			}

			int every = Mathf.RoundToInt(Stat("Volley"));
			if (every > 0 && ++_volleyCount >= every)
			{
				_volleyCount = 0;
				ctx.ExtraProjectiles += 2;
				ctx.Spread = Mathf.Max(ctx.Spread, 12f);
				// Three flashes at the bow: left, center, right.
				attack.GetProjectileSpawnPoint(out Vector3 at, out Vector3 aim);
				foreach (float angle in new[] { -12f, 0f, 12f })
					Vfx("vfx_ashlandsbow_nature_fire", at, Quaternion.LookRotation(Quaternion.AngleAxis(angle, Vector3.up) * aim));
			}

			if (_deadeyeReady && Stat("Deadeye") > 0f) ctx.ShotCrit = true;
			_deadeyeReady = false;
			_aim = 0f;

			float rain = Stat("RainOfArrows");
			bool fullDraw = !attack.m_bowDraw || attack.m_attackDrawPercentage >= 0.95f; // crossbows always count
			if (rain > 0f && fullDraw && TalentTimers.IsReady("H-AM4"))
			{
				ctx.RainPercent = rain;
				TalentTimers.Use("H-AM4", RainCooldown, 3f); // the rain lasts 3 s
			}
		}

		/// <summary>Deadeye: aiming (drawing a bow, or holding a crossbow) while standing still for 1 s readies a crit.</summary>
		[HarmonyPatch(typeof(Player), nameof(Player.Update))]
		private static class Patch_Aim
		{
			private static void Postfix(Player __instance)
			{
				if (!IsLocal(__instance) || !ClassSystem.Enabled || Stat("Deadeye") <= 0f) return;
				ItemDrop.ItemData w = __instance.GetCurrentWeapon();
				bool bow = w != null && w.m_shared.m_skillType == Skills.SkillType.Bows;
				bool crossbow = w != null && w.m_shared.m_skillType == Skills.SkillType.Crossbows;
				bool spear = w != null && w.m_shared.m_skillType == Skills.SkillType.Spears;
				bool aiming = (bow && __instance.IsDrawingBow()) || ((crossbow || spear) && !__instance.InAttack());
				bool still = __instance.GetVelocity().magnitude < 0.5f;
				// Moving, or not holding a bow or crossbow, loses it. Once ready it waits for the shot (releasing the
				// draw fires a moment later, so not drawing doesn't cancel it).
				if (!still || (!bow && !crossbow && !spear)) { _aim = 0f; _deadeyeReady = false; return; }
				if (!aiming) { _aim = 0f; return; }
				_aim += Time.deltaTime;
				if (!_deadeyeReady && _aim >= DeadeyeAim)
				{
					_deadeyeReady = true;
					__instance.Message(MessageHud.MessageType.TopLeft, spear ? "Deadeye: your next throw will crit" : "Deadeye: your next shot will crit");
					Vfx("vfx_archerytarget_bullseye", __instance.GetCenterPoint(), Quaternion.identity, __instance.transform);
				}
			}
		}

		/// <summary>Kill Rhythm: a creature you just shot died (called from the class XP kill message).</summary>
		public static void Killed(Vector3 pos)
		{
			WarriorEffects.Killed();
			LoneWolf.Killed();
			Player p = Player.m_localPlayer;
			if (p == null || Time.time - _lastShotTime > 1.5f) return;
			float refund = Stat("KillRhythm");
			if (refund <= 0f) return;
			ZDO z = ZDOMan.instance?.GetZDO(_lastShotTarget);
			if (z != null && Vector3.Distance(z.GetPosition(), pos) > 4f) return; // a different creature died
			p.AddStamina(refund);
			Buffs.Add("drawSpeed", 15f, 5f, 1);
			_lastShotTime = -10f;
		}

		// ---------- projectiles fly faster ----------

		[HarmonyPatch(typeof(Attack), nameof(Attack.FireProjectileBurst))]
		private static class Patch_ProjectileSpeed
		{
			private static void Prefix(Attack __instance, out Vector2 __state)
			{
				__state = new Vector2(-1f, -1f);
				if (!IsLocal(__instance.m_character) || __instance.m_weapon == null || !IsRanged(__instance.m_weapon.m_shared.m_skillType)) return;
				float pct = Stat("ProjectileSpeed");
				if (pct <= 0f) return;
				__state = new Vector2(__instance.m_projectileVel, __instance.m_projectileVelMin);
				__instance.m_projectileVel *= 1f + pct / 100f;
				__instance.m_projectileVelMin *= 1f + pct / 100f;
			}

			private static void Finalizer(Attack __instance, Vector2 __state)
			{
				if (__state.x < 0f) return;
				__instance.m_projectileVel = __state.x;
				__instance.m_projectileVelMin = __state.y;
			}
		}

		// ---------- stamina: shots, draws and spear throws ----------

		[HarmonyPatch(typeof(Attack), nameof(Attack.GetAttackStamina))]
		private static class Patch_AttackStamina
		{
			private static void Postfix(Attack __instance, ref float __result)
			{
				if (!IsLocal(__instance.m_character) || __instance.m_weapon == null) return;
				Skills.SkillType s = __instance.m_weapon.m_shared.m_skillType;
				float pct = 0f;
				if (IsRanged(s)) pct = Stat("RangedStaminaUse");
				else if (s == Skills.SkillType.Spears && __instance.m_attackType == Attack.AttackType.Projectile) pct = Stat("SpearThrowStamina");
				if (pct > 0f) __result *= Mathf.Max(0f, 1f - pct / 100f);
			}
		}

		[HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetDrawStaminaDrain))]
		private static class Patch_DrawStamina
		{
			private static void Postfix(ItemDrop.ItemData __instance, ref float __result)
			{
				Player p = Player.m_localPlayer;
				if (p == null || p.GetCurrentWeapon() != __instance) return;
				float pct = Stat("RangedStaminaUse");
				if (pct > 0f) __result *= Mathf.Max(0f, 1f - pct / 100f);
			}
		}

		// ---------- armor, food ----------

		[HarmonyPatch(typeof(Player), nameof(Player.GetBodyArmor))]
		private static class Patch_Armor
		{
			private static void Postfix(Player __instance, ref float __result)
			{
				if (!IsLocal(__instance)) return;
				float pct = Stat("ArmorPercent");
				if (pct != 0f) __result *= 1f + pct / 100f;
			}
		}

		/// <summary>
		/// Hardy (food): a food you eat starts with more time on it (its full burn time + the bonus). Food stays at full
		/// strength until its time drops back to the normal burn time, so it's simply full for longer, and the
		/// food's timer shows the extra time.
		/// </summary>
		[HarmonyPatch(typeof(Player), nameof(Player.EatFood))]
		private static class Patch_Food
		{
			private static void Postfix(Player __instance, ItemDrop.ItemData item, bool __result)
			{
				if (!__result || !IsLocal(__instance) || item == null) return;
				float pct = Stat("FoodDuration");
				if (pct <= 0f) return;
				float burn = item.m_shared.m_foodBurnTime;
				foreach (Player.Food f in __instance.m_foods)
				{
					if (f.m_item == null || f.m_item.m_shared.m_name != item.m_shared.m_name) continue;
					if (f.m_time >= burn - 1f) f.m_time = burn * (1f + pct / 100f); // just eaten (or refreshed)
				}
			}
		}

		// ---------- Forager: more from berries, mushrooms and thistle ----------

		private static readonly HashSet<string> Forage = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"Raspberry", "Blueberries", "Cloudberry", "Thistle",
			"Mushroom", "MushroomYellow", "MushroomBlue", "MushroomJotunPuffs", "MushroomMagecap", "MushroomSmokePuff",
		};

		[HarmonyPatch(typeof(Pickable), nameof(Pickable.Interact))]
		private static class Patch_Forage
		{
			private static readonly Dictionary<int, float> Recent = new Dictionary<int, float>();

			private static void Prefix(Pickable __instance, Humanoid character, bool repeat, out bool __state)
			{
				// Holding the button repeats the interact until the pick syncs: count one pick per plant.
				__state = !repeat && IsLocal(character) && __instance.m_nview != null && __instance.m_nview.IsValid() && __instance.m_enabled != 0
				          && !__instance.m_picked && __instance.m_itemPrefab != null && Forage.Contains(__instance.m_itemPrefab.name);
				if (__state && __instance.m_tarPreventsPicking)
				{
					Floating f = __instance.GetComponent<Floating>();
					if (f != null && f.IsInTar()) __state = false;
				}
			}

			// The pick always goes ahead once the checks above pass (Interact's own return value only says whether
			// to play the interact animation, so it's false for bushes).
			private static void Postfix(Pickable __instance, Humanoid character, bool __state)
			{
				if (!__state) return;
				int id = __instance.GetInstanceID();
				if (Recent.TryGetValue(id, out float when) && Time.time - when < 2f) return;
				Recent[id] = Time.time;
				if (Recent.Count > 200) Recent.Clear();
				float pct = Stat("ForagerYield");
				if (pct <= 0f) return;
				float extra = Mathf.Max(1, __instance.m_amount) * pct / 100f;
				int count = Mathf.FloorToInt(extra) + (UnityEngine.Random.value < extra - Mathf.Floor(extra) ? 1 : 0);
				if (count <= 0) return;
				var p = (Player)character;
				if (p.GetInventory().CanAddItem(__instance.m_itemPrefab, count)) p.GetInventory().AddItem(__instance.m_itemPrefab, count);
				else
					for (int i = 0; i < count; i++)
						UnityEngine.Object.Instantiate(__instance.m_itemPrefab, p.transform.position + Vector3.up, Quaternion.identity);
			}
		}
	}
}
