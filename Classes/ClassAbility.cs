using System;
using System.Reflection;
using HarmonyLib;
using LegendaryLoot.Data;
using LegendaryLoot.Effects;
using LegendaryLoot.Powers;
using UnityEngine;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// Class resources and abilities (phase 7). Each class fills a resource (0-100) by playing its way; when it's full,
	/// the right trigger (controller) or the Class ability key (keyboard) spends it all on the class ability.
	/// Which ability: the side whose first major passive you have; with both, the side with more points (a tie goes to
	/// side A).
	///
	/// Sharing the button with Keen Combat: RT and Z are also Keen Combat's weapon skill. When the ability is ready,
	/// the press goes to the ability, and Keen Combat (and the game's own attack on RT) doesn't see that press at all
	/// until the button is let go. When it isn't ready, nothing here touches the button.
	///
	/// Done so far: the Hunter. Instinct fills from bow, crossbow, spear, knife, fist and axe hits, perfect dodges, and (when
	/// your ability is Call of the Wild) your pets' hits, and never drains:
	/// you can save it for when you need it (it's kept with the character, per class). Marksman ability: Hawkeye.
	/// Tamer ability: Call of the Wild (your pets heal to full and hit harder, and spirit wolves join for a while).
	/// Warrior: Wrath fills from hits dealt (heavy attacks more) and taken (bigger hits more) and drains after 5 s out of
	/// combat. Abilities: Blitz (Weapon Master), Unbroken (Shieldwall).
	/// </summary>
	public static class ClassAbility
	{
		public const float FullBar = 100f;
		public const int ComboMax = 5;   // Rogue: combo points
		/// <summary>The resource's top: 100, or 5 combo points for the Rogue.</summary>
		public static float Max => IsCombo ? ComboMax : FullBar;
		/// <summary>The Rogue's resource is combo points (whole points, 0 to 5), usable from 1.</summary>
		public static bool IsCombo => Current() == "Rogue";
		public const float InstinctPerHit = 4f, InstinctPerDodge = 10f;
		// Wrath (Warrior): fills from the hits you deal (heavy attacks twice as much) and the hits you take (bigger hits
		// give more), and drains once you've been out of combat for a while.
		public const float WrathPerHit = 3f, WrathPerHeavyHit = 6f, WrathTakenScale = 25f, WrathTakenMin = 2f, WrathTakenMax = 15f;
		public const float WrathDrainDelay = 5f, WrathDrainPerSecond = 4f;
		private const string SaveKey = "LLA.resource."; // + class id, in the character's saved data

		public const float HawkeyeSeconds = 10f;
		public const string ReadySound = "hawkeyeready.ogg";   // audio folder: plays (for you) when Instinct fills
		public const string TempestReadySound = "tempestready.ogg";
		public const string ArmyReadySound = "armyready.ogg";   // audio folder: plays (for you) when a Seidr's Ether fills
		public const string ComboFullSound = "combofull.ogg";   // audio folder: plays (for you) at 5 combo points
		public const string WarriorReadyFx = "vfx_archerytarget_bullseye_quint";
		public const string WarriorReadySound = "sfx_bear_claw_attack slash";  // the prefab's name has a space in it
		private const string ActiveIcon = "hawkeyeactive.png"; // textures folder: the buff icon while Hawkeye runs
		private static bool _wasReady, _wasFull;
		private static Sprite _activeIcon, _tempestIcon;
		private const string TempestIcon = "tempest.png";    // textures folder: the buff icon while Tempest runs
		public const int HawkeyePierce = 2; // enemies each shot passes through
		public const int CallWolves = 2;    // spirit wolves Call of the Wild summons
		public const float TempestSeconds = 8f, TempestCastSpeed = 30f;

		public static float Value { get; private set; }
		private static float _lastGain = -100f, _nextDrainSave;
		private static string _for; // the class the value belongs to

		/// <summary>The resource's name for the current class, or null if the class has none (yet).</summary>
		public static string ResourceName
		{
			get
			{
				switch (Current())
				{
					case "Hunter": return "Instinct";
					case "Warrior": return "Wrath";
					case "Mage": return "Ether";
					case "Rogue": return "Combo Points";
					default: return null;
				}
			}
		}

		/// <summary>The ability the current class has right now ("Hawkeye"), or null.</summary>
		public static string AbilityName
		{
			get
			{
				int side = AbilitySide();
				switch (Current())
				{
					case "Hunter": return side == 0 ? "Hawkeye" : side == 1 ? "Call of the Wild" : null;
					case "Warrior": return side == 0 ? "Blitz" : side == 1 ? "Unbroken" : null;
					case "Mage": return side == 0 ? "Tempest" : side == 1 ? "Army of the Dead" : null;
					case "Rogue": return side == 0 ? "Shadow Dance" : side == 1 ? "Reaver's Cross" : null;
					default: return null;
				}
			}
		}

		/// <summary>True if the ability works in this build.</summary>
		public static bool AbilityActive
		{
			get
			{
				string a = AbilityName;
				return a == "Hawkeye" || a == "Call of the Wild" || a == "Blitz" || a == "Unbroken" || a == "Tempest" || a == "Shadow Dance" || a == "Army of the Dead";
			}
		}

		/// <summary>The amount the ability can first be used at: Wrath at 50 (a weaker version; full at 100), the rest at 100.</summary>
		public static float Threshold => Current() == "Warrior" ? 50f : IsCombo ? 1f : Max;

		/// <summary>True when the resource is full (the strongest version).</summary>
		public static bool Full => Value >= Max;

		/// <summary>True while an ability is running (no Instinct then, so it can't chain back to back).</summary>
		public static bool Running => Buffs.Has("hawkeye") || Buffs.Has("callwild") || Buffs.Has("blitz") || Buffs.Has("unbroken") || Buffs.Has("tempest") || Buffs.Has("shadowdance") || Buffs.Has("armydead");

		public static bool Ready => AbilityActive && Value >= Threshold;

		private static string Current()
		{
			ClassDef c = ClassSystem.Current;
			return c?.Id;
		}

		/// <summary>0 = side A, 1 = side B, -1 = no ability yet (no first major).</summary>
		public static int AbilitySide()
		{
			TalentTree tree = ClassSystem.Tree;
			if (tree == null) return -1;
			string p = ClassSystem.Current.Id.Substring(0, 1);
			bool a = ClassSystem.Rank(p + "-AM1") > 0, b = ClassSystem.Rank(p + "-BM1") > 0;
			if (a && b) return ClassSystem.SpentOnSide(1) > ClassSystem.SpentOnSide(0) ? 1 : 0;
			return a ? 0 : b ? 1 : -1;
		}

		/// <summary>Adds to the resource of the given class, if that's your current class.</summary>
		public static void Gain(float amount, string classId)
		{
			if (Current() != classId) return;
			Gain(amount);
		}

		public static void Gain(float amount)
		{
			if (!ClassSystem.Enabled || ResourceName == null || AbilityName == null) return;
			if (Current() == "Warrior") amount *= 1f + PlayerStats.Get(Player.m_localPlayer, "WrathGain") / 100f;
			if (Running) return; // no Instinct while the ability is running, so it can't chain back to back
			Sync();
			Value = Mathf.Min(Max, Value + amount);
			if (IsCombo) Value = Mathf.Round(Value);
			_lastGain = Time.time;
			Save();
		}

		/// <summary>Switching class (or character) loads that class's saved resource.</summary>
		private static void Sync()
		{
			Player p = Player.m_localPlayer;
			string c = Current();
			string who = c == null || p == null ? null : p.GetPlayerID() + c;
			if (who == _for) return;
			_for = who;
			Value = 0f;
			if (who != null && p.m_customData.TryGetValue(SaveKey + c, out string v)
			    && float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f))
				Value = Mathf.Clamp(f, 0f, Max);
			_wasReady = Value >= Threshold; // no "ready" cue just for logging in with a full bar
			_wasFull = Value >= Max;
		}

		private static void Save()
		{
			Player p = Player.m_localPlayer;
			string c = Current();
			if (p == null || c == null) return;
			p.m_customData[SaveKey + c] = Value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
		}

		// ---------- filling, draining, input ----------

		[HarmonyPatch(typeof(Player), nameof(Player.RPC_HitWhileDodging))]
		private static class Patch_Dodge
		{
			private static void Postfix(Player __instance)
			{
				if (__instance != Player.m_localPlayer) return;
				Gain(InstinctPerDodge, "Hunter");
				// The game calls this once per hit dodged through, so one roll through a pack could give 5 points.
				// One combo point per dodge.
				if (!_dodgeGave) { _dodgeGave = true; Gain(1f, "Rogue"); RogueEffects.PerfectDodge(__instance); }
			}
		}

		private static bool _dodgeGave;

		/// <summary>Each new dodge can give its combo point again.</summary>
		[HarmonyPatch(typeof(Player), nameof(Player.Dodge))]
		private static class Patch_NewDodge
		{
			private static void Postfix(Player __instance) { if (__instance == Player.m_localPlayer) _dodgeGave = false; }
		}

		/// <summary>Runs before everything else in the player's update (Keen Combat reads its button afterwards).</summary>
		[HarmonyPatch(typeof(Player), nameof(Player.Update))]
		private static class Patch_Tick
		{
			[HarmonyPriority(Priority.First)]
			private static void Prefix(Player __instance)
			{
				if (__instance != Player.m_localPlayer) return;
				try { Tick(__instance); }
				catch (Exception e) { Plugin.Debug($"[Ability] {e.Message}"); }
			}
		}

		/// <summary>True while a press that went to the ability is still held: Keen Combat and the attack don't see it.</summary>
		public static bool Swallowing { get; private set; }
		private static bool _rtWas, _keyWas;

		private static void Tick(Player p)
		{
			Sync();
			if (ResourceName == null) { Swallowing = false; return; }

			// Wrath drains once you've been out of combat (no hits dealt or taken) for a while.
			// Ether (Mage) drains the same way, out of combat.
			if ((Current() == "Warrior" || Current() == "Mage") && Value > 0f && !Running && !WarriorEffects.InCombat && Time.time - _lastGain > WrathDrainDelay)
			{
				Value = Mathf.Max(0f, Value - WrathDrainPerSecond * Time.deltaTime);
				if (Time.time >= _nextDrainSave || Value <= 0f) { _nextDrainSave = Time.time + 2f; Save(); }
			}

			// Just became ready: the crow feathers gather in (the crow death burst, played backward) with its sound.
			bool ready = Ready, full = Ready && Full;
			if ((ready && !_wasReady) || (full && !_wasFull))
			{
				if (Current() == "Warrior")
				{
					// Wrath at 50 and at 100: a half-size bullseye on you, and a claw slash.
					ReverseVfx.PlayAttached(WarriorReadyFx, p.transform, null, 6f, 0.5f);
					Spawn(WarriorReadySound, p);
				}
				else if (Current() == "Mage")
				{
					if (ready && !_wasReady) LegendaryLoot.SoundLibrary.PlayAt(AbilityName == "Army of the Dead" ? ArmyReadySound : TempestReadySound, p.GetCenterPoint(), 1f, 30f);
				}
				else if (IsCombo)
				{
					// Combo points: usable from the first point, so no cue then; a sound once all 5 are built.
					if (full && !_wasFull) LegendaryLoot.SoundLibrary.PlayAt(ComboFullSound, p.GetCenterPoint(), 1f, 30f);
				}
				else
				{
					ReverseVfx.Play("vfx_crow_death", p.GetCenterPoint(), p.transform, 1.5f, 3f); // 50% faster, without its 3 s of empty start
					LegendaryLoot.SoundLibrary.PlayAt(ReadySound, p.GetCenterPoint(), 1f, 30f);
				}
			}
			_wasReady = ready;
			_wasFull = full;

			float rt = ReadRightTrigger();
			bool rtHeld = rt > 0.5f;
			bool keyHeld = Plugin.ClassAbilityKey != null && Plugin.ClassAbilityKey.Value.IsPressed();
			bool rtDown = rtHeld && !_rtWas, keyDown = keyHeld && !_keyWas;
			_rtWas = rtHeld;
			_keyWas = keyHeld;

			if (Swallowing)
			{
				if (!rtHeld && !keyHeld) Swallowing = false;
				return;
			}
			if ((rtDown || keyDown) && Ready && CanUse(p))
			{
				// Blitz with a bow, knife, fists...: as if Blitz were on cooldown. The press isn't swallowed, so Keen
				// Combat (or another mod on the same button) still gets it; a short note now and then, never spammed.
				if (AbilityName == "Blitz" && !WarriorAbilities.CanBlitz(p.GetCurrentWeapon()))
				{
					NoBlitzNote(p);
					return;
				}
				Use(p);
				Swallowing = true;
			}
		}

		private static ItemDrop.ItemData _notedWeapon;
		private static float _notedAt = -999f;
		private const float NoteEvery = 60f;

		/// <summary>Once per weapon you draw (and at most once a minute for the same one).</summary>
		private static void NoBlitzNote(Player p)
		{
			ItemDrop.ItemData w = p.GetCurrentWeapon();
			if (w == _notedWeapon && Time.time - _notedAt < NoteEvery) return;
			_notedWeapon = w;
			_notedAt = Time.time;
			p.Message(MessageHud.MessageType.TopLeft, "Blitz needs a melee weapon (not bows, knives or fists)");
		}

		private static bool CanUse(Player p)
		{
			if (p.IsDead() || p.InPlaceMode() || TalentScreen.IsOpen) return false;
			if (InventoryGui.IsVisible() || StoreGui.IsVisible() || Minimap.IsOpen() || Menu.IsVisible()) return false;
			if (Chat.instance != null && Chat.instance.HasFocus()) return false;
			if (global::Console.IsVisible() || TextInput.IsVisible() || Hud.IsPieceSelectionVisible()) return false;
			return true;
		}

		private static void Use(Player p)
		{
			bool full = Value >= Max;
			float spent = Value;
			Value = 0f;
			Save();
			switch (AbilityName)
			{
				case "Blitz":
					WarriorAbilities.Blitz(p, full);
					break;
				case "Unbroken":
					WarriorAbilities.Unbroken(p, full);
					break;
				case "Hawkeye":
					Buffs.Add("hawkeye", 1f, HawkeyeSeconds, 1);
					Buffs.Add("drawSpeed", 50f, HawkeyeSeconds, 1);
					Buffs.Add("spearSpeed", 25f, HawkeyeSeconds, 1);
					p.Message(MessageHud.MessageType.Center, "Hawkeye!");
					LegendaryLoot.Powers.Fx.BroadcastOn("vfx_archerytarget_bullseye", p, null, 6f, 1f, chest: true);
					LegendaryLoot.Powers.Fx.Broadcast("sfx_charred_archer_bow_release", p.GetCenterPoint(), 1f); // the game's own sound prefab
					ShowIcon(p, "Hawkeye", "+50% draw and reload speed, +25% spear attack speed, and your shots pierce.", HawkeyeSeconds);
					break;
				case "Tempest":
					Buffs.Add("tempest", 1f, TempestSeconds, 1);
					Buffs.Add("castSpeed", TempestCastSpeed, TempestSeconds, 1);
					p.Message(MessageHud.MessageType.Center, "Tempest!");
					LegendaryLoot.Powers.Fx.BroadcastOn("fx_redlightning_burst", p, null, 6f, 1f, chest: true);
					if (_tempestIcon == null) _tempestIcon = LegendaryLoot.Weathering.LoadOverride(TempestIcon, 0, quiet: true);
					ShowIcon(p, "Tempest", $"Spells cost no Eitr and cast {TempestCastSpeed:0}% faster.", TempestSeconds, _tempestIcon);
					break;
				case "Shadow Dance":
					RogueEffects.ShadowDance(p, Mathf.RoundToInt(spent));
					break;
				case "Army of the Dead":
					SeidrEffects.ArmyOfTheDead(p);
					break;
				case "Call of the Wild":
					Buffs.Add("callwild", 1f, HunterPet.CallSeconds, 1);
					p.Message(MessageHud.MessageType.Center, "Call of the Wild!");
					Spawn("sfx_wolf_hit", p); // the wolves arriving
					HunterPet.CallOfTheWild(p, CallWolves, HunterPet.CallSeconds);
					ShowIcon(p, "Call of the Wild", $"Your pets deal +{HunterPet.CallDamage:0}% damage, and spirit wolves fight beside you.",
						HunterPet.CallSeconds, HunterPet.ItemIcon("TrophyWolf"));
					break;
			}
		}

		/// <summary>The buff icon with its countdown, top right with the game's other timed effects.</summary>
		public static void ShowIcon(Player p, string name, string tooltip, float seconds, Sprite icon = null)
		{
			if (_activeIcon == null) _activeIcon = LegendaryLoot.Weathering.LoadOverride(ActiveIcon, 0, quiet: true);
			var se = ScriptableObject.CreateInstance<StatusEffect>();
			se.name = "LLA_" + name.Replace(" ", "");
			se.m_name = name;
			se.m_tooltip = tooltip;
			se.m_ttl = seconds;
			se.m_icon = icon != null ? icon : _activeIcon;
			p.GetSEMan().AddStatusEffect(se, true, 0, 0f, 0);
		}

		private static void Spawn(string name, Player p)
		{
			GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(name) : null;
			if (prefab == null) return;
			ReverseVfx.SpawnLocal(prefab, p.GetCenterPoint(), 1f, null, p.transform);
		}

		// ---------- the right trigger: read the way Keen Combat reads it, if it's installed ----------

		private static MethodInfo _keenRead;
		private static bool _keenLooked;

		private static float ReadRightTrigger()
		{
			if (!_keenLooked)
			{
				_keenLooked = true;
				_keenRead = AccessTools.Method("KeenCombat.Plugin:ReadRightTrigger");
			}
			if (_keenRead != null)
			{
				try { return (float)_keenRead.Invoke(null, null); }
				catch { _keenRead = null; }
			}
			try { return ZInput.GetJoyRTrigger(); }
			catch { return 0f; }
		}

		// ---------- keeping the press away from Keen Combat and the attack ----------

		/// <summary>Keen Combat's weapon skill input (its Player.Update postfix) skips the press the ability took.</summary>
		[HarmonyPatch]
		private static class Patch_KeenCombat
		{
			private static bool Prepare() => TargetMethod() != null;

			private static MethodBase TargetMethod()
			{
				Type t = AccessTools.TypeByName("KeenCombat.Patches.AttackInputPatch");
				return t != null ? AccessTools.Method(t, "Postfix") : null;
			}

			private static bool Prefix() => !Swallowing;
		}

		/// <summary>The game's attack on RT ("JoyAttack") doesn't see the press either.</summary>
		[HarmonyPatch(typeof(ZInput), nameof(ZInput.GetButton))]
		private static class Patch_Button
		{
			private static void Postfix(string name, ref bool __result)
			{
				if (__result && Swallowing && name == "JoyAttack") __result = false;
			}
		}

		[HarmonyPatch(typeof(ZInput), nameof(ZInput.GetButtonDown))]
		private static class Patch_ButtonDown
		{
			private static void Postfix(string name, ref bool __result)
			{
				if (__result && Swallowing && name == "JoyAttack") __result = false;
			}
		}
	}
}
