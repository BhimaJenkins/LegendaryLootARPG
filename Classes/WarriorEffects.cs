using System.Collections.Generic;
using HarmonyLib;
using LegendaryLoot.Effects;
using LegendaryLoot.Powers;
using UnityEngine;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// The Warrior's talent-only keys (the rest are the usual gear keys: ModifyBlockStaminaUse, IncreaseHealth,
	/// IncreaseStamina, ModifyStaminaRegen, CritChance, CritDamage...):
	///   TalentArmor           flat armor                      TalentBlockPower %   block armor of what you block with
	///   TwoHandedBlock %      two-handed weapons: more block armor and parry bonus (Giant's Grip)
	///   BlockImmovable        no knockback or stagger while blocking
	///   ParryWindow %         a longer parry window (the game's is a quarter second)
	///   MeleeDamage %         melee hits (swords, axes, clubs, polearms, knives, spear thrusts, fists)
	///   TwoHandedDamage %     hits with a two-handed weapon
	///   TwoHandedSpeed %      two-handed weapons attack faster (Powers/AttackSpeed.cs)
	///   MeleeStaminaUse %     melee attacks cost less stamina
	///   MeleeHeal / TwoHandedHeal   health back per melee hit (two-handed hits use the second)
	///   Sunder %              your hits make the enemy take this much more from you for 5 s, stacking 3 times
	///   Momentum %            each melee hit: this much movement speed for 5 s, stacking 3 times (orange swirl)
	///   CombatStaminaRegen %  stamina regenerates faster in combat (you hit or were hit in the last 5 s)
	///   BlockReflect %        blocking sends this share of the blocked damage back at the attacker
	///   IronWill %            take less damage while above half health
	///   Guardian %            other players within 10 m take less damage (they need the mod too)
	///   WrathGain %           more Wrath (the Warrior's resource: with the abilities, later)
	/// Majors:
	///   Rampage %             each kill: this much more damage for 10 s, stacking 5 times
	///   ExecuteBonus %        more damage to enemies below 30% health (Executioner)
	///   BattleCry %           a melee heavy attack roars: enemies within 6 m stagger, you deal this much more for 8 s (45 s)
	///   Warlord %             every 4th melee swing that lands sends a shockwave: this % of the hit to enemies in a 4 m, 90° cone ahead
	///   Counterblow %         after a parry, your next hit deals this much more (within 5 s)
	///   Rally %               a heavy attack with a shield taunts enemies within 10 m; you take this much less for 8 s (60 s)
	///   LastStand %           dropping below 30% health: for 10 s blocking is free and each block heals this % (3 min)
	///   Reckoning %           with a shield: each block is stored (up to 5); your next normal attack that lands adds one extra hit per
	///                         stored block, each this % of that hit (like Windfury)
	/// Only the local player's own talents count.
	/// </summary>
	public static class WarriorEffects
	{
		public const float SunderSeconds = 5f, MomentumSeconds = 5f, CombatSeconds = 5f, GuardianRange = 10f;
		public const int SunderStacks = 3, MomentumStacks = 3;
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
		private static ReverseVfx _momentumFx;
		private static bool _shockwave;
		private static int _swings, _lastSwing;
		private static float _counterUntil;
		public const float ExecuteBelow = 0.3f, RampageSeconds = 10f, BattleCrySeconds = 8f, BattleCryCooldown = 45f,
			BattleCryRange = 6f, WarlordRange = 4f, WarlordAngle = 90f, CounterSeconds = 5f, RallySeconds = 8f, RallyCooldown = 60f, RallyRange = 10f,
			LastStandBelow = 0.3f, LastStandSeconds = 10f, LastStandCooldown = 180f;
		public const int RampageStacks = 5, WarlordEvery = 4;
		public const string RallySound = "rally.ogg"; // from the audio folder
		public const string BattleCrySound = "sfx_charred_alert";
		public const string BattleCryFx = "vfx_MeadStrength";
		public const string ReckoningSound = "reckoning.ogg"; // from the audio folder: a block stored
		public const int ReckoningMax = 5;

		/// <summary>Reckoning: blocks stored, paid back as extra hits on your next normal attack.</summary>
		public static int ReckoningStacks { get; private set; }
		public const string WarlordSound = "sfx_asksvin_alert";
		private static readonly Color WarlordColor = new Color(1f, 1f, 1f, 1f); // the wave's colors are in its texture (orange)
		public const string CounterblowFx = "vfx_frostfoundry_transform";
		public const string CounterblowReadyFx = "vfx_archerytarget_bullseye"; // on your right hand while it's ready
		private static readonly Color CounterblowColor = new Color(1f, 0.7f, 0.2f); // yellow-orange
		public const string LastStandFx = "vfx_offering";         // on you, following you, in orange
		private static readonly Color LastStandColor = new Color(1f, 0.55f, 0.15f);
		public const string LastStandSound = "sfx_fader_bite_pre";

		/// <summary>Warlord: a shockwave rolls out in a cone in front of you, hitting everyone in it but the enemy you just hit.</summary>
		private static void Shockwave(Player self, Character target, HitData hit, float share)
		{
			HitData.DamageTypes d = hit.m_damage.Clone();
			d.Modify(share);
			Vector3 from = self.transform.position;
			Vector3 fwd = self.transform.forward;
			fwd.y = 0f;
			fwd.Normalize();
			ConeWave.Play(from, fwd, WarlordRange, WarlordAngle, WarlordColor);
			Fx.Broadcast(WarlordSound, from, 1f); // everyone nearby hears it
			_shockwave = true;
			try
			{
				foreach (Character c in Areas.EnemiesNear(self, from, WarlordRange, target))
				{
					Vector3 to = c.transform.position - from;
					to.y = 0f;
					if (to.sqrMagnitude > 0.25f && Vector3.Angle(fwd, to) > WarlordAngle * 0.5f) continue; // outside the cone
					Areas.HitOne(self, c, d, from, 0f, hit.m_skill);
				}
			}
			finally { _shockwave = false; }
		}

		/// <summary>You killed something (ClassXp): Rampage.</summary>
		public static void Killed()
		{
			if (!ClassSystem.Enabled) return;
			float rampage = Stat("Rampage");
			if (rampage > 0f) Buffs.Add("rampage", rampage, RampageSeconds, RampageStacks);
		}

		/// <summary>True with a shield in the off hand (Reckoning only works with one).</summary>
		public static bool HasShield(Humanoid h) =>
			h != null && h.m_leftItem != null && h.m_leftItem.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Shield;

		/// <summary>Enemies within range turn on you (Rally, Unbroken).</summary>
		public static void Taunt(Player p, float range)
		{
			foreach (Character c in Areas.EnemiesNear(p, p.transform.position, range))
			{
				if (!(c.GetComponent<MonsterAI>() is MonsterAI ai) || ai.GetTargetCreature() == p) continue;
				if (c.m_nview != null && c.m_nview.IsValid() && !c.m_nview.IsOwner()) c.m_nview.ClaimOwnership(); // so the taunt sticks
				ai.SetTarget(p);
				ai.SetAlerted(true);
			}
		}

		// ---------- heavy attacks: Battle Cry, Rally ----------

		[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack))]
		private static class Patch_PowerAttack
		{
			private static void Postfix(Humanoid __instance, bool secondaryAttack, bool __result)
			{
				if (!__result || !secondaryAttack || !(__instance is Player p) || p != Player.m_localPlayer || !ClassSystem.Enabled) return;
				ItemDrop.ItemData w = p.GetCurrentWeapon();
				if (w == null || !IsMelee(w.m_shared.m_skillType)) return;

				float cry = Stat("BattleCry");
				if (cry > 0f && TalentTimers.IsReady("W-AM3"))
				{
					TalentTimers.Use("W-AM3", BattleCryCooldown, BattleCrySeconds);
					Buffs.Add("battlecry", cry, BattleCrySeconds, 1);
					Fx.BroadcastOn(BattleCryFx, p, null, BattleCrySeconds); // on you while it lasts
					p.Message(MessageHud.MessageType.Center, "Battle Cry!");
					Fx.Broadcast(BattleCrySound, p.transform.position, 1f); // everyone nearby hears the roar
					foreach (Character c in Areas.EnemiesNear(p, p.transform.position, BattleCryRange))
						if (!c.IsBoss()) Areas.HitOne(p, c, new HitData.DamageTypes(), p.transform.position, 1f, Skills.SkillType.None);
				}

				bool shield = p.m_leftItem != null && p.m_leftItem.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Shield;
				float rally = Stat("Rally");
				if (shield && rally > 0f && TalentTimers.IsReady("W-BM3"))
				{
					TalentTimers.Use("W-BM3", RallyCooldown, RallySeconds);
					Buffs.Add("rally", rally, RallySeconds, 1);
					p.Message(MessageHud.MessageType.Center, "Rally! Enemies turn on you.");
					RavenSound.Broadcast(RallySound, p.transform.position); // everyone nearby hears it
					Fx.Broadcast("fx_perfectdodge", p.transform.position, 1.5f);
					Taunt(p, RallyRange);
				}
			}
		}
		private static readonly Color MomentumColor = new Color(1f, 0.55f, 0.15f);

		[HarmonyPatch(typeof(Character), nameof(Character.Damage))]
		private static class Patch_Damage
		{
			private static void Prefix(Character __instance, HitData hit)
			{
				Player self = Player.m_localPlayer;
				if (hit == null || self == null || __instance == self || !ClassSystem.Enabled) return;
				if (hit.GetAttacker() != self) return;
				if (__instance.IsPlayer() || HunterPet.IsAnyPet(__instance) || _shockwave) return;
				_lastCombat = Time.time;
				// Wrath: every hit you land, heavy attacks twice as much.
				ClassAbility.Gain(self.m_currentAttack != null && self.m_currentAttackIsSecondary ? ClassAbility.WrathPerHeavyHit : ClassAbility.WrathPerHit, "Warrior");

				// Every hit of yours: Rampage, Executioner, Battle Cry, Counterblow.
				float all = Buffs.Get("rampage") + Buffs.Get("battlecry");
				float execute = Stat("ExecuteBonus");
				if (execute > 0f && __instance.GetHealth() < __instance.GetMaxHealth() * ExecuteBelow) all += execute;
				if (Time.time < _counterUntil) { all += Stat("Counterblow"); _counterUntil = 0f; }

				if (!IsMelee(hit.m_skill) || Projectiles.InHit) // melee only from here: not thrown spears or arrows
				{
					if (all != 0f) hit.m_damage.Modify(1f + all / 100f);
					return;
				}

				// Reckoning: a normal attack that lands pays back the stored blocks as extra hits.
				if (ReckoningStacks > 0 && HasShield(self) && !ExtraAttacks.InExtraHit && self.m_currentAttack != null && !self.m_currentAttackIsSecondary)
				{
					float share = Stat("Reckoning");
					if (share > 0f)
					{
						HitData extra = hit.Clone();
						extra.m_damage.Modify(share / 100f);
						ExtraAttacks.Strike(self, __instance, extra, ReckoningStacks, "reckoning");
					}
					ReckoningStacks = 0;
				}

				ItemDrop.ItemData w = self.GetCurrentWeapon();
				bool twoHanded = IsTwoHanded(w);
				float pct = all + Stat("MeleeDamage");
				if (twoHanded) pct += Stat("TwoHandedDamage");

				// Momentum: each hit gives movement speed for a while (stacking), with an orange swirl.
				float step = Stat("Momentum");
				if (step > 0f)
				{
					Buffs.Add("momentum", step, MomentumSeconds, MomentumStacks);
					TalentEffects.Swirl(self, ref _momentumFx, MomentumColor);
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

				// Warlord: every 4th swing that lands sends a shockwave around the enemy it hit.
				float warlord = Stat("Warlord");
				if (warlord > 0f)
				{
					Attack a = self.m_currentAttack;
					int id = a != null ? a.GetHashCode() : 0;
					if (id != _lastSwing)
					{
						_lastSwing = id;
						if (++_swings >= WarlordEvery)
						{
							_swings = 0;
							Shockwave(self, __instance, hit, warlord / 100f);
						}
					}
				}

				// Bloodlust: health back per hit.
				float heal = twoHanded ? Stat("TwoHandedHeal") : 0f;
				if (heal <= 0f) heal = Stat("MeleeHeal");
				if (heal > 0f && !__instance.IsDead()) self.Heal(heal, true);
			}
		}

		/// <summary>Momentum's movement speed (with Feral Instinct and the rest of the equipment modifier).</summary>
		[HarmonyPatch(typeof(Player), nameof(Player.GetEquipmentMovementModifier))]
		private static class Patch_Momentum
		{
			private static void Postfix(Player __instance, ref float __result)
			{
				if (__instance == Player.m_localPlayer) __result += (Buffs.Get("momentum") + LoneWolf.Speed) / 100f;
			}
		}

		// ---------- Counterblow's cue: a bullseye on your right hand every second until the boosted hit lands ----------

		private static float _nextBullseye;

		[HarmonyPatch(typeof(Player), nameof(Player.Update))]
		private static class Patch_CounterCue
		{
			private static void Postfix(Player __instance)
			{
				if (__instance != Player.m_localPlayer || Time.time >= _counterUntil || Time.time < _nextBullseye) return;
				_nextBullseye = Time.time + 1f;
				// On your right hand (or on you, if it can't be found): half size, in orange.
				VisEquipment vis = __instance.m_visEquipment;
				Transform hand = vis != null && vis.m_rightHand != null ? vis.m_rightHand : __instance.transform;
				ReverseVfx.PlayAttached(CounterblowReadyFx, hand, CounterblowColor, 1.5f, 0.5f);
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

		// ---------- blocking: block armor, parry, Immovable, Retaliation ----------

		[HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetBaseBlockPower), typeof(int))]
		private static class Patch_BlockPower
		{
			private static void Postfix(ItemDrop.ItemData __instance, ref float __result)
			{
				Player p = Player.m_localPlayer;
				if (!ClassSystem.Enabled || p == null || !p.IsItemEquiped(__instance)) return;
				float pct = Stat("TalentBlockPower");
				if (IsTwoHanded(__instance)) pct += Stat("TwoHandedBlock"); // Giant's Grip
				if (pct != 0f) __result *= 1f + pct / 100f;
			}
		}

		[HarmonyPatch(typeof(Player), nameof(Player.GetBodyArmor))]
		private static class Patch_Armor
		{
			[HarmonyPriority(Priority.High)] // flat armor before any % (Hunter's Hardy)
			private static void Postfix(Player __instance, ref float __result)
			{
				if (ClassSystem.Enabled && __instance == Player.m_localPlayer) __result += Stat("TalentArmor");
			}
		}

		private static bool _blocking;        // inside the local player's BlockAttack (for Immovable's stagger check)
		private static bool _freeBlock;       // Last Stand: this block costs no stamina
		private static bool _parried;         // this block is a parry (Counterblow)
		private static ItemDrop.ItemData _parryItem;
		private static float _parryWas;
		private static float _timerWas = -1f;

		[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.BlockAttack))]
		private static class Patch_Block
		{
			private static void Prefix(Humanoid __instance, HitData hit, out float __state)
			{
				__state = -1f;
				if (__instance != Player.m_localPlayer || hit == null || !ClassSystem.Enabled) return;
				__state = hit.GetTotalDamage();
				_blocking = Stat("BlockImmovable") > 0f;

				// Parry window: the game counts a parry when the block started less than 0.25 s ago.
				// Unbroken (the Warrior ability): every block is a parry.
				float window = Stat("ParryWindow");
				if (Buffs.Has("unbroken") && __instance.m_blockTimer >= 0.25f)
				{
					_timerWas = __instance.m_blockTimer;
					__instance.m_blockTimer = 0.249f;
				}
				else if ((window > 0f || RegenerativeBond.Active(__instance)) && __instance.m_blockTimer >= 0.25f
				         && __instance.m_blockTimer < 0.25f * (1f + window / 100f) + (RegenerativeBond.Active(__instance) ? RegenerativeBond.ExtraWindow : 0f))
				{
					_timerWas = __instance.m_blockTimer;
					__instance.m_blockTimer = 0.249f;
				}

				_freeBlock = Buffs.Has("laststand");

				// Giant's Grip: a two-handed weapon's parry bonus, for this block only.
				ItemDrop.ItemData blocker = __instance.GetCurrentBlocker();
				_parried = blocker != null && blocker.m_shared.m_timedBlockBonus > 1f && __instance.m_blockTimer >= 0f && __instance.m_blockTimer < 0.25f;
				float twoHanded = Stat("TwoHandedBlock");
				float parryMult = 1f;
				if (twoHanded > 0f && IsTwoHanded(blocker)) parryMult *= 1f + twoHanded / 100f;
				if (blocker != null && RegenerativeBond.Active(__instance)) parryMult *= 1f + RegenerativeBond.ParryBonus / 100f;
				if (blocker != null && parryMult != 1f)
				{
					_parryItem = blocker;
					_parryWas = blocker.m_shared.m_timedBlockBonus;
					blocker.m_shared.m_timedBlockBonus *= parryMult;
				}
			}

			private static void Finalizer(Humanoid __instance)
			{
				_blocking = false;
				_freeBlock = false;
				if (_parryItem != null) { _parryItem.m_shared.m_timedBlockBonus = _parryWas; _parryItem = null; }
				if (_timerWas >= 0f && __instance != null)
				{
					if (Mathf.Approximately(__instance.m_blockTimer, 0.249f)) __instance.m_blockTimer = _timerWas;
					_timerWas = -1f;
				}
			}

			private static void Postfix(Humanoid __instance, HitData hit, Character attacker, bool __result, float __state)
			{
				if (!__result || __state < 0f) return;
				if (Stat("BlockImmovable") > 0f) hit.m_pushForce = 0f; // Immovable: no knockback
				if (Stat("Reckoning") > 0f && ReckoningStacks < ReckoningMax && HasShield(__instance)) // shield blocks only
				{
					ReckoningStacks++;
					SoundLibrary.PlayAt(ReckoningSound, __instance.transform.position);
				}
				if (_parried) RegenerativeBond.Parried(__instance);
				if (_parried && Stat("Counterblow") > 0f)
				{
					_counterUntil = Time.time + CounterSeconds;
					_nextBullseye = 0f; // the bullseye shows on the weapon at once, then every second
					Fx.Broadcast(CounterblowFx, __instance.transform.position, 1f); // Counterblow is ready
					ProcText.Show("Counterblow", __instance.transform);   // the words over your head (proctext.yml)
				}
				float standHeal = Buffs.Has("laststand") ? Stat("LastStand") : 0f;
				if (standHeal > 0f) __instance.Heal(__instance.GetMaxHealth() * standHeal / 100f, true);
				if (attacker == null || attacker.IsDead() || attacker.IsPlayer()) return;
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

		/// <summary>Immovable: blocking doesn't stagger you; nothing staggers you during Blitz.</summary>
		[HarmonyPatch(typeof(Character), nameof(Character.AddStaggerDamage))]
		private static class Patch_NoBlockStagger
		{
			private static bool Prefix(Character __instance, ref bool __result)
			{
				if (!(_blocking || WarriorAbilities.Blitzing) || __instance != Player.m_localPlayer) return true;
				__result = false;
				return false;
			}
		}

		/// <summary>Last Stand: blocking is free.</summary>
		[HarmonyPatch(typeof(Character), nameof(Character.UseStamina))]
		private static class Patch_FreeBlock
		{
			private static bool Prefix(Character __instance) => !(_freeBlock && __instance == Player.m_localPlayer);
		}

		// ---------- damage you take: Iron Will, Guardian, Rally, Last Stand ----------

		[HarmonyPatch(typeof(Character), nameof(Character.RPC_Damage))]
		private static class Patch_Taken
		{
			private static void Prefix(Character __instance, HitData hit)
			{
				if (!(__instance is Player p) || p != Player.m_localPlayer || hit == null || hit.GetAttacker() == p) return;
				_lastCombat = Time.time;
				// Wrath: hits you take, bigger ones giving more (a hit for a quarter of your health gives about 6).
				float taken = hit.GetTotalDamage();
				if (taken > 0f)
					ClassAbility.Gain(Mathf.Clamp(ClassAbility.WrathTakenScale * taken / Mathf.Max(1f, p.GetMaxHealth()),
						ClassAbility.WrathTakenMin, ClassAbility.WrathTakenMax), "Warrior");
				float less = 0f;
				if (ClassSystem.Enabled)
				{
					float iron = Stat("IronWill");
					if (iron > 0f && p.GetHealth() > p.GetMaxHealth() * 0.5f) less += iron;
				}
				less += GuardianNear(p) + Buffs.Get("rally") + Buffs.Get("unbroken") + LoneWolf.DamageReduction;
				if (WarriorAbilities.Blitzing)
				{
					less += WarriorAbilities.BlitzDamageReduction;   // Blitz: 20% less damage and immovable
					hit.m_pushForce = 0f;
				}
				if (less > 0f) hit.m_damage.Modify(Mathf.Max(0.1f, 1f - less / 100f));
			}

			private static void Postfix(Character __instance)
			{
				if (!(__instance is Player p) || p != Player.m_localPlayer || p.IsDead() || !ClassSystem.Enabled) return;
				if (Stat("LastStand") <= 0f || !TalentTimers.IsReady("W-BM4") || p.GetHealth() >= p.GetMaxHealth() * LastStandBelow) return;
				TalentTimers.Use("W-BM4", LastStandCooldown, LastStandSeconds);
				Buffs.Add("laststand", 1f, LastStandSeconds, 1);
				p.Message(MessageHud.MessageType.Center, "Last Stand! Blocking is free and heals you.");
				Fx.BroadcastOn(LastStandFx, p, LastStandColor, LastStandSeconds);
				Fx.Broadcast(LastStandSound, p.transform.position, 1f); // everyone nearby hears it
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
