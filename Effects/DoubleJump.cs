using System;
using HarmonyLib;
using UnityEngine;

namespace LegendaryLoot.Effects
{
	/// <summary>
	/// Double Jump affix (legs and capes): press jump again in the air for a second jump, once per time in the air.
	/// It costs a normal jump's stamina. Hraesvelgr's Wings has its own double jump, so this one waits while it's worn.
	/// </summary>
	public static class DoubleJump
	{
		private const string Id = "DoubleJump";
		private static bool _used, _wasDown;
		private static float _airSince = -1f;

		private static bool JumpHeld() => ZInput.GetButton("Jump") || ZInput.GetButton("JoyJump");

		[HarmonyPatch(typeof(Player), "Update")]
		private static class Patch_Input
		{
			private static void Postfix(Player __instance)
			{
				if (__instance != Player.m_localPlayer) return;
				try { Tick(__instance); }
				catch (Exception ex) { Plugin.Log.LogWarning($"Double Jump: {ex.Message}"); }
			}
		}

		private static void Tick(Player p)
		{
			bool held = JumpHeld() && p.TakeInput();
			bool pressed = held && !_wasDown;
			_wasDown = held;

			if (p.IsOnGround() || p.IsDead() || p.InLiquidSwimDepth() || p.IsAttached() || p.InDebugFlyMode())
			{
				_used = false;
				_airSince = -1f;
				return;
			}
			if (_airSince < 0f) _airSince = Time.time;
			// A fresh press once you've left the ground (the first jump's own press doesn't count).
			if (!pressed || _used || Time.time - _airSince <= 0.1f) return;
			if (!PlayerStats.Has(p, Id) || Powers.HraesvelgrsWings.IsWorn(p)) return;

			float stamina = p.m_jumpStaminaUsage;
			if (!p.HaveStamina(stamina))
			{
				Hud.instance?.StaminaBarEmptyFlash();
				return;
			}
			p.UseStamina(stamina);
			Vector3 vel = p.m_body != null ? p.m_body.linearVelocity : Vector3.zero;
			vel.y = p.m_jumpForce;
			p.ForceJump(vel, true);
			_used = true;
		}
	}
}
