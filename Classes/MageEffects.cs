using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using LegendaryLoot.Data;
using LegendaryLoot.Effects;
using LegendaryLoot.Powers;
using UnityEngine;
using Random = UnityEngine.Random;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// The Mage's Elementalist talents. A "spell" is any attack with an Elemental Magic weapon (the game's fire, frost
	/// and lightning staffs, and any mod's staff that trains Elemental Magic).
	///   ElementalDamage %   Kindling and the small nodes: more spell damage
	///   Focus %             more spell damage while above 50% Eitr
	///   Overload %          a spell cast at full Eitr: more damage and a knockback for its hits (10 s cooldown)
	///   Attunement %        fire then frost (or frost then fire) on one enemy within 5 s: that hit shatters (3 s per enemy)
	///   StaticJump %        a lightning hit jumps to the nearest other enemy within 8 m for this % of its damage
	///   ArcaneSurge n       every nth spell costs no Eitr
	///   SpellEcho %         chance (on a spell hit, at most every 0.25 s) the spell fires a second, free time
	///   CastSpeed %         faster casting (Powers/AttackSpeed.cs; Tempest adds the "castSpeed" buff)
	///   EitrShield %        a shield of this % of max Eitr takes damage first; no stagger while it holds
	///   StaticShield %      the shield grows to 200% and refills faster; attackers are struck by lightning (this % of spell damage)
	///   EitrWard %          this % of damage taken comes out of Eitr instead of health
	/// Every proc pops up as text and is counted: console command lla-procs shows the counts (lla-procs reset clears them).
	/// </summary>
	public static class MageEffects
	{
		public const float OverloadCooldown = 10f, OverloadWindow = 2.5f, OverloadPush = 40f;
		public const float AttuneWindow = 5f, AttuneCooldown = 3f, StaticRange = 8f;
		public const float ShieldDelay = 30f, ShieldRefill = 20f, StaticShieldDelay = 15f, StaticShieldRefill = 10f, StaticShieldPercent = 125f;
		private const string ShieldName = "LLA_EitrShield";

		private static Player Me => Player.m_localPlayer;
		private static float Stat(string key) => PlayerStats.Get(Me, key);

		public static bool IsMage => ClassSystem.Enabled && ClassSystem.Current != null && ClassSystem.Current.Id == "Mage";

		public static bool IsSpell(ItemDrop.ItemData w) =>
			w != null && w.m_shared != null && w.m_shared.m_skillType == Skills.SkillType.ElementalMagic;

		// ---------- proc text and counts ----------

		private class Count { public int Procs, Chances; public string Of; }
		private static readonly Dictionary<string, Count> Counts = new Dictionary<string, Count>();
		private static readonly List<string> Order = new List<string>();
		private static readonly Dictionary<string, float> LastPopup = new Dictionary<string, float>();

		private static Count Get(string name, string of)
		{
			if (!Counts.TryGetValue(name, out Count c)) { c = new Count { Of = of }; Counts[name] = c; Order.Add(name); }
			return c;
		}

		/// <summary>A chance to proc (a cast, a hit...): counted, so the rate can be checked.</summary>
		private static void Chance(string name, string of) => Get(name, of).Chances++;

		/// <summary>A proc: counted, and its name pops up where it happened (at most a few times a second each).</summary>
		private static void Proc(string name, string of, Vector3 at, string text = null, bool popup = true)
		{
			Get(name, of).Procs++;
			if (!popup) return;
			if (LastPopup.TryGetValue(name, out float t) && Time.time - t < 0.25f) return;
			LastPopup[name] = Time.time;
			try { DamageText.instance?.ShowText(DamageText.TextType.Bonus, at + Vector3.up * 0.5f, text ?? name + "!", false); }
			catch (Exception ex) { Plugin.Debug($"Proc text: {ex.Message}"); }
		}

		public static string Report()
		{
			if (Order.Count == 0) return "No Mage procs counted yet. Cast some spells (or get hit) first.";
			var sb = new StringBuilder("Mage procs since the last reset:\n");
			foreach (string name in Order)
			{
				Count c = Counts[name];
				string rate = c.Chances > 0 ? $" = {100f * c.Procs / c.Chances:0.0}%" : "";
				sb.Append($"  {name}: {c.Procs} / {c.Chances} {c.Of}{rate}\n");
			}
			return sb.ToString().TrimEnd();
		}

		[HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
		private static class Patch_Command
		{
			private static void Postfix()
			{
				new Terminal.ConsoleCommand("lla-procs", "[reset] - Legendary Loot: how often each Mage talent has gone off", args =>
				{
					if (args.Length > 1 && args[1].Equals("reset", StringComparison.OrdinalIgnoreCase))
					{
						Counts.Clear();
						Order.Clear();
						args.Context.AddString("Mage proc counts cleared.");
						return;
					}
					foreach (string line in Report().Split('\n')) args.Context.AddString(line);
				});
			}
		}

		// ---------- casting ----------

		private static Attack _cast;        // the attack whose projectiles or Eitr are being handled right now
		private static Attack _free;        // Arcane Surge: this attack costs no Eitr
		private static Attack _echo;        // Spell Echo: this attack fires once more
		private static Attack _lastSpell;   // the last spell attack that fired (Spell Echo repeats it)
		private static float _echoRollAt;   // Spell Echo rolls at most this often, so one blast hitting a crowd counts once
		public const float EchoRollGap = 0.25f;
		private static bool _inEcho, _wardDrain;
		private static int _casts;
		private static float _overloadUntil = -100f;

		/// <summary>True while spells cost nothing: Tempest, an Arcane Surge cast, or a Spell Echo.</summary>
		private static bool FreeNow => Buffs.Has("tempest") || _inEcho || (_cast != null && _cast == _free);

		[HarmonyPatch(typeof(Attack), nameof(Attack.Start))]
		private static class Patch_Start
		{
			private static void Prefix(Humanoid character, out bool __state)
			{
				__state = character != null && character == Me && Me.GetMaxEitr() > 0f && Me.GetEitr() >= Me.GetMaxEitr() - 0.5f;
			}

			private static void Postfix(Attack __instance, Humanoid character, ItemDrop.ItemData weapon, bool __result, bool __state)
			{
				if (!__result || character == null || character != Me || !IsMage || !IsSpell(weapon)) return;
				_casts++;
				Vector3 at = Me.GetCenterPoint();

				int surge = Mathf.RoundToInt(Stat("ArcaneSurge"));
				if (surge > 0)
				{
					Chance("Arcane Surge", "spells");
					if (SurgeReady)
					{
						// This is the free one: it uses up the surge, and counting starts again.
						_free = __instance;
						SurgeReady = false;
						SurgeCount = 0;
						Proc("Arcane Surge", "spells", at, popup: false);
						Me.GetSEMan()?.RemoveStatusEffect(SurgeName.GetStableHashCode(), true);
					}
					else if (++SurgeCount >= surge - 1)
					{
						// Enough paid spells: the next one is free.
						SurgeReady = true;
						SoundLibrary.PlayAt(ArcaneSurgeSound, Me.GetCenterPoint(), 1f, 30f);
						AddSurgeIcon(Me.GetSEMan());
					}
				}

				if (Stat("Overload") > 0f && __state)
				{
					Chance("Overload", "spells cast at full Eitr");
					if (TalentTimers.IsReady("M-AM3"))
					{
						_overloadUntil = Time.time + OverloadWindow;
						TalentTimers.Use("M-AM3", OverloadCooldown, OverloadWindow);
						Proc("Overload", "spells cast at full Eitr", at, popup: false);
						ProcText.Show("Overload", Me.transform);
					}
				}

			}
		}

		[HarmonyPatch(typeof(Attack), nameof(Attack.FireProjectileBurst))]
		private static class Patch_Fire
		{
			private static void Prefix(Attack __instance, out Attack __state)
			{
				__state = _cast;
				_cast = __instance;
				if (__instance.m_character == Me && IsSpell(__instance.m_weapon)) _lastSpell = __instance;
			}

			private static void Postfix(Attack __instance)
			{
				if (__instance != _echo || _inEcho || __instance.m_character != Me) return;
				_echo = null;
				_inEcho = true;
				try
				{
					Proc("Spell Echo", "spell hits", Me.GetCenterPoint(), popup: false);
					ProcText.Show("SpellEcho", Me.transform);
					__instance.FireProjectileBurst();
				}
				finally { _inEcho = false; }
			}

			private static void Finalizer(Attack __state) => _cast = __state;
		}

		[HarmonyPatch(typeof(Attack), nameof(Attack.Update))]
		private static class Patch_AttackUpdate
		{
			private static void Prefix(Attack __instance, out Attack __state)
			{
				__state = _cast;
				_cast = __instance;
			}

			private static void Finalizer(Attack __state) => _cast = __state;
		}

		/// <summary>Free casts don't use Eitr; every other point of Eitr you spend fills Ether (1 per 2).</summary>
		[HarmonyPatch(typeof(Player), nameof(Player.UseEitr))]
		private static class Patch_UseEitr
		{
			private static bool Prefix(Player __instance, float v)
			{
				if (__instance != Me || v <= 0f || _wardDrain || !IsMage) return true;
				if (FreeNow && _cast != null && IsSpell(_cast.m_weapon)) return false;
				if (Buffs.Has("tempest") && __instance.InAttack() && IsSpell(__instance.GetCurrentWeapon())) return false;
				ClassAbility.Gain(v / 2f, "Mage");
				return true;
			}
		}

		[HarmonyPatch(typeof(Player), nameof(Player.HaveEitr))]
		private static class Patch_HaveEitr
		{
			private static void Postfix(Player __instance, ref bool __result)
			{
				if (__result || __instance != Me || !IsMage) return;
				if (FreeNow && IsSpell(_cast != null ? _cast.m_weapon : __instance.GetCurrentWeapon())) __result = true;
				else if (Buffs.Has("tempest") && IsSpell(__instance.GetCurrentWeapon())) __result = true;
			}
		}


		/// <summary>Spell Echo went off: the spell you're casting fires once more, free (now if it's already done).</summary>
		private static void EchoNow()
		{
			Attack cur = Me.m_currentAttack;
			if (cur != null && Me.InAttack() && IsSpell(cur.m_weapon)) { _echo = cur; return; }   // the next shot fires twice
			Attack last = _lastSpell;
			if (last == null || last.m_character != Me || Me.IsDead()) return;
			Attack was = _cast;
			_inEcho = true;
			_cast = last;
			try
			{
				Proc("Spell Echo", "spell hits", Me.GetCenterPoint(), popup: false);
					ProcText.Show("SpellEcho", Me.transform);
				last.FireProjectileBurst();
			}
			catch (Exception ex) { Plugin.Debug($"Spell Echo: {ex.Message}"); }
			finally { _inEcho = false; _cast = was; }
		}

		// ---------- your spell hits ----------

		private class Attune { public bool Fire; public float At; public float Ready; }
		private static readonly Dictionary<int, Attune> Attunes = new Dictionary<int, Attune>();
		private static bool _jumping;

		[HarmonyPatch(typeof(Character), nameof(Character.Damage))]
		private static class Patch_Damage
		{
			[HarmonyPriority(Priority.High)]
			private static void Prefix(Character __instance, HitData hit)
			{
				if (hit == null || _jumping || !IsMage || hit.m_skill != Skills.SkillType.ElementalMagic) return;
				if (!(hit.GetAttacker() is Player self) || self != Me || __instance == self || __instance.IsPlayer()) return;

				float pct = Stat("ElementalDamage");
				float focus = Stat("Focus");
				if (focus > 0f && Me.GetEitr() > Me.GetMaxEitr() * 0.5f) pct += focus;

				if (Time.time < _overloadUntil)
				{
					pct += Stat("Overload");
					hit.m_pushForce += OverloadPush;
				}

				float attune = Stat("Attunement");
				bool fire = hit.m_damage.m_fire > 0f, frost = hit.m_damage.m_frost > 0f;
				if (attune > 0f && (fire || frost))
				{
					bool isFire = hit.m_damage.m_fire >= hit.m_damage.m_frost;
					int id = __instance.GetInstanceID();
					Chance("Attunement shatter", "fire or frost hits");
					Attunes.TryGetValue(id, out Attune a);
					if (a != null && Time.time < a.Ready) { }   // just shattered: hits don't prime it again until the cooldown is over
					else if (a != null && a.At > 0f && a.Fire != isFire && Time.time - a.At <= AttuneWindow)
					{
						pct += attune;
						a.Ready = Time.time + AttuneCooldown;
						a.At = 0f;   // spent: the next fire or frost hit (after the cooldown) starts a new one
						Proc("Attunement shatter", "fire or frost hits", __instance.GetCenterPoint(), null, false);
						ProcText.Show("Shatter", Me.transform);
						AttuneMark.Shatter(__instance, isFire);
						LegendaryLoot.Powers.Fx.Broadcast(ShatterFx, __instance.GetCenterPoint(), 1f);   // everyone nearby sees it
					}
					else
					{
						if (a == null)
						{
							if (Attunes.Count > 200) Attunes.Clear();
							a = new Attune();
							Attunes[id] = a;
						}
						// The element that primed it stays until it runs out; a same-element hit keeps it going.
						if (a.At <= 0f || Time.time - a.At > AttuneWindow) a.Fire = isFire;
						a.At = Time.time;
						AttuneMark.Prime(__instance, a.Fire, AttuneWindow);
					}
				}

				if (pct != 0f) hit.m_damage.Modify(1f + pct / 100f);

				float echo = Stat("SpellEcho");
				if (echo > 0f && !_inEcho && Time.time >= _echoRollAt)
				{
					// Rolled when your spell hits something, not when you press the button, so held (channelled) spells
					// like the Staff of Frost get a roll for every stream of hits instead of one per hold.
					_echoRollAt = Time.time + EchoRollGap;
					Chance("Spell Echo", "spell hits");
					if (Random.value * 100f < echo) EchoNow();
				}

				float jump = Stat("StaticJump");
				if (jump > 0f && hit.m_damage.m_lightning > 0f)
				{
					Chance("Static jump", "lightning hits");
					Character next = Nearest(__instance, StaticRange);
					if (next != null)
					{
						HitData h2 = hit.Clone();
						h2.m_damage.Modify(jump / 100f);
						h2.m_point = next.GetCenterPoint();
						Vector3 dir = next.transform.position - __instance.transform.position;
						h2.m_dir = dir.sqrMagnitude > 0.01f ? dir.normalized : hit.m_dir;
						h2.m_pushForce = 0f;
						_jumping = true;
						try { next.Damage(h2); }
						finally { _jumping = false; }
						Proc("Static jump", "lightning hits", next.GetCenterPoint(), popup: false);
					}
				}
			}
		}

		/// <summary>The closest living enemy to this one (not it), within range.</summary>
		private static Character Nearest(Character from, float range)
		{
			Character best = null;
			float bestD = range * range;
			foreach (Character c in Character.GetAllCharacters())
			{
				if (c == null || c == from || c.IsPlayer() || c.IsDead() || c.IsTamed() || HunterPet.IsAnyPet(c)) continue;
				if (!BaseAI.IsEnemy(Me, c)) continue;
				float d = (c.transform.position - from.transform.position).sqrMagnitude;
				if (d < bestD) { bestD = d; best = c; }
			}
			return best;
		}

		// ---------- Eitr Shield, Static Shield, Eitr Ward ----------

		private static float _shield, _lastHit = -100f;
		private static bool _shieldInit, _noStagger;

		public static float Shield => _shield;

		private static bool StaticShieldOn => Stat("StaticShield") > 0f;

		public static float ShieldMax
		{
			get
			{
				if (Me == null || !IsMage) return 0f;
				float pct = Stat("EitrShield");
				if (pct <= 0f) return 0f;
				if (StaticShieldOn) pct = Mathf.Max(pct, StaticShieldPercent);
				return Me.GetMaxEitr() * pct / 100f;
			}
		}

		private static bool _myHit;   // inside a hit on you that the shields haven't seen yet

		/// <summary>Marks the start and end of a hit landing on you.</summary>
		[HarmonyPatch(typeof(Character), nameof(Character.RPC_Damage))]
		private static class Patch_HitScope
		{
			private static void Prefix(Character __instance) { _myHit = Me != null && __instance == Me; _noStagger = false; }
			private static void Finalizer() { _myHit = false; _noStagger = false; }
		}

		/// <summary>
		/// The shields take the hit after resistances but before armor: armor protects your health once the shield is
		/// down, not the shield itself (heavy armor used to make the shield last several times longer).
		/// </summary>
		[HarmonyPatch(typeof(HitData), nameof(HitData.ApplyArmor))]
		private static class Patch_BeforeArmor
		{
			[HarmonyPriority(Priority.Low)]
			private static void Prefix(HitData __instance)
			{
				if (!_myHit) return;
				_myHit = false;   // once per hit
				ShieldAbsorb(__instance);
			}
		}

		private static void ShieldAbsorb(HitData hit)
		{
			if (hit == null || Me == null || !IsMage) return;
			float total = hit.GetTotalDamage();
			if (total <= 0f) return;
			float max = ShieldMax;
			if (max > 0f) { _lastHit = Time.time; Chance("Eitr Shield absorbed", "hits taken"); }
			if (max <= 0f || _shield <= 0f) return;

			_noStagger = true;   // nothing staggers you while the shield holds
			float absorbed = Mathf.Min(_shield, total);
			_shield -= absorbed;
			Proc("Eitr Shield absorbed", "hits taken", Me.GetCenterPoint(), popup: false);
			hit.m_damage.Modify(Mathf.Clamp01((total - absorbed) / total));
			if (_shield <= 0.01f)
			{
				_shield = 0f;
				Proc("Eitr Shield broken", "times", Me.GetCenterPoint(), "Shield broken!");
			}
			StaticShieldStrike(hit);
		}

		/// <summary>Eitr Ward: part of what reaches your health (after armor) is paid with Eitr instead.</summary>
		[HarmonyPatch(typeof(Character), nameof(Character.ApplyDamage))]
		private static class Patch_Apply
		{
			[HarmonyPriority(Priority.Low)]
			private static void Prefix(Character __instance, HitData hit)
			{
				if (hit == null || __instance == null || __instance != Me || !IsMage) return;
				if (_myHit) { _myHit = false; ShieldAbsorb(hit); }   // a hit that skipped the armor step
				float total = hit.GetTotalDamage();
				float ward = Stat("EitrWard");
				if (ward > 0f && total > 0f)
				{
					Chance("Eitr Ward", "hits reaching your health");
					float take = Mathf.Min(total * ward / 100f, Me.GetEitr());
					if (take > 0.01f)
					{
						_wardDrain = true;
						try { Me.UseEitr(take); }
						finally { _wardDrain = false; }
						hit.m_damage.Modify(Mathf.Clamp01((total - take) / total));
						Proc("Eitr Ward", "hits reaching your health", Me.GetCenterPoint(), $"Ward -{take:0} Eitr");
					}
				}
			}
		}

		[HarmonyPatch(typeof(Character), nameof(Character.AddStaggerDamage))]
		private static class Patch_NoStagger
		{
			private static bool Prefix(Character __instance, ref bool __result)
			{
				if (!_noStagger || __instance != Me) return true;
				__result = false;
				return false;
			}
		}

		/// <summary>Static Shield: whatever hit you is struck by lightning for a share of your spell damage.</summary>
		private static void StaticShieldStrike(HitData hit)
		{
			float pct = Stat("StaticShield");
			if (pct <= 0f) return;
			Character attacker = hit.GetAttacker();
			if (attacker == null || attacker == Me || attacker.IsPlayer() || attacker.IsDead()) return;
			Chance("Static Shield strike", "hits taken while shielded");
			float dmg = SpellDamage() * pct / 100f;
			if (dmg <= 0f) return;
			var h = new HitData();
			h.m_damage.m_lightning = dmg;
			h.m_point = attacker.GetCenterPoint();
			Vector3 dir = attacker.transform.position - Me.transform.position;
			h.m_dir = dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.forward;
			h.m_attacker = Me.GetZDOID();
			h.m_skill = Skills.SkillType.None;
			attacker.Damage(h);
			Proc("Static Shield strike", "hits taken while shielded", attacker.GetCenterPoint(), popup: false);
		}

		/// <summary>Your spell damage: the Elemental Magic weapon in your hands, or the strongest one you carry.</summary>
		public static float SpellDamage()
		{
			if (Me == null) return 0f;
			ItemDrop.ItemData w = Me.GetCurrentWeapon();
			if (IsSpell(w)) return w.GetDamage().GetTotalDamage();
			float best = 0f;
			foreach (ItemDrop.ItemData it in Me.GetInventory().GetAllItems())
				if (IsSpell(it)) best = Mathf.Max(best, it.GetDamage().GetTotalDamage());
			return best;
		}

		/// <summary>The shield refills a while after your last hit, and shows as an icon with its strength.</summary>
		[HarmonyPatch(typeof(Player), nameof(Player.Update))]
		private static class Patch_Tick
		{
			private static void Postfix(Player __instance)
			{
				if (__instance != Me) return;
				OverloadReadyCue();
				SurgeTick(__instance.GetSEMan());
				float max = ShieldMax;
				SEMan se = __instance.GetSEMan();
				int hash = ShieldName.GetStableHashCode();
				if (max <= 0f)
				{
					_shield = 0f;
					_shieldInit = false;
					if (se != null && se.HaveStatusEffect(hash)) se.RemoveStatusEffect(hash, true);
					return;
				}
				if (!_shieldInit) { _shieldInit = true; _shield = max; }
				float delay = StaticShieldOn ? StaticShieldDelay : ShieldDelay;
				float refill = StaticShieldOn ? StaticShieldRefill : ShieldRefill;
				if (_shield < max && Time.time - _lastHit >= delay)
					_shield = Mathf.Min(max, _shield + max / refill * Time.deltaTime);
				_shield = Mathf.Min(_shield, max);
				// Learning Static Shield (or losing it) swaps the icon and its name.
				if (se != null && se.HaveStatusEffect(hash) && _iconStatic != StaticShieldOn) se.RemoveStatusEffect(hash, true);
				if (se != null && !se.HaveStatusEffect(hash)) AddIcon(se);
			}
		}

		public const string OverloadReadySound = "overloadready.ogg";   // audio folder: plays (for you) when Overload is ready again
		public const string OverloadReadyFx = "vfx_ColdBall_Hit";
		public const string ArcaneSurgeSound = "arcanesurge.ogg";   // audio folder: plays (for you) when your next spell is free
		private const string SurgeName = "LLA_ArcaneSurge", SurgeIconFile = "arcanesurge.png";   // textures folder: its buff icon

		/// <summary>Arcane Surge: paid spells counted toward the free one, and whether the next spell is free.</summary>
		public static int SurgeCount { get; private set; }
		public static bool SurgeReady { get; private set; }
		public static int SurgeNeeded => Mathf.Max(1, Mathf.RoundToInt(Stat("ArcaneSurge")) - 1);

		public const string ShatterFx = "fx_altar_crystal_destruction";   // has its own sound
		private static readonly Color OverloadReadyTint = new Color(1f, 0.1f, 0.9f);   // magenta
		private static bool _overloadWasReady = true;

		/// <summary>Overload coming off cooldown: its sound, once (not on loading in, when it's ready anyway).</summary>
		private static void OverloadReadyCue()
		{
			if (!IsMage || Stat("Overload") <= 0f) { _overloadWasReady = true; return; }
			bool ready = TalentTimers.IsReady("M-AM3");
			if (ready && !_overloadWasReady)
			{
				SoundLibrary.PlayAt(OverloadReadySound, Me.GetCenterPoint(), 1f, 30f);
				GameObject fx = ReverseVfx.PlayAttached(OverloadReadyFx, Me.transform, OverloadReadyTint, 3f, 0.5f);   // half size, magenta
				if (fx != null) fx.transform.position = Me.GetCenterPoint();   // at chest height, still following you
			}
			_overloadWasReady = ready;
		}

		private static Sprite _surgeIcon;

		private static void AddSurgeIcon(SEMan se)
		{
			if (se == null || se.HaveStatusEffect(SurgeName.GetStableHashCode())) return;
			if (_surgeIcon == null) _surgeIcon = Weathering.LoadOverride(SurgeIconFile, 0, quiet: true);
			if (_surgeIcon == null)
			{
				TalentNode node = ClassSystem.Tree?.Get("M-AM1");   // until arcanesurge.png is there, the talent's own icon
				if (node != null) _surgeIcon = TalentScreen.IconFor(node);
			}
			var icon = ScriptableObject.CreateInstance<StatusEffect>();
			icon.name = SurgeName;
			icon.m_name = "Arcane Surge";
			icon.m_tooltip = "Your next spell costs no Eitr.";
			icon.m_icon = _surgeIcon;
			icon.m_ttl = 0f;
			se.AddStatusEffect(icon, true, 0, 0f, 0);
		}

		/// <summary>The surge's buff icon stays while it's waiting (and comes back after loading in); gone if the talent is.</summary>
		private static void SurgeTick(SEMan se)
		{
			if (se == null) return;
			int hash = SurgeName.GetStableHashCode();
			if (!IsMage || Stat("ArcaneSurge") <= 0f)
			{
				SurgeReady = false; SurgeCount = 0;
				if (se.HaveStatusEffect(hash)) se.RemoveStatusEffect(hash, true);
			}
			else if (SurgeReady && !se.HaveStatusEffect(hash)) AddSurgeIcon(se);
			else if (!SurgeReady && se.HaveStatusEffect(hash)) se.RemoveStatusEffect(hash, true);
		}

		private static Sprite _icon, _staticIcon;
		private static bool _iconStatic;
		private const string StaticIconFile = "staticshield.png";   // textures folder: Static Shield's buff icon

		private static void AddIcon(SEMan se)
		{
			if (_icon == null && ObjectDB.instance != null)
				foreach (StatusEffect s in ObjectDB.instance.m_StatusEffects)
					if (s is SE_Shield sh && sh.m_icon != null) { _icon = sh.m_icon; break; }
			_iconStatic = StaticShieldOn;
			if (_iconStatic && _staticIcon == null) _staticIcon = Weathering.LoadOverride(StaticIconFile, 0, quiet: true);
			var icon = ScriptableObject.CreateInstance<ShieldIcon>();
			icon.name = ShieldName;
			icon.m_name = _iconStatic ? "Static Shield" : "Eitr Shield";
			icon.m_tooltip = _iconStatic
				? "Takes damage before your health; nothing staggers you while it holds. Whatever hits you is struck by lightning."
				: "Takes damage before your health; nothing staggers you while it holds.";
			icon.m_icon = _iconStatic && _staticIcon != null ? _staticIcon : _icon;
			icon.m_ttl = 0f;
			se.AddStatusEffect(icon, true, 0, 0f, 0);
		}

		/// <summary>The shield's icon shows how much it has left.</summary>
		public class ShieldIcon : StatusEffect
		{
			public override string GetIconText() => Mathf.CeilToInt(_shield) + " HP";
		}

		// ---------- no other shields on top ----------

		/// <summary>
		/// With Eitr Shield, other shields don't stack: shield staffs (the Staff of Protection, and any mod's staff whose
		/// spell gives a shield) won't cast, and a shield cast on you by someone else doesn't take. A "shield" here is
		/// the game's own shield effect (SE_Shield) or one built on it.
		/// </summary>
		private static bool BlocksShields(Character c) => c != null && c == Me && ShieldMax > 0f;

		private static readonly Dictionary<ItemDrop.ItemData.SharedData, bool> ShieldStaffs = new Dictionary<ItemDrop.ItemData.SharedData, bool>();

		private static bool IsShieldEffect(int hash)
		{
			if (hash == 0 || ObjectDB.instance == null) return false;
			return ObjectDB.instance.GetStatusEffect(hash) is SE_Shield;
		}

		private static bool IsShieldEffect(string name) => !string.IsNullOrEmpty(name) && IsShieldEffect(name.GetStableHashCode());

		/// <summary>Does this weapon's spell put a shield on anyone? (looked at once per item kind)</summary>
		public static bool IsShieldStaff(ItemDrop.ItemData w)
		{
			if (w?.m_shared == null) return false;
			if (ShieldStaffs.TryGetValue(w.m_shared, out bool known)) return known;
			bool found = false;
			try
			{
				found = (w.m_shared.m_attackStatusEffect != null && w.m_shared.m_attackStatusEffect is SE_Shield)
				        || Spawns(w.m_shared.m_attack) || Spawns(w.m_shared.m_secondaryAttack);
			}
			catch (Exception ex) { Plugin.Debug($"Shield staff check: {ex.Message}"); }
			ShieldStaffs[w.m_shared] = found;
			return found;
		}

		private static bool Spawns(Attack a)
		{
			if (a == null) return false;
			return Gives(a.m_attackProjectile, 0) || Gives(a.m_spawnOnTrigger, 0);
		}

		private static bool Gives(GameObject go, int depth)
		{
			if (go == null || depth > 2) return false;
			foreach (Aoe aoe in go.GetComponentsInChildren<Aoe>(true))
				if (IsShieldEffect(aoe.m_statusEffect) || IsShieldEffect(aoe.m_statusEffectIfPlayer)) return true;
			foreach (Projectile pr in go.GetComponentsInChildren<Projectile>(true))
			{
				if (IsShieldEffect(pr.m_statusEffect)) return true;
				if (Gives(pr.m_spawnOnHit, depth + 1)) return true;
			}
			return false;
		}

		private static float _lastShieldNote = -100f;

		private static void ShieldNote()
		{
			if (Time.time - _lastShieldNote < 3f) return;
			_lastShieldNote = Time.time;
			Me?.Message(MessageHud.MessageType.Center, "Your Eitr Shield doesn't stack with other shields");
		}

		[HarmonyPatch(typeof(Attack), nameof(Attack.Start))]
		private static class Patch_NoShieldStaff
		{
			[HarmonyPriority(Priority.First)]
			private static bool Prefix(Humanoid character, ItemDrop.ItemData weapon, ref bool __result)
			{
				if (!BlocksShields(character) || !IsShieldStaff(weapon)) return true;
				ShieldNote();
				__result = false;
				return false;
			}
		}

		[HarmonyPatch(typeof(SEMan), nameof(SEMan.Internal_AddStatusEffect))]
		private static class Patch_NoOtherShieldHash
		{
			private static bool Prefix(SEMan __instance, int nameHash, ref StatusEffect __result)
			{
				if (!BlocksShields(__instance.m_character) || !IsShieldEffect(nameHash)) return true;
				ShieldNote();
				__result = null;
				return false;
			}
		}

		[HarmonyPatch(typeof(SEMan), nameof(SEMan.AddStatusEffect), new[] { typeof(StatusEffect), typeof(bool), typeof(int), typeof(float), typeof(short) })]
		private static class Patch_NoOtherShield
		{
			private static bool Prefix(SEMan __instance, StatusEffect statusEffect, ref StatusEffect __result)
			{
				if (!(statusEffect is SE_Shield) || !BlocksShields(__instance.m_character)) return true;
				ShieldNote();
				__result = null;
				return false;
			}
		}

		[HarmonyPatch(typeof(Game), nameof(Game.Start))]
		private static class Patch_Reset
		{
			private static void Postfix()
			{
				_shieldInit = false;
				_shield = 0f;
				_cast = _free = _echo = _lastSpell = null;
				SurgeReady = false;
				SurgeCount = 0;
				Attunes.Clear();
				AttuneMark.ClearAll();
			}
		}
	}
}
