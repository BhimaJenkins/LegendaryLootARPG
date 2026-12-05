using System;
using HarmonyLib;
using LegendaryLoot.Core;
using LegendaryLoot.Data;
using LegendaryLoot.Effects;
using UnityEngine;

namespace LegendaryLoot.Powers
{
	/// <summary>
	/// Hraesvelgr's Wings (cape): press jump in the air for a second jump. Keep holding jump after it and you glide
	/// (a slow fall, keeping your speed). Let go mid-glide and you dive. While worn you never take fall damage, and the
	/// cape's own slow fall (Feather Cape, or any mod's feather-fall cape) is switched off. Landing from 8 m or higher
	/// (dive or not) blasts every enemy around you for 50% to 150% of your weapon's damage, by how far you fell (full at
	/// 15 m): on flat ground it can't be spammed. Landing while still gliding is soft: no blast. uniques.yml values.
	/// </summary>
	public static class HraesvelgrsWings
	{
		public const string Id = "HraesvelgrsWings";

		private enum State { None, Jumped, Gliding, Diving }

		private static State _state;
		private static bool _doubleUsed;
		private static float _diveStartY;
		private static float _topY = float.MinValue;   // the highest point of this time in the air
		private static float _airSince = -1f;
		private static bool _jumpWasDown;

		private static UniqueDef _def;
		private static UniqueDef Def
		{
			get
			{
				if (_def != null && DataStore.Uniques.Contains(_def)) return _def;
				_def = null;
				foreach (UniqueDef u in DataStore.Uniques) if (u.Id == Id) { _def = u; break; }
				return _def;
			}
		}

		private static float V(string key, float fallback) => Def?.Value(key, fallback) ?? fallback;

		[HarmonyPatch(typeof(Game), nameof(Game.Start))]
		private static class Patch_Register
		{
			private static void Postfix() => UniqueEffects.Register(Id);
		}

		private static bool Wearing(Player p)
		{
			foreach (ItemDrop.ItemData item in PlayerStats.EquippedItems(p))
			{
				MagicItem m = item.GetMagic();
				if (m != null && m.IsUnique && m.UniqueId == Id) return true;
			}
			return false;
		}

		private static bool JumpHeld() => ZInput.GetButton("Jump") || ZInput.GetButton("JoyJump");

		private static void Reset()
		{
			_topY = float.MinValue;
			_state = State.None;
			_doubleUsed = false;
			_airSince = -1f;
		}

		/// <summary>Input (pressed / held) is read every frame; physics changes happen in FixedUpdate below.</summary>
		[HarmonyPatch(typeof(Player), "Update")]
		private static class Patch_Input
		{
			private static void Postfix(Player __instance)
			{
				if (__instance != Player.m_localPlayer) return;
				try { Input(__instance); }
				catch (Exception ex) { Plugin.Log.LogWarning($"Hraesvelgr's Wings: {ex.Message}"); }
			}
		}

		private static void Input(Player p)
		{
			bool held = JumpHeld() && p.TakeInput();
			bool pressed = held && !_jumpWasDown;
			_jumpWasDown = held;

			if (!Wearing(p) || p.IsDead() || p.InLiquidSwimDepth() || p.IsAttached() || p.InDebugFlyMode())
			{
				Reset();
				return;
			}
			if (p.IsOnGround())
			{
				if (_airSince >= 0f && _topY > float.MinValue)
				{
					float drop = Mathf.Max(0f, _topY - p.transform.position.y);
					if (drop >= V("minHeight", 8f)) Land(p, drop);   // dives too: no blasts on flat ground
				}
				Reset();
				return;
			}
			if (_airSince < 0f) _airSince = Time.time;
			_topY = Mathf.Max(_topY, p.transform.position.y);

			switch (_state)
			{
				case State.None:
					// The second jump: a fresh press once you've left the ground (the first jump's own press doesn't count).
					if (pressed && !_doubleUsed && Time.time - _airSince > 0.1f) DoubleJump(p);
					// After the second jump, holding jump again while falling starts a glide.
					else if (_doubleUsed && held && p.m_body != null && p.m_body.linearVelocity.y < 0f) _state = State.Gliding;
					break;
				case State.Jumped:
					if (held && p.m_body != null && p.m_body.linearVelocity.y < 0f) _state = State.Gliding;
					else if (!held && p.m_body != null && p.m_body.linearVelocity.y < 0f) _state = State.None;   // didn't glide
					break;
				case State.Gliding:
					if (!held) Dive(p);
					break;
			}
		}

		private static void DoubleJump(Player p)
		{
			float stamina = p.m_jumpStaminaUsage * Mathf.Max(0f, V("stamina", 100f)) / 100f;
			if (!p.HaveStamina(stamina))
			{
				Hud.instance?.StaminaBarEmptyFlash();
				return;
			}
			p.UseStamina(stamina);
			Vector3 vel = p.m_body != null ? p.m_body.linearVelocity : Vector3.zero;
			vel.y = p.m_jumpForce * Mathf.Max(0.1f, V("jump", 100f)) / 100f;
			p.ForceJump(vel, true);
			_doubleUsed = true;
			_state = State.Jumped;
		}

		private static void Dive(Player p)
		{
			_state = State.Diving;
			_diveStartY = p.transform.position.y;
		}

		/// <summary>Glide: a slow fall with speed kept. Dive: a fast fall. Neither ever deals fall damage.</summary>
		[HarmonyPatch(typeof(Player), "FixedUpdate")]
		private static class Patch_Physics
		{
			private static void Postfix(Player __instance)
			{
				if (__instance != Player.m_localPlayer || !WornNow(__instance)) return;
				// No fall damage while worn, from any fall: the fall is measured from here each step.
				__instance.m_maxAirAltitude = __instance.transform.position.y;
				if (_state == State.None || _state == State.Jumped) return;
				Rigidbody body = __instance.m_body;
				if (body == null) return;
				Vector3 vel = body.linearVelocity;
				if (_state == State.Gliding)
				{
					float fall = Mathf.Max(0.5f, V("glideFall", 2.5f));
					if (vel.y < -fall) vel.y = -fall;
					// Glide forward where you're steering (or facing), at about running speed.
					Vector3 dir = __instance.m_moveDir.sqrMagnitude > 0.01f ? __instance.m_moveDir : __instance.transform.forward;
					dir.y = 0f;
					dir.Normalize();
					Vector3 flat = new Vector3(vel.x, 0f, vel.z);
					flat = Vector3.MoveTowards(flat, dir * Mathf.Max(0f, V("glideSpeed", 8f)), 12f * Time.fixedDeltaTime);
					vel.x = flat.x;
					vel.z = flat.z;
				}
				else if (_state == State.Diving)
				{
					float dive = Mathf.Max(5f, V("diveSpeed", 20f));
					if (vel.y > -dive) vel.y = Mathf.MoveTowards(vel.y, -dive, 60f * Time.fixedDeltaTime);
				}
				body.linearVelocity = vel;
			}
		}

		/// <summary>The slam: a chance to blast enemies around you for 50% to 150% of your weapon's damage, by the drop.</summary>
		private static void Land(Player p, float height)
		{
			p.m_maxAirAltitude = p.transform.position.y;
			if (UnityEngine.Random.value * 100f >= V("chance", 100f)) return;
			// minDamage at minHeight, rising to maxDamage at fullHeight.
			float min = Mathf.Max(0f, V("minHeight", 8f));
			float full = Mathf.Max(min + 0.1f, V("fullHeight", 15f));
			float t = Mathf.Clamp01((height - min) / (full - min));
			float mult = Mathf.Lerp(V("minDamage", 50f), V("maxDamage", 150f), t) / 100f;

			ItemDrop.ItemData weapon = p.GetCurrentWeapon();
			HitData.DamageTypes damage = weapon != null ? weapon.GetDamage() : new HitData.DamageTypes { m_blunt = 10f };
			damage.Modify(mult);
			Skills.SkillType skill = weapon != null ? weapon.m_shared.m_skillType : Skills.SkillType.Unarmed;
			float radius = Mathf.Max(1f, V("radius", 5f)) * Mathf.Lerp(1f, 1.5f, t);

			Areas.Nova(p, p.transform.position, radius, damage, 1f, "fx_unstablelavarock_explosion", skill, "sfx_bombdynamite_explosion");
			Plugin.Debug($"[Hraesvelgr's Wings] Slam after {height:0.0} m: {mult * 100f:0}% weapon damage, radius {radius:0.0} m.");
		}

		// ---------- wearing it ----------

		private static int _wornFrame = -1;
		private static bool _worn;

		/// <summary>True while this player wears the Wings (checked once a frame).</summary>
		public static bool IsWorn(Player p) => p != null && p == Player.m_localPlayer && WornNow(p);

		private static bool WornNow(Player p)
		{
			if (Time.frameCount == _wornFrame) return _worn;
			_wornFrame = Time.frameCount;
			_worn = p != null && Wearing(p);
			return _worn;
		}

		/// <summary>
		/// Feather fall off while worn: a cape's slow fall (vanilla's Feather Cape, and other mods' capes built the same
		/// way) caps the fall speed in its status effect. That cap is skipped for the wearer; the rest of the effect stays.
		/// </summary>
		[HarmonyPatch(typeof(SE_Stats), nameof(SE_Stats.ModifyWalkVelocity))]
		private static class Patch_NoFeatherFall
		{
			private static void Prefix(SE_Stats __instance, out float __state)
			{
				__state = -1f;
				if (__instance.m_maxMaxFallSpeed <= 0f) return;
				Player p = __instance.m_character as Player;
				if (p == null || p != Player.m_localPlayer || !WornNow(p)) return;
				__state = __instance.m_maxMaxFallSpeed;
				__instance.m_maxMaxFallSpeed = 0f;
			}

			private static Exception Finalizer(Exception __exception, SE_Stats __instance, float __state)
			{
				if (__state >= 0f) __instance.m_maxMaxFallSpeed = __state;
				return __exception;
			}
		}
	}
}
