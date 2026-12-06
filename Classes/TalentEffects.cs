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
	///   LongShot %          max bonus: +1% per 2 m to the target (bows and crossbows)
	///   StaggeredCritChance crit chance vs staggered enemies (Powers/Crits.cs)
	///   ClawsCritChance / ClawsCritDamage   crit with knives, axes or fists (Powers/Crits.cs)
	///   ProjectileSpeed %   arrows and bolts fly faster     RangedStaminaUse %   less stamina for bows and crossbows
	///   SpearThrowStamina % less stamina to throw a spear   KillRhythm           stamina back on a projectile kill
	///   ArmorPercent %      more armor                      FoodDuration %       food stays full for longer
	///   ForagerYield %      more berries, mushrooms and thistle when you pick them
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

				float pct = 0f;
				if (IsRanged(hit.m_skill))
				{
					pct += Stat("RangedDamage");
					float longShot = Stat("LongShot");
					if (longShot > 0f)
						pct += Mathf.Min(longShot, Vector3.Distance(self.transform.position, __instance.transform.position) / 2f);
					_lastShotTarget = __instance.GetZDOID();
					_lastShotTime = Time.time;
				}
				else if (hit.m_skill == Skills.SkillType.Spears) pct += Stat("SpearDamage");
				if (pct > 0f) hit.m_damage.Modify(1f + pct / 100f);
			}
		}

		/// <summary>Kill Rhythm: a creature you just shot died (called from the class XP kill message).</summary>
		public static void Killed(Vector3 pos)
		{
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
		/// Trail Rations: a food you eat starts with more time on it (its full burn time + the bonus). Food stays at full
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
