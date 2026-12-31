using HarmonyLib;
using LegendaryLoot.Core;
using LegendaryLoot.Effects;
using UnityEngine;

namespace LegendaryLoot.Powers
{
	/// <summary>
	/// Attack speed, bow draw speed and crossbow reload speed for the local player.
	///  - Attack speed (Attack Speed affix, Uniques, the "attackSpeed" buff) plays attack animations faster.
	///    Hits land on animation events, so the hits come faster too.
	///  - Draw speed (Quick Draw, plus attack speed on bows) fills the bow's draw sooner.
	///  - Reload speed (Quick Draw, plus attack speed on crossbows) shortens the crossbow's reload.
	/// Other players see your swing at normal speed; the timing that matters (hits, damage) is on your game.
	/// </summary>
	public static class AttackSpeed
	{
		private const float MaxBonus = 100f; // never more than double speed

		/// <summary>Points of skill past 100 that count for one percent of speed (or block power).</summary>
		public const float PointsPerPercent = 5f;

		/// <summary>
		/// Skill mastery: vanilla stops a skill's effect at 100, but +skill gear can push the level past it.
		/// Every 5 points over 100 give 1% (counted smoothly, so 103 gives 0.6%).
		/// </summary>
		public static float MasteryBonus(Player p, Skills.SkillType skill)
		{
			if (p == null || skill == Skills.SkillType.None) return 0f;
			float level = p.GetSkills().GetSkillLevel(skill);
			return Mathf.Max(0f, level - 100f) / PointsPerPercent;
		}

		private static Skills.SkillType WeaponSkill(Player p)
		{
			ItemDrop.ItemData w = p.GetCurrentWeapon();
			return w != null ? w.m_shared.m_skillType : Skills.SkillType.Unarmed;
		}

		private static bool IsRanged(Skills.SkillType s) => s == Skills.SkillType.Bows || s == Skills.SkillType.Crossbows;

		/// <summary>Percent faster attacks from gear, buffs and weapon mastery (melee, unarmed and magic).</summary>
		public static float AttackBonus(Player p)
		{
			if (p == null) return 0f;
			Skills.SkillType skill = WeaponSkill(p);
			float mastery = IsRanged(skill) ? 0f : MasteryBonus(p, skill);
			float spear = skill == Skills.SkillType.Spears ? Buffs.Get("spearSpeed") : 0f; // Hawkeye (Hunter ability)
			float twoHanded = LegendaryLoot.Classes.WarriorEffects.IsTwoHanded(p.GetCurrentWeapon()) ? PlayerStats.Get(p, "TwoHandedSpeed") : 0f; // Warrior
			float cast = skill == Skills.SkillType.ElementalMagic ? PlayerStats.Get(p, "CastSpeed") + Buffs.Get("castSpeed") : 0f; // Mage
			ItemDrop.ItemData held = p.GetCurrentWeapon();
			float dualKnives = held != null && skill == Skills.SkillType.Knives && held.m_shared.m_itemType == ItemDrop.ItemData.ItemType.TwoHandedWeapon
				? PlayerStats.Get(p, "DualKnifeSpeed") : 0f; // Rogue: Twin Fangs
			return Mathf.Clamp(PlayerStats.Get(p, "ModifyAttackSpeed") + Buffs.Get("attackSpeed") + Buffs.Get("frenzy") + spear + twoHanded + cast + dualKnives + mastery, -50f, MaxBonus);
		}

		/// <summary>Percent faster bow draw and crossbow reload: Quick Draw, attack speed and bow/crossbow mastery.</summary>
		public static float DrawBonus(Player p)
		{
			if (p == null) return 0f;
			Skills.SkillType skill = WeaponSkill(p);
			float mastery = IsRanged(skill) ? MasteryBonus(p, skill) : 0f;
			return Mathf.Clamp(PlayerStats.Get(p, "QuickDraw") + Buffs.Get("drawSpeed") + AttackBonus(p) + mastery, -50f, MaxBonus);
		}

		private static float _lastSet = -1f, _base = 1f;

		/// <summary>lla-speed: log each swing-speed change (who changed it and what LLA did).</summary>
		public static bool Trace;
		private static float _traceLast = -1f;

		/// <summary>Where the attack speed bonus comes from, for lla-speed.</summary>
		public static System.Collections.Generic.IEnumerable<string> Breakdown(Player p)
		{
			Skills.SkillType skill = WeaponSkill(p);
			ItemDrop.ItemData w = p.GetCurrentWeapon();
			yield return $"Weapon: {(w != null ? Localization.instance.Localize(w.m_shared.m_name) + " (" + (w.m_dropPrefab != null ? w.m_dropPrefab.name : "?") + ", " + w.m_shared.m_itemType + ")" : "none")}, skill {skill} {p.GetSkills().GetSkillLevel(skill):0.#}";
			yield return $"Attack Speed affixes (all worn items): {PlayerStats.Get(p, "ModifyAttackSpeed"):0.#}%";
			foreach (ItemDrop.ItemData i in PlayerStats.EquippedItems(p))
			{
				float v = 0f;
				LegendaryLoot.Core.MagicItem magic = i.GetMagic();
				if (magic != null) foreach (var a in magic.Affixes) if (a.Id == "ModifyAttackSpeed") v += a.Value;
				if (v != 0f) yield return $"   {Localization.instance.Localize(i.m_shared.m_name)}: {v:0.#}%";
			}
			yield return $"Buffs: attackSpeed {Buffs.Get("attackSpeed"):0.#}%, frenzy {Buffs.Get("frenzy"):0.#}%, spearSpeed {Buffs.Get("spearSpeed"):0.#}%, castSpeed {Buffs.Get("castSpeed"):0.#}%";
			yield return $"Class: two-handed {(LegendaryLoot.Classes.WarriorEffects.IsTwoHanded(w) ? PlayerStats.Get(p, "TwoHandedSpeed") : 0f):0.#}%, cast {PlayerStats.Get(p, "CastSpeed"):0.#}%, dual knives {PlayerStats.Get(p, "DualKnifeSpeed"):0.#}%";
			yield return $"Mastery (skill over 100): {(IsRanged(skill) ? 0f : MasteryBonus(p, skill)):0.#}%";
			yield return $"Total: {AttackBonus(p):0.#}% faster";
		}

		/// <summary>
		/// Attack speed scales the swing at two moments only: when an attack starts, and when the attack's own animation
		/// sets a new speed (its Speed events). It never reacts to other speed changes: other mods (WackysDatabase's
		/// per-item attack speed, in Savheim) scale the speed whenever it changes too, and two mods that both react
		/// to every change multiply each other every frame (a battleaxe ran ~3x as fast).
		/// </summary>
		[HarmonyPatch(typeof(CharacterAnimEvent), nameof(CharacterAnimEvent.CustomFixedUpdate))]
		private static class Patch_AnimSpeed
		{
			private static bool _wasAttacking;

			private static void Postfix(CharacterAnimEvent __instance)
			{
				Player p = Player.m_localPlayer;
				if (p == null || __instance.m_character != p || __instance.m_animator == null) return;
				if (Trace)
				{
					float sp = __instance.m_animator.speed;
					if (Mathf.Abs(sp - _traceLast) > 0.0001f)
					{
						Plugin.Log.LogInfo($"[lla-speed] {Time.time:0.00}s animator speed {_traceLast:0.###} -> {sp:0.###} (attacking {p.InAttack()}, pause {__instance.m_pauseTimer > 0f})");
						_traceLast = sp;
					}
				}
				bool attacking = p.InAttack();
				if (!attacking)
				{
					// The attack ended: undo our speed-up if it's still there (between combo swings the game waits until
					// you can move before it resets the speed, and the next swing would scale it again).
					if (_wasAttacking && _lastSet > 0f && Mathf.Abs(__instance.m_animator.speed - _lastSet) < 0.0001f) __instance.m_animator.speed = _base;
					_lastSet = -1f;
					_wasAttacking = false;
					return;
				}
				if (_wasAttacking || __instance.m_pauseTimer > 0f) return;
				_wasAttacking = true;   // the attack just started: scale it once
				Scale(__instance.m_animator.speed, s => __instance.m_animator.speed = s, p, "attack start");
			}
		}

		/// <summary>The attack animation's own speed changes (vanilla Speed events) get the bonus as they are set.</summary>
		[HarmonyPatch(typeof(CharacterAnimEvent), nameof(CharacterAnimEvent.Speed))]
		private static class Patch_SpeedEvent
		{
			private static void Prefix(CharacterAnimEvent __instance, ref float speedScale)
			{
				Player p = Player.m_localPlayer;
				if (p == null || __instance.m_character != p || !p.InAttack()) return;
				float scaled = speedScale;
				Scale(speedScale, s => scaled = s, p, "speed event");
				speedScale = scaled;
			}
		}

		private static void Scale(float current, System.Action<float> set, Player p, string why)
		{
			float bonus = AttackBonus(p);
			if (Mathf.Abs(bonus) < 0.01f) { _base = current; _lastSet = current; return; }
			_base = current;
			_lastSet = current * (1f + bonus / 100f);
			set(_lastSet);
			if (Trace) { Plugin.Log.LogInfo($"[lla-speed] {Time.time:0.00}s LLA ({why}): {current:0.###} x {1f + bonus / 100f:0.###} = {_lastSet:0.###}"); _traceLast = _lastSet; }
		}

		/// <summary>Bow draw: the draw fills faster.</summary>
		[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.GetAttackDrawPercentage))]
		private static class Patch_Draw
		{
			private static void Postfix(Humanoid __instance, ref float __result)
			{
				if (__result <= 0f || __result >= 1f || __instance != Player.m_localPlayer) return;
				float bonus = DrawBonus((Player)__instance);
				if (Mathf.Abs(bonus) < 0.01f) return;
				__result = Mathf.Clamp01(__result * (1f + bonus / 100f));
			}
		}

		/// <summary>Crossbow reload: the reload finishes sooner.</summary>
		[HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetWeaponLoadingTime))]
		private static class Patch_Reload
		{
			private static void Postfix(ItemDrop.ItemData __instance, ref float __result)
			{
				Player p = Player.m_localPlayer;
				if (p == null || __result <= 0f || !p.IsItemEquiped(__instance)) return;
				float bonus = DrawBonus(p);
				if (Mathf.Abs(bonus) < 0.01f) return;
				__result /= 1f + bonus / 100f;
			}
		}
	}
}
