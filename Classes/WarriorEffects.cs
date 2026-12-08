using System.Collections.Generic;
using HarmonyLib;
using LegendaryLoot.Effects;
using LegendaryLoot.Powers;
using UnityEngine;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// The Warrior's talent-only keys (the rest are the usual gear keys: ModifyArmor, ModifyBlockPower,
	/// ModifyBlockStaminaUse, IncreaseHealth, IncreaseStamina, ModifyStaminaRegen, CritChance, CritDamage...):
	///   MeleeDamage %         melee hits (swords, axes, clubs, polearms, knives, spear thrusts, fists)
	///   TwoHandedDamage %     hits with a two-handed weapon
	///   TwoHandedSpeed %      two-handed weapons attack faster (Powers/AttackSpeed.cs)
	///   MeleeStaminaUse %     melee attacks cost less stamina
	///   MeleeHeal / TwoHandedHeal   health back per melee hit (two-handed hits use the second)
	///   Sunder %              your hits make the enemy take this much more from you for 5 s, stacking 3 times
	///   Momentum %            each hit in a combo deals this much more than the last (up to 5 steps)
	///   CombatStaminaRegen %  stamina regenerates faster in combat (you hit or were hit in the last 5 s)
	///   BlockReflect %        blocking sends this share of the blocked damage back at the attacker
	///   IronWill %            take less damage while above half health
	///   Guardian %            other players within 10 m take less damage (they need the mod too)
	///   WrathGain %           more Wrath (the Warrior's resource: with the abilities, later)
	/// Only the local player's own talents count.
	/// </summary>
	public static class WarriorEffects
	{
		public const float SunderSeconds = 5f, MomentumGap = 2.5f, CombatSeconds = 5f, GuardianRange = 10f;
		public const int SunderStacks = 3, MomentumSteps = 5;
		private const string GuardianKey = "LLA_guardian"; // on the Warrior's player: the Guardian % (0 = none)

		private static float Stat(string key) => PlayerStats.Get(Player.m_localPlayer, key);

		public static bool IsMelee(Skills.SkillType s) =>
			s == Skills.SkillType.Swords || s == Skills.SkillType.Axes || s == Skills.SkillType.Clubs || s == Skills.SkillType.Polearms ||
			s == Skills.SkillType.Knives || s == Skills.SkillType.Spears || s == Skills.SkillType.Unarmed;

		public static bool IsTwoHanded(ItemDrop.ItemData w) =>
			w != null && (w.m_shared.m_itemType == ItemDrop.ItemData.ItemType.TwoHandedWeapon ||
			              w.m_shared.m_itemType == ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft);

		/// <summary>True while you're in a fight: you hit something or were hit in the last 5 seconds.</summary>
		public static bool InCombat => Time.time - _lastCombat < CombatSeconds;
		private static float _lastCombat = -100f;

		// ---------- your hits ----------

		private class SunderMark { public int Stacks; public float Until; }
		private static readonly Dictionary<ZDOID, SunderMark> Sundered = new Dictionary<ZDOID, SunderMark>();
		private static int _combo, _lastAttackId;
		private static float _lastComboHit = -100f;

		[HarmonyPatch(typeof(Character), nameof(Character.Damage))]
		private static class Patch_Damage
		{
			private static void Prefix(Character __instance, HitData hit)
			{
				Player self = Player.m_localPlayer;
				if (hit == null || self == null || __instance == self || !ClassSystem.Enabled) return;
				if (hit.GetAttacker() != self) return;
				if (__instance.IsPlayer() || HunterPet.IsAnyPet(__instance)) return;
				_lastCombat = Time.time;
				if (!IsMelee(hit.m_skill) || Projectiles.InHit) return; // melee only: not thrown spears or arrows

				ItemDrop.ItemData w = self.GetCurrentWeapon();
				bool twoHanded = IsTwoHanded(w);
				float pct = Stat("MeleeDamage");
				if (twoHanded) pct += Stat("TwoHandedDamage");

				// Momentum: each new swing that lands within 2.5 s of the last adds a step.
				float step = Stat("Momentum");
				if (step > 0f)
				{
					Attack a = self.m_currentAttack;
					int id = a != null ? a.GetHashCode() : 0;
					if (id != _lastAttackId)
					{
						_combo = Time.time - _lastComboHit <= MomentumGap ? Mathf.Min(_combo + 1, MomentumSteps) : 0;
						_lastAttackId = id;
					}
					_lastComboHit = Time.time;
					pct += step * _combo;
				}

				// Sunder: the stacks already on it count for this hit; then this hit adds one.
				float sunder = Stat("Sunder");
				if (sunder > 0f)
				{
					ZDOID zid = __instance.GetZDOID();
					if (!Sundered.TryGetValue(zid, out SunderMark m) || Time.time > m.Until) m = new SunderMark();
					pct += sunder * m.Stacks;
					m.Stacks = Mathf.Min(m.Stacks + 1, SunderStacks);
					m.Until = Time.time + SunderSeconds;
					if (Sundered.Count > 100) Sundered.Clear();
					Sundered[zid] = m;
				}

				if (pct != 0f) hit.m_damage.Modify(1f + pct / 100f);

				// Bloodlust: health back per hit.
				float heal = twoHanded ? Stat("TwoHandedHeal") : 0f;
				if (heal <= 0f) heal = Stat("MeleeHeal");
				if (heal > 0f && !__instance.IsDead()) self.Heal(heal, true);
			}
		}

		// ---------- stamina ----------

		[HarmonyPatch(typeof(Attack), nameof(Attack.GetAttackStamina))]
		private static class Patch_AttackStamina
		{
			private static void Postfix(Attack __instance, ref float __result)
			{
				if (!ClassSystem.Enabled || __instance.m_character != Player.m_localPlayer || __instance.m_weapon == null) return;
				if (__instance.m_attackType == Attack.AttackType.Projectile || !IsMelee(__instance.m_weapon.m_shared.m_skillType)) return;
				float less = Stat("MeleeStaminaUse");
				if (less > 0f) __result *= Mathf.Max(0f, 1f - less / 100f);
			}
		}

		[HarmonyPatch(typeof(SEMan), nameof(SEMan.ModifyStaminaRegen))]
		private static class Patch_StaminaRegen
		{
			private static void Postfix(SEMan __instance, ref float staminaMultiplier)
			{
				if (!ClassSystem.Enabled || __instance.m_character != Player.m_localPlayer || !InCombat) return;
				float more = Stat("CombatStaminaRegen");
				if (more > 0f) staminaMultiplier *= 1f + more / 100f;
			}
		}

		// ---------- blocking: Retaliation ----------

		[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.BlockAttack))]
		private static class Patch_Block
		{
			private static void Prefix(Humanoid __instance, HitData hit, out float __state) =>
				__state = __instance == Player.m_localPlayer && hit != null ? hit.GetTotalDamage() : -1f;

			private static void Postfix(Humanoid __instance, HitData hit, Character attacker, bool __result, float __state)
			{
				if (!__result || __state < 0f || attacker == null || attacker.IsDead() || attacker.IsPlayer() || !ClassSystem.Enabled) return;
				float reflect = Stat("BlockReflect");
				if (reflect <= 0f) return;
				float blocked = __state - hit.GetTotalDamage();
				if (blocked <= 0f) return;
				var back = new HitData
				{
					m_point = attacker.GetCenterPoint(),
					m_dir = (attacker.transform.position - __instance.transform.position).normalized,
					m_attacker = __instance.GetZDOID(),
					m_hitType = HitData.HitType.Undefined,
				};
				back.m_damage.m_damage = blocked * reflect / 100f; // straight damage: no armor or resistances
				attacker.Damage(back);
			}
		}

		// ---------- damage you take: Iron Will, Guardian ----------

		[HarmonyPatch(typeof(Character), nameof(Character.RPC_Damage))]
		private static class Patch_Taken
		{
			private static void Prefix(Character __instance, HitData hit)
			{
				if (!(__instance is Player p) || p != Player.m_localPlayer || hit == null || hit.GetAttacker() == p) return;
				_lastCombat = Time.time;
				float less = 0f;
				if (ClassSystem.Enabled)
				{
					float iron = Stat("IronWill");
					if (iron > 0f && p.GetHealth() > p.GetMaxHealth() * 0.5f) less += iron;
				}
				less += GuardianNear(p);
				if (less > 0f) hit.m_damage.Modify(Mathf.Max(0.1f, 1f - less / 100f));
			}
		}

		/// <summary>The best Guardian % among other players within 10 m.</summary>
		private static float GuardianNear(Player me)
		{
			float best = 0f;
			foreach (Player other in Player.GetAllPlayers())
			{
				if (other == null || other == me || other.IsDead() || other.m_nview == null || !other.m_nview.IsValid()) continue;
				float g = other.m_nview.GetZDO().GetFloat(GuardianKey);
				if (g > best && Vector3.Distance(other.transform.position, me.transform.position) <= GuardianRange) best = g;
			}
			return best;
		}

		/// <summary>Your Guardian % goes on your player, so the players near you can read it.</summary>
		[HarmonyPatch(typeof(Player), nameof(Player.Update))]
		private static class Patch_GuardianFlag
		{
			private static float _next;

			private static void Postfix(Player __instance)
			{
				if (__instance != Player.m_localPlayer || Time.time < _next || __instance.m_nview == null || !__instance.m_nview.IsValid()) return;
				_next = Time.time + 1f;
				float g = ClassSystem.Enabled ? Stat("Guardian") : 0f;
				ZDO zdo = __instance.m_nview.GetZDO();
				if (!Mathf.Approximately(zdo.GetFloat(GuardianKey), g)) zdo.Set(GuardianKey, g);
			}
		}
	}
}
