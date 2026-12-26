using System;
using System.Collections.Generic;
using HarmonyLib;
using LegendaryLoot.Data;
using LegendaryLoot.Effects;
using LegendaryLoot.Powers;
using UnityEngine;
using Random = UnityEngine.Random;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// The Rogue's Assassin side and its combo points. Talent keys (talents.yml):
	///   SneakNoise %        sneaking is this much quieter            SneakStamina %   sneaking costs this much less stamina
	///   KnifeCritChance     crit chance with knives (Powers/Crits)   DualKnifeSpeed % dual knives attack faster (Powers/AttackSpeed)
	///   Ambush %            sneak attacks deal this much more and stagger
	///   BleedOut %          knife hits bleed for this % of the hit over 3 s
	///   KnifeStaminaUse %   knife attacks cost less stamina
	///   KnifeStaminaRegen % stamina regenerates faster while you hold a knife
	///   Shadowstep s        a perfect dodge hides you this long (enemies right next to you still see you)
	///   Opportunist %       more damage to enemies that aren't targeting you
	///   DeathMark %         every 20 s your next crit marks the target for 6 s: it takes this much more damage from you
	///   Vanish %            below 40% health: unseen for 6 s and heal this % of max health over 6 s (90 s cooldown)
	///   Cutpurse %          chance for extra coins from a kill
	///   Assassinate %       sneak attacks kill non-boss enemies below this % health outright
	/// Combo points (0-5, kept until spent): one each for a crit, a sneak attack and a hit from behind (a sneak-attack crit
	/// from behind is three), and one for a perfect dodge (ClassAbility). Shadow Dance spends them all.
	/// </summary>
	public static class RogueEffects
	{
		public const string ShadowDanceSound = "shadowdance.ogg";   // audio folder: plays when Shadow Dance starts
		private const string ShadowDanceIcon = "shadowdance.png";   // textures folder: the buff icon while Shadow Dance runs
		private static Sprite _danceIcon;
		public const float ShadowDanceBase = 2f, ShadowDancePerPoint = 1f, ShadowDanceDamage = 2f, ShadowDanceStamina = 5f;
		public const float VanishBelow = 0.4f, VanishSeconds = 6f, VanishCooldown = 90f;
		public const float DeathMarkEvery = 20f, DeathMarkSeconds = 6f;
		public const float BleedSeconds = 3f, BleedTicks = 3f;
		public const float BehindDot = -0.25f;   // how far round behind the target counts as "from behind"
		public const float ShadowstepNear = 2.5f;
		public const float ShadowstepSneak = 3f, ShadowstepGrace = 1.5f;   // sneak attacks out of Shadowstep: x3 (within its time + 1.5 s)
		private static float _shadowstepUntil = -999f;

		private static Player Me => Player.m_localPlayer;
		private static float Stat(string key) => PlayerStats.Get(Me, key);
		public static bool IsRogue => ClassSystem.Enabled && ClassSystem.Current != null && ClassSystem.Current.Id == "Rogue";

		private static float _vanishHealLeft, _vanishHealPerSecond;
		private static readonly Dictionary<int, float> Marks = new Dictionary<int, float>();   // creature instance id -> marked until

		private class Bleed { public Character Target; public float PerTick, Next; public int Left; }
		private static readonly List<Bleed> Bleeds = new List<Bleed>();

		// ---------- your hits ----------

		/// <summary>The local player's direct hits, after the crit roll (Powers/PowerPatches runs first).</summary>
		[HarmonyPatch(typeof(Character), nameof(Character.Damage))]
		private static class Patch_Hit
		{
			[HarmonyPriority(Priority.Normal)]
			private static void Prefix(Character __instance, HitData hit)
			{
				if (!IsRogue || hit == null || hit.m_hitType != HitData.HitType.PlayerHit) return;
				Player self = Me;
				if (self == null || hit.GetAttacker() != self || __instance == self || __instance.IsPlayer()) return;
				try { OnHit(self, __instance, hit); }
				catch (Exception e) { Plugin.Debug($"[Rogue] {e.Message}"); }
			}
		}

		private static void OnHit(Player self, Character target, HitData hit)
		{
			bool crit = Crits.LastHit == hit && Crits.LastCrit;
			bool realSneak = Crits.IsSneakAttack(target, hit);
			bool dance = Buffs.Has("shadowdance");
			bool sneak = realSneak;
			// A sneak attack out of Shadowstep (the enemy lost track of you after a perfect dodge) is a flat
			// ShadowstepSneak times, Ambush and Opportunist not added: a proper stealth opener keeps the full bonus.
			bool stepSneak = realSneak && Time.time < _shadowstepUntil;
			if (stepSneak && hit.m_backstabBonus > ShadowstepSneak) hit.m_backstabBonus = ShadowstepSneak;
			bool behind = IsBehind(self, target);
			bool boss = target.IsBoss();

			// Shadow Dance: every hit deals double damage (a real sneak attack keeps vanilla's bonus instead) and gives
			// back stamina.
			if (dance)
			{
				if (!realSneak) hit.m_damage.Modify(ShadowDanceDamage);
				self.AddStamina(ShadowDanceStamina);
			}

			float pct = 0f;
			float ambush = Stat("Ambush");
			if (ambush > 0f && !stepSneak && (sneak || (dance && behind)))   // during Shadow Dance, hits from behind count too
			{
				pct += ambush;
				hit.m_staggerMultiplier = Mathf.Max(hit.m_staggerMultiplier, 100f);   // 100+ always staggers
			}
			float opportunist = Stat("Opportunist");
			if (opportunist > 0f && !stepSneak && !TargetingMe(target, self)) pct += opportunist;
			float mark = Stat("DeathMark");
			if (mark > 0f)
			{
				if (Marks.TryGetValue(target.GetInstanceID(), out float until) && Time.time < until) pct += mark;
				else if (crit && TalentTimers.IsReady("R-AM3"))
				{
					Marks[target.GetInstanceID()] = Time.time + DeathMarkSeconds;
					TalentTimers.Use("R-AM3", DeathMarkEvery, DeathMarkSeconds);
					Popup(target, "Death Mark!");
				}
			}
			if (pct != 0f) hit.m_damage.Modify(1f + pct / 100f);

			// Assassinate: a sneak attack on a weakened (non-boss) enemy kills it.
			float execute = Stat("Assassinate");
			if (sneak && execute > 0f && !boss && target.GetHealthPercentage() * 100f < execute)
			{
				hit.m_damage.m_damage += target.GetHealth() * 3f + 100f;
				Popup(target, "Assassinated!");
			}

			// Bleed Out: knife hits bleed for a share of the hit over 3 s.
			float bleed = Stat("BleedOut");
			ItemDrop.ItemData w = self.GetCurrentWeapon();
			if (bleed > 0f && w != null && w.m_shared.m_skillType == Skills.SkillType.Knives)
			{
				float total = hit.GetTotalDamage() * bleed / 100f;
				if (total > 0f)
				{
					if (Bleeds.Count > 64) Bleeds.RemoveAt(0);
					Bleeds.Add(new Bleed { Target = target, PerTick = total / BleedTicks, Next = Time.time + BleedSeconds / BleedTicks, Left = (int)BleedTicks });
				}
			}

			// Combo points: one for each of crit, sneak attack and from behind. A crit gives its point at most every
			// CritPointCooldown seconds (fast attacks with lots of crit chance otherwise kept the bar full).
			bool critPoint = crit && Time.time - _lastCritPoint >= CritPointCooldown;
			if (critPoint) _lastCritPoint = Time.time;
			int points = (critPoint ? 1 : 0) + (sneak ? 1 : 0) + (behind ? 1 : 0);
			if (points > 0) ClassAbility.Gain(points, "Rogue");
		}

		public const float CritPointCooldown = 5f;
		private static float _lastCritPoint = -999f;

		private static bool IsBehind(Player self, Character target)
		{
			Vector3 toMe = self.transform.position - target.transform.position;
			toMe.y = 0f;
			Vector3 fwd = target.transform.forward;
			fwd.y = 0f;
			if (toMe.sqrMagnitude < 0.0001f || fwd.sqrMagnitude < 0.0001f) return false;
			return Vector3.Dot(fwd.normalized, toMe.normalized) < BehindDot;
		}

		private static bool TargetingMe(Character target, Player self)
		{
			MonsterAI ai = target.GetBaseAI() as MonsterAI;
			return ai != null && ai.GetTargetCreature() == self;
		}

		private static void Popup(Character at, string text)
		{
			try { DamageText.instance?.ShowText(DamageText.TextType.Bonus, at.GetTopPoint() + Vector3.up * 0.3f, text, false); }
			catch { }
		}

		// ---------- kills, dodges, damage taken ----------

		/// <summary>Cutpurse: a chance of extra coins from your kills (more from tougher biomes and stars).</summary>
		public static void Killed(float xp, Vector3 pos)
		{
			float chance = IsRogue ? Stat("Cutpurse") : 0f;
			if (chance <= 0f || Random.value * 100f >= chance) return;
			int coins = Mathf.Max(1, Mathf.RoundToInt(xp / 4f * Random.Range(0.75f, 1.25f)));
			GameObject prefab = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab("Coins") : null;
			if (prefab == null) return;
			GameObject go = UnityEngine.Object.Instantiate(prefab, pos + Vector3.up * 0.5f, Quaternion.identity);
			ItemDrop drop = go.GetComponent<ItemDrop>();
			if (drop != null) drop.SetStack(coins);
		}

		// ---------- knife stamina ----------

		/// <summary>A knife in hand: one knife, dual knives (one two-handed item), or a knife in the left hand (dual-wield mods).</summary>
		private static bool HoldingKnife(Player p) =>
			p != null && (IsKnife(p.GetCurrentWeapon()) || IsKnife(p.m_rightItem) || IsKnife(p.m_leftItem));

		private static bool IsKnife(ItemDrop.ItemData item) =>
			item?.m_shared != null && item.m_shared.m_skillType == Skills.SkillType.Knives;

		/// <summary>KnifeStaminaUse: knife attacks cost this % less stamina.</summary>
		[HarmonyPatch(typeof(Attack), nameof(Attack.GetAttackStamina))]
		private static class Patch_KnifeStamina
		{
			private static void Postfix(Attack __instance, ref float __result)
			{
				if (__instance.m_character != Me || !IsRogue || __instance.m_weapon?.m_shared == null) return;
				if (__instance.m_weapon.m_shared.m_skillType != Skills.SkillType.Knives) return;
				float less = Stat("KnifeStaminaUse");
				if (less > 0f) __result *= Mathf.Max(0f, 1f - less / 100f);
			}
		}

		/// <summary>KnifeStaminaRegen: stamina regenerates this % faster while you hold a knife.</summary>
		[HarmonyPatch(typeof(SEMan), nameof(SEMan.ModifyStaminaRegen))]
		private static class Patch_KnifeRegen
		{
			private static void Postfix(SEMan __instance, ref float staminaMultiplier)
			{
				if (__instance.m_character != Me || !IsRogue || !HoldingKnife(Me)) return;
				float more = Stat("KnifeStaminaRegen");
				if (more > 0f) staminaMultiplier *= 1f + more / 100f;
			}
		}

		/// <summary>
		/// Shadowstep: a perfect dodge (an attack passing through your dodge, the game's own cue) hides you for a moment
		/// (enemies right next to you still see you). Called once per dodge.
		/// </summary>
		public static void PerfectDodge(Player p)
		{
			if (p != Me || !IsRogue) return;
			float secs = Stat("Shadowstep");
			if (secs <= 0f) return;
			Stealth.Hide(p, secs, ShadowstepNear);
			_shadowstepUntil = Time.time + secs + ShadowstepGrace;
			TalentTimers.Use("R-AM2", secs, secs);   // its icon in the bottom row while you're hidden
			LegendaryLoot.Visuals.Auras.Play(p, "Shadowstep", secs);   // white shadow smoke (auras.yml)
		}

		/// <summary>Vanish: dropping below 40% health hides you and heals you over 6 s (90 s cooldown).</summary>
		[HarmonyPatch(typeof(Character), nameof(Character.ApplyDamage))]
		private static class Patch_Vanish
		{
			private static void Postfix(Character __instance)
			{
				if (__instance != Me || !IsRogue || __instance.IsDead()) return;
				float heal = Stat("Vanish");
				if (heal <= 0f || __instance.GetHealthPercentage() >= VanishBelow || !TalentTimers.IsReady("R-A4a")) return;
				Player p = (Player)__instance;
				TalentTimers.Use("R-A4a", VanishCooldown, VanishSeconds);
				Stealth.Hide(p, VanishSeconds);
				_vanishHealPerSecond = p.GetMaxHealth() * heal / 100f / VanishSeconds;
				_vanishHealLeft = VanishSeconds;
				p.Message(MessageHud.MessageType.Center, "Vanish!");
				ClassAbility.ShowIcon(p, "Vanish", $"Unseen, and healing {heal:0}% of your health over {VanishSeconds:0} s.", VanishSeconds, Icon("R-A4a"));
			}
		}

		// ---------- the ability ----------

		/// <summary>Shadow Dance: invisible for 2 s + 1 s per combo point; every hit deals double damage and gives 5 stamina.</summary>
		public static void ShadowDance(Player p, int points)
		{
			points = Mathf.Clamp(points, 1, ClassAbility.ComboMax);
			float secs = ShadowDanceBase + ShadowDancePerPoint * points;
			Buffs.Add("shadowdance", 1f, secs, 1);
			Stealth.Hide(p, secs);
			p.Message(MessageHud.MessageType.Center, $"Shadow Dance! ({points} combo point{(points == 1 ? "" : "s")})");
			LegendaryLoot.SoundLibrary.PlayAt(ShadowDanceSound, p.GetCenterPoint(), 1f, 30f);
			LegendaryLoot.Visuals.Auras.Play(p, "ShadowDance", secs);   // shadow smoke off the body (auras.yml)
			if (_danceIcon == null) _danceIcon = LegendaryLoot.Weathering.LoadOverride(ShadowDanceIcon, 0, quiet: true);
			ClassAbility.ShowIcon(p, "Shadow Dance", $"Invisible; hits deal double damage and give {ShadowDanceStamina:0} stamina ({secs:0} s).", secs,
				_danceIcon != null ? _danceIcon : Icon("R-AM1"));   // the talent's icon until shadowdance.png is there
		}

		private static Sprite Icon(string talent)
		{
			TalentNode node = ClassSystem.Tree?.Get(talent);
			return node != null ? TalentScreen.IconFor(node) : null;
		}


		// ---------- every frame ----------

		private static float _baseSneakDrain = -1f;

		[HarmonyPatch(typeof(Player), nameof(Player.Update))]
		private static class Patch_Tick
		{
			private static void Postfix(Player __instance)
			{
				if (__instance != Me) return;
				try { Tick(__instance); }
				catch (Exception e) { Plugin.Debug($"[Rogue] {e.Message}"); }
			}
		}

		private static void Tick(Player p)
		{
			// Silent Step: sneaking costs less stamina.
			if (_baseSneakDrain < 0f) _baseSneakDrain = p.m_sneakStaminaDrain;
			float cheaper = IsRogue ? Mathf.Clamp(Stat("SneakStamina"), 0f, 90f) : 0f;
			p.m_sneakStaminaDrain = _baseSneakDrain * (1f - cheaper / 100f);

			// Vanish's heal over time.
			if (_vanishHealLeft > 0f && !p.IsDead())
			{
				float dt = Mathf.Min(Time.deltaTime, _vanishHealLeft);
				_vanishHealLeft -= dt;
				p.Heal(_vanishHealPerSecond * dt, false);
			}

			// Bleeds tick on the creatures you cut (credited to you, so a bleed kill is your kill).
			for (int i = Bleeds.Count - 1; i >= 0; i--)
			{
				Bleed b = Bleeds[i];
				if (b.Target == null || b.Target.IsDead()) { Bleeds.RemoveAt(i); continue; }
				if (Time.time < b.Next) continue;
				var hit = new HitData { m_point = b.Target.GetCenterPoint(), m_hitType = HitData.HitType.Undefined };
				hit.m_damage.m_damage = b.PerTick;
				hit.SetAttacker(p);
				b.Target.Damage(hit);
				b.Next += BleedSeconds / BleedTicks;
				if (--b.Left <= 0) Bleeds.RemoveAt(i);
			}
			if (Marks.Count > 64) Marks.Clear();
		}

		/// <summary>Light Feet: sneaking makes less noise.</summary>
		[HarmonyPatch(typeof(Character), nameof(Character.AddNoise))]
		private static class Patch_Noise
		{
			private static void Prefix(Character __instance, ref float range)
			{
				if (__instance != Me || !IsRogue || !__instance.IsCrouching()) return;
				float quieter = Mathf.Clamp(Stat("SneakNoise"), 0f, 90f);
				if (quieter > 0f) range *= 1f - quieter / 100f;
			}
		}
	}
}
