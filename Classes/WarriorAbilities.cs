using HarmonyLib;
using LegendaryLoot.Powers;
using UnityEngine;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// The Warrior's two Wrath abilities. Wrath can be spent at 50 (the weaker version) or at 100 (the full one).
	///
	/// Blitz (Weapon Master): you plant your feet and unleash a flurry of swings with whatever melee weapon you hold,
	/// its own attack animations chained and sped up, each with a streak of light: 6 swings at 50 Wrath, 8 at 100 with
	/// the last a heavy finishing blow. 8 swings take 3.5 s. Each swing hits everything in front of you for 40% of a
	/// normal hit (the finisher 150%, and it staggers). You can't move, attack or block while it runs.
	///
	/// Unbroken (Shieldwall): for 8 s you take 50% less damage (25% at 50 Wrath), every block counts as a parry, and at
	/// 100 Wrath enemies within 10 m keep turning on you. It ends with a shield slam that staggers enemies within 6 m.
	/// </summary>
	public static class WarriorAbilities
	{
		public const int BlitzSwingsHalf = 6, BlitzSwingsFull = 8;
		public const float BlitzSwingTime = 3.5f / 8f, BlitzSwingDamage = 0.4f, BlitzFinisherDamage = 1.5f;
		public const float BlitzAnimSpeed = 2.2f, BlitzArc = 150f;
		public const float BlitzDamageReduction = 20f;   // percent less damage taken while Blitzing (you're also immovable)
		public const float UnbrokenSeconds = 8f, UnbrokenFull = 50f, UnbrokenHalf = 25f, UnbrokenTauntRange = 10f, SlamRange = 6f;
		private static readonly Color SlashColor = new Color(1f, 0.82f, 0.45f);
		private static readonly Color UnbrokenColor = new Color(0.45f, 0.75f, 1f); // light blue
		public const string SlamFx = "vfx_bjorn_groundslam", SlamSound = "sfx_bloblava_death";

		// ---------- Blitz ----------

		public static bool Blitzing { get; private set; }
		private static int _swing, _swings;
		private static bool _full;
		private static float _nextSwing, _hitAt = -1f;
		private static bool _hitIsFinisher;
		private static ItemDrop.ItemData _weapon;

		/// <summary>Swords, axes, clubs, maces, polearms, spears and other melee weapons; not bows, crossbows, knives, fists or staffs.</summary>
		public static bool CanBlitz(ItemDrop.ItemData w)
		{
			if (w == null) return false;
			ItemDrop.ItemData.SharedData s = w.m_shared;
			if (s.m_itemType == ItemDrop.ItemData.ItemType.Bow || s.m_itemType == ItemDrop.ItemData.ItemType.Torch) return false;
			switch (s.m_skillType)
			{
				case Skills.SkillType.Bows:
				case Skills.SkillType.Crossbows:
				case Skills.SkillType.Knives:
				case Skills.SkillType.Unarmed:
				case Skills.SkillType.ElementalMagic:
				case Skills.SkillType.BloodMagic:
					return false;
			}
			return string.IsNullOrEmpty(s.m_ammoType);
		}

		public static void Blitz(Player p, bool full)
		{
			_weapon = p.GetCurrentWeapon();
			if (!CanBlitz(_weapon)) return;
			_full = full;
			_swings = full ? BlitzSwingsFull : BlitzSwingsHalf;
			_swing = 0;
			_nextSwing = Time.time;
			_hitAt = -1f;
			Blitzing = true;
			Buffs.Add("blitz", 1f, _swings * BlitzSwingTime + 0.3f, 1);
			p.Message(MessageHud.MessageType.Center, full ? "Blitz!" : "Blitz");
		}

		private static void TickBlitz(Player p)
		{
			if (!Blitzing) return;
			if (p.IsDead() || _weapon == null) { StopBlitz(); return; }
			if (_hitAt >= 0f && Time.time >= _hitAt) { _hitAt = -1f; BlitzHit(p, _hitIsFinisher); }
			if (Time.time < _nextSwing) return;
			if (_swing >= _swings)
			{
				if (_hitAt < 0f) StopBlitz();
				return;
			}
			bool finisher = _full && _swing == _swings - 1;
			Swing(p, _swing, finisher);
			_swing++;
			_nextSwing = Time.time + (finisher ? BlitzSwingTime * 1.6f : BlitzSwingTime);
			_hitAt = Time.time + (finisher ? BlitzSwingTime * 0.8f : BlitzSwingTime * 0.45f);
			_hitIsFinisher = finisher;
		}

		private static void StopBlitz()
		{
			Blitzing = false;
			_weapon = null;
		}

		/// <summary>One swing: the weapon's own attack animation (its combo in turn), its swing sound and a light streak.</summary>
		private static void Swing(Player p, int i, bool finisher)
		{
			Attack primary = _weapon.m_shared.m_attack;
			Attack secondary = _weapon.m_shared.m_secondaryAttack;
			string anim = finisher && secondary != null && !string.IsNullOrEmpty(secondary.m_attackAnimation)
				? AnimName(secondary, 0)
				: AnimName(primary, i);
			if (!string.IsNullOrEmpty(anim)) p.m_zanim.SetTrigger(anim);
			try { _weapon.m_shared.m_trailStartEffect?.Create(p.transform.position, p.transform.rotation, p.transform); }
			catch (System.Exception) { }
			// Alternate the cut's direction and tilt so the flurry comes from all angles.
			float roll = (i % 2 == 0 ? 1f : -1f) * (15f + (i * 37) % 55);
			SlashFx.Play(p.GetCenterPoint(), p.transform.forward, finisher ? 0f : roll, i % 2 == 1, SlashColor, finisher ? 1.4f : 1f);
		}

		private static string AnimName(Attack a, int i)
		{
			if (a == null || string.IsNullOrEmpty(a.m_attackAnimation)) return null;
			if (a.m_attackChainLevels > 1) return a.m_attackAnimation + (i % a.m_attackChainLevels);
			if (a.m_attackRandomAnimations >= 2) return a.m_attackAnimation + (i % a.m_attackRandomAnimations);
			return a.m_attackAnimation;
		}

		/// <summary>The swing lands: everyone in front of you, within the weapon's reach.</summary>
		private static void BlitzHit(Player p, bool finisher)
		{
			if (_weapon == null) return;
			Attack a = _weapon.m_shared.m_attack;
			float reach = (a != null && a.m_attackRange > 0f ? a.m_attackRange : 2.5f) + 0.6f;
			if (finisher) reach += 0.8f;
			Skills.SkillType skill = _weapon.m_shared.m_skillType;
			HitData.DamageTypes d = _weapon.GetDamage();
			d.Modify((finisher ? BlitzFinisherDamage : BlitzSwingDamage) * p.GetRandomSkillFactor(skill));
			Vector3 from = p.transform.position, fwd = p.transform.forward;
			fwd.y = 0f;
			foreach (Character c in Areas.EnemiesNear(p, from, reach))
			{
				Vector3 to = c.transform.position - from;
				to.y = 0f;
				if (to.sqrMagnitude > 0.25f && Vector3.Angle(fwd, to) > BlitzArc * 0.5f) continue;
				Areas.HitOne(p, c, d.Clone(), from, finisher ? 1f : 0f, skill);
			}
		}

		// ---------- Unbroken ----------

		private static bool _unbroken, _unbrokenFull;
		private static float _unbrokenEnd, _nextTaunt;

		public static void Unbroken(Player p, bool full)
		{
			_unbroken = true;
			_unbrokenFull = full;
			_unbrokenEnd = Time.time + UnbrokenSeconds;
			_nextTaunt = 0f;
			Buffs.Add("unbroken", full ? UnbrokenFull : UnbrokenHalf, UnbrokenSeconds, 1);
			BodyShimmer.Play(p, UnbrokenColor, UnbrokenSeconds); // a light blue shimmer over you while it lasts
			OrbitShields.Play(p, Color.white, UnbrokenSeconds);   // three glowing shields circle you
			p.Message(MessageHud.MessageType.Center, full ? "Unbroken!" : "Unbroken");
			if (_unbrokenIcon == null) _unbrokenIcon = LegendaryLoot.Weathering.LoadOverride(UnbrokenIcon, 0, quiet: true);
			string what = $"{(full ? UnbrokenFull : UnbrokenHalf):0}% less damage taken, every block is a parry" +
			              (full ? $", enemies within {UnbrokenTauntRange:0} m turn on you" : "") + $"; ends with a shield slam ({UnbrokenSeconds:0} s).";
			ClassAbility.ShowIcon(p, "Unbroken", what, UnbrokenSeconds, _unbrokenIcon != null ? _unbrokenIcon : SideIcon());
		}

		private const string UnbrokenIcon = "unbroken.png";   // textures folder: the buff icon while Unbroken runs
		private static Sprite _unbrokenIcon;

		/// <summary>Until unbroken.png is there: Unbroken's own icon (talents/W-B-ability.png), else the Shieldwall side's (W-B.png).</summary>
		private static Sprite SideIcon() => TalentScreen.AbilityIconFor("W", 1) ?? LegendaryLoot.Weathering.LoadOverride(System.IO.Path.Combine("talents", "W-B.png"), 0, quiet: true);

		private static void TickUnbroken(Player p)
		{
			if (!_unbroken) return;
			if (p.IsDead()) { _unbroken = false; BodyShimmer.Stop(p); OrbitShields.Stop(p); return; }
			if (_unbrokenFull && Time.time >= _nextTaunt)
			{
				_nextTaunt = Time.time + 1f;
				WarriorEffects.Taunt(p, UnbrokenTauntRange);
			}
			if (Time.time < _unbrokenEnd) return;
			_unbroken = false;
			// The shield slam.
			Fx.Broadcast(SlamFx, p.transform.position, 1f);
			Fx.Broadcast(SlamSound, p.transform.position, 1f);
			foreach (Character c in Areas.EnemiesNear(p, p.transform.position, SlamRange))
				if (!c.IsBoss()) Areas.HitOne(p, c, new HitData.DamageTypes(), p.transform.position, 1f, Skills.SkillType.Blocking);
		}

		// ---------- hooks ----------

		[HarmonyPatch(typeof(Player), nameof(Player.Update))]
		private static class Patch_Tick
		{
			private static void Postfix(Player __instance)
			{
				if (__instance != Player.m_localPlayer) return;
				try
				{
					TickBlitz(__instance);
					TickUnbroken(__instance);
				}
				catch (System.Exception e) { Plugin.Debug($"[Warrior] {e.Message}"); StopBlitz(); }
			}
		}

		/// <summary>Blitz roots you: no moving, attacking, blocking, jumping or dodging while it runs.</summary>
		[HarmonyPatch(typeof(Player), nameof(Player.SetControls))]
		private static class Patch_Root
		{
			private static void Prefix(Player __instance, ref Vector3 movedir, ref bool attack, ref bool attackHold, ref bool secondaryAttack,
				ref bool secondaryAttackHold, ref bool block, ref bool blockHold, ref bool jump, ref bool run, ref bool autoRun, ref bool dodge)
			{
				if (!Blitzing || __instance != Player.m_localPlayer) return;
				movedir = Vector3.zero;
				attack = attackHold = secondaryAttack = secondaryAttackHold = block = blockHold = jump = run = autoRun = dodge = false;
			}
		}

		/// <summary>
		/// Blitz's swings are only animations: their "the blade lands" moments must not set off a real attack (the last
		/// attack the game remembers would hit again at full strength on every swing). Blitz deals its own hits.
		/// </summary>
		[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.OnAttackTrigger))]
		private static class Patch_NoVanillaHit
		{
			private static bool Prefix(Humanoid __instance) => !(Blitzing && __instance == Player.m_localPlayer);
		}

		/// <summary>Blitz's swings play fast (the game's attack speed handling leaves the animator alone outside attacks).</summary>
		[HarmonyPatch(typeof(CharacterAnimEvent), nameof(CharacterAnimEvent.CustomFixedUpdate))]
		private static class Patch_AnimSpeed
		{
			private static bool _sped;

			private static void Postfix(CharacterAnimEvent __instance)
			{
				if (__instance.m_character != Player.m_localPlayer || __instance.m_animator == null) return;
				if (Blitzing)
				{
					__instance.m_animator.speed = BlitzAnimSpeed;
					_sped = true;
				}
				else if (_sped)
				{
					__instance.m_animator.speed = 1f;
					_sped = false;
				}
			}
		}
	}
}
