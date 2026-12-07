using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using LegendaryLoot.Data;
using LegendaryLoot.Effects;
using UnityEngine;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// Hunter's Bond: a Hunter always has a pet beside them.
	///  - Chosen at the Hunter trainer from the pets unlocked so far (one more per boss beaten; classes.yml pets).
	///  - Its health and damage per hit come from the tier (bosses beaten) times the pet's own multipliers, the talents
	///    (PetHealth / PetDamage %) and the Pet health / armor / damage settings. Its attacks are scaled so their
	///    average hit matches, whatever the creature's vanilla numbers.
	///  - It belongs to this session: it isn't saved in the world, and spawns again next to you when you log in.
	///  - If it dies it comes back after 10 minutes. If you get far from it, it comes to you.
	///  - Hunger: a pet is happy for 30 minutes after it spawns or eats; then it's hungry and has half its health until
	///    you give it any food (use the food on it). A status icon and a message tell you.
	/// The pet is spawned and run by the hunter's own game (it owns the pet), so all of this is local.
	/// </summary>
	public static class HunterPet
	{
		private const string OwnerKey = "LLA_petOwner";       // on the pet: the owner's player ID
		private const string ChoiceKey = "LLA.pet.choice";      // on the player: the chosen pet's prefab
		private const string RespawnKey = "LLA.pet.respawnAt";  // on the player: world time the pet may come back
		private const string HappyKey = "LLA.pet.happyUntil";   // on the player: world time it gets hungry

		private static Character _pet;
		private static PetDef _petDef;
		private static float _avgHit = -1f;
		private static float _nextTick;
		private static bool _hungryShown;

		public static Character Pet => _pet != null && !_pet.IsDead() ? _pet : null;

		private static PetFile Data => DataStore.Classes.Pets ?? new PetFile();
		private static double Now => ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : 0d;

		/// <summary>True when the local player is a Hunter with the class system on.</summary>
		private static bool IsHunter() => ClassSystem.Enabled && ClassSystem.Current != null && ClassSystem.Current.Id == "Hunter";

		// ---------- pets and tiers ----------

		/// <summary>Bosses beaten, as a tier index (0 = none yet).</summary>
		public static int Tier()
		{
			Player p = Player.m_localPlayer;
			int tier = 0;
			List<PetTier> tiers = Data.Tiers;
			for (int i = 1; i < tiers.Count; i++)
			{
				string k = tiers[i].Key;
				if (string.IsNullOrEmpty(k)) continue;
				bool done = (ZoneSystem.instance != null && ZoneSystem.instance.GetGlobalKey(k)) || (p != null && p.HaveUniqueKey(k));
				if (done) tier = i;
			}
			return tier;
		}

		/// <summary>Every pet (built-in and from the Custom pets setting) whose prefab exists.</summary>
		public static List<PetDef> AllPets()
		{
			var list = new List<PetDef>();
			foreach (PetDef d in Data.Pets)
				if (ZNetScene.instance == null || ZNetScene.instance.GetPrefab(d.Prefab) != null) list.Add(d);
			foreach (PetDef d in CustomPets())
				if (ZNetScene.instance == null || ZNetScene.instance.GetPrefab(d.Prefab) != null) list.Add(d);
			return list;
		}

		public static List<PetDef> Unlocked()
		{
			int tier = Tier();
			var list = new List<PetDef>();
			foreach (PetDef d in AllPets())
				if (d.Unlock <= tier) list.Add(d);
			return list;
		}

		private static string _customText;
		private static List<PetDef> _custom = new List<PetDef>();

		/// <summary>Custom pets setting: Prefab:Size:Style:Unlocked by, comma-separated.</summary>
		private static List<PetDef> CustomPets()
		{
			string text = Plugin.CustomPets?.Value ?? "";
			if (text == _customText) return _custom;
			_customText = text;
			_custom = new List<PetDef>();
			foreach (string entry in text.Split(','))
			{
				string[] f = entry.Split(':');
				if (f.Length < 1 || string.IsNullOrWhiteSpace(f[0])) continue;
				var d = new PetDef { Prefab = f[0].Trim(), Name = f[0].Trim(), Style = f.Length > 2 ? f[2].Trim() : "All-rounder" };
				if (f.Length > 1 && float.TryParse(f[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float size)) d.Size = size;
				if (Data.Styles.TryGetValue(d.Style, out List<float> m) && m.Count >= 2) { d.Health = m[0]; d.Damage = m[1]; }
				if (f.Length > 3)
				{
					string boss = f[3].Trim();
					for (int i = 0; i < Data.Tiers.Count; i++)
						if (string.Equals(Data.Tiers[i].Boss, boss, StringComparison.OrdinalIgnoreCase)) d.Unlock = i;
				}
				_custom.Add(d);
			}
			return _custom;
		}

		/// <summary>The pet the player chose (or the first unlocked one).</summary>
		public static PetDef Chosen()
		{
			List<PetDef> unlocked = Unlocked();
			if (unlocked.Count == 0) return null;
			Player p = Player.m_localPlayer;
			if (p != null && p.m_customData.TryGetValue(ChoiceKey, out string prefab))
				foreach (PetDef d in unlocked)
					if (d.Prefab == prefab) return d;
			return unlocked[0];
		}

		public static void Choose(PetDef d)
		{
			Player p = Player.m_localPlayer;
			if (p == null || d == null) return;
			p.m_customData[ChoiceKey] = d.Prefab;
			if (Pet != null && _petDef != null && _petDef.Prefab != d.Prefab) Despawn();
		}

		// ---------- numbers ----------

		private static float Stat(string key) => PlayerStats.Get(Player.m_localPlayer, key);

		public static float MaxHealthFor(PetDef d, bool hungry)
		{
			List<PetTier> tiers = Data.Tiers;
			float baseHp = tiers.Count > 0 ? tiers[Mathf.Clamp(Tier(), 0, tiers.Count - 1)].Health : 100f;
			float hp = baseHp * d.Health * (1f + Stat("PetHealth") / 100f) * ((Plugin.PetHealth?.Value ?? 100f) / 100f);
			if (hungry) hp *= 0.5f;
			return Mathf.Max(1f, Mathf.Round(hp));
		}

		public static float DamageFor(PetDef d)
		{
			List<PetTier> tiers = Data.Tiers;
			float baseDmg = tiers.Count > 0 ? tiers[Mathf.Clamp(Tier(), 0, tiers.Count - 1)].Damage : 10f;
			return baseDmg * d.Damage * (1f + Stat("PetDamage") / 100f) * ((Plugin.PetDamage?.Value ?? 100f) / 100f);
		}

		public static bool Hungry
		{
			get
			{
				Player p = Player.m_localPlayer;
				if (p == null || !p.m_customData.TryGetValue(HappyKey, out string v)) return false;
				return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double until) && Now > until;
			}
		}

		private static void MakeHappy()
		{
			Player p = Player.m_localPlayer;
			if (p == null) return;
			p.m_customData[HappyKey] = (Now + Data.HappyMinutes * 60f).ToString("0", CultureInfo.InvariantCulture);
			_hungryShown = false;
		}

		private static double HappyLeft()
		{
			Player p = Player.m_localPlayer;
			if (p == null || !p.m_customData.TryGetValue(HappyKey, out string v)) return 0d;
			return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double until) ? Math.Max(0d, until - Now) : 0d;
		}

		// ---------- the pet's life: spawn, follow, keep up, die, come back ----------

		[HarmonyPatch(typeof(Player), nameof(Player.Update))]
		private static class Patch_Tick
		{
			private static void Postfix(Player __instance)
			{
				if (__instance != Player.m_localPlayer || Time.time < _nextTick) return;
				_nextTick = Time.time + 1f;
				try { Tick(__instance); }
				catch (Exception e) { Plugin.Debug($"[Pet] {e.Message}"); }
			}
		}

		private static void Tick(Player p)
		{
			if (_pet != null && _pet.IsDead()) _pet = null;
			if (!IsHunter() || p.IsDead() || ZNetScene.instance == null)
			{
				if (_pet != null && !IsHunter()) Despawn();
				return;
			}
			if (_pet == null) _pet = FindMine(p);

			PetDef want = Chosen();
			if (want == null) return;
			if (_pet != null && _petDef != null && _petDef.Prefab != want.Prefab) Despawn();

			if (_pet == null)
			{
				if (Now < RespawnAt(p)) return;
				Spawn(p, want);
				return;
			}

			ZNetView nv = _pet.m_nview;
			if (nv == null || !nv.IsValid()) { _pet = null; return; }
			if (!nv.IsOwner()) nv.ClaimOwnership();

			// Keep up: too far (or a portal later), it comes to you.
			if (Vector3.Distance(_pet.transform.position, p.transform.position) > 60f)
				_pet.transform.position = NearPlayer(p);

			// Health from the tier, talents and settings; halved while hungry.
			bool hungry = Hungry;
			float max = MaxHealthFor(_petDef ?? want, hungry);
			if (!Mathf.Approximately(_pet.GetMaxHealth(), max))
			{
				float frac = _pet.GetMaxHealth() > 0f ? _pet.GetHealth() / _pet.GetMaxHealth() : 1f;
				_pet.SetMaxHealth(max);
				_pet.SetHealth(Mathf.Min(max, Mathf.Max(1f, frac * max)));
			}
			HungerCue(p, hungry);
		}

		private static double RespawnAt(Player p) =>
			p.m_customData.TryGetValue(RespawnKey, out string v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double t) ? t : 0d;

		/// <summary>A pet of ours already in the world (after a reload, or when another script lost track of it).</summary>
		private static Character FindMine(Player p)
		{
			long id = p.GetPlayerID();
			foreach (Character c in Character.GetAllCharacters())
			{
				if (c == null || c.IsPlayer() || c.IsDead() || c.m_nview == null || !c.m_nview.IsValid()) continue;
				if (c.m_nview.GetZDO().GetLong(OwnerKey) != id) continue;
				_petDef = null;
				foreach (PetDef d in AllPets())
					if (Utils.GetPrefabName(c.gameObject) == d.Prefab) _petDef = d;
				_avgHit = AverageHit(c);
				EnsureTameable(c);
				return c;
			}
			return null;
		}

		private static Vector3 NearPlayer(Player p)
		{
			Vector2 r = UnityEngine.Random.insideUnitCircle.normalized * 2.5f;
			Vector3 pos = p.transform.position + new Vector3(r.x, 0.5f, r.y);
			if (ZoneSystem.instance != null && ZoneSystem.instance.GetSolidHeight(pos, out float h)) pos.y = h + 0.2f;
			return pos;
		}

		private static void Spawn(Player p, PetDef d)
		{
			GameObject prefab = ZNetScene.instance.GetPrefab(d.Prefab);
			if (prefab == null) { Plugin.Debug($"[Pet] no prefab {d.Prefab}"); return; }
			GameObject go = UnityEngine.Object.Instantiate(prefab, NearPlayer(p), Quaternion.LookRotation(p.transform.forward));
			Character c = go.GetComponent<Character>();
			if (c == null || c.m_nview == null || !c.m_nview.IsValid()) { UnityEngine.Object.Destroy(go); return; }

			ZDO zdo = c.m_nview.GetZDO();
			zdo.Persistent = false; // not saved in the world: it comes back with you next time
			zdo.Set(OwnerKey, p.GetPlayerID());
			zdo.Set(ZDOVars.s_tamedName, $"{p.GetPlayerName()}'s {d.Name}");
			c.SetLevel(1);
			c.SetTamed(true);
			if (c.GetComponent<MonsterAI>() is MonsterAI ai)
			{
				ai.SetFollowTarget(p.gameObject);
				zdo.Set(ZDOVars.s_follow, p.GetPlayerName());
				ai.m_consumeItems = null; // it eats what you give it, not what's on the ground
			}
			Procreation breed = go.GetComponent<Procreation>();
			if (breed != null) UnityEngine.Object.Destroy(breed);
			float size = d.Size * (Stat("PetAlpha") > 0f ? 1.25f : 1f);
			if (!Mathf.Approximately(size, 1f)) c.m_nview.SetLocalScale(go.transform.localScale * size);
			EnsureTameable(c);

			_pet = c;
			_petDef = d;
			_avgHit = AverageHit(c);
			MakeHappy(); // a pet spawns happy
			float max = MaxHealthFor(d, false);
			c.SetMaxHealth(max);
			c.SetHealth(max);
			p.m_customData.Remove(RespawnKey);
			Plugin.Debug($"[Pet] spawned {d.Name}: {max} health, {DamageFor(d):0} per hit (its average hit was {_avgHit:0}).");
		}

		/// <summary>
		/// Creatures the game can't tame (Bear, Abomination, Seeker...) get the game's own taming component on our
		/// side, so every pet has the same hover (Pet, Rename, hunger) and can be fed and told to follow or stay.
		/// </summary>
		private static void EnsureTameable(Character c)
		{
			if (c == null || c.GetComponent<Tameable>() != null || c.GetComponent<PetFeeder>() != null) return;
			try
			{
				Tameable t = c.gameObject.AddComponent<Tameable>();
				t.m_commandable = true;
			}
			catch (Exception e)
			{
				Plugin.Debug($"[Pet] couldn't add taming to {c.name}: {e.Message}");
				c.gameObject.AddComponent<PetFeeder>(); // still feedable
			}
		}

		public static void Despawn()
		{
			if (_pet != null && _pet.m_nview != null && _pet.m_nview.IsValid())
			{
				if (!_pet.m_nview.IsOwner()) _pet.m_nview.ClaimOwnership();
				ZNetScene.instance.Destroy(_pet.gameObject);
			}
			_pet = null;
			_petDef = null;
		}

		[HarmonyPatch(typeof(Character), nameof(Character.OnDeath))]
		private static class Patch_Death
		{
			private static void Prefix(Character __instance)
			{
				if (__instance == null || __instance != _pet) return;
				Player p = Player.m_localPlayer;
				if (p == null) return;
				float minutes = Data.RespawnMinutes * (Stat("PetQuickReturn") > 0f ? 0.5f : 1f);
				p.m_customData[RespawnKey] = (Now + minutes * 60f).ToString("0", CultureInfo.InvariantCulture);
				p.Message(MessageHud.MessageType.Center, $"Your {_petDef?.Name ?? "pet"} fell. It returns in {minutes:0} minutes.");
				_pet = null;
			}
		}

		// ---------- damage: the pet's hits are scaled to its target; armor setting on hits it takes ----------

		/// <summary>The average total damage of the creature's attacks (its weapons), for scaling.</summary>
		private static float AverageHit(Character c)
		{
			var h = c as Humanoid;
			if (h == null) return -1f;
			float sum = 0f;
			int n = 0;
			var items = new List<GameObject>();
			if (h.m_defaultItems != null) items.AddRange(h.m_defaultItems);
			if (h.m_randomWeapon != null) items.AddRange(h.m_randomWeapon);
			foreach (GameObject go in items)
			{
				ItemDrop drop = go != null ? go.GetComponent<ItemDrop>() : null;
				if (drop == null) continue;
				float d = drop.m_itemData.m_shared.m_damages.GetTotalDamage();
				if (d <= 0f) continue;
				sum += d;
				n++;
			}
			return n > 0 ? sum / n : -1f;
		}

		[HarmonyPatch(typeof(Character), nameof(Character.Damage))]
		private static class Patch_Damage
		{
			private static void Prefix(Character __instance, HitData hit)
			{
				if (hit == null || _pet == null) return;
				if (__instance == _pet)
				{
					float armor = Mathf.Clamp(Plugin.PetArmor?.Value ?? 0f, 0f, 90f);
					if (armor > 0f) hit.m_damage.Modify(1f - armor / 100f);
					return;
				}
				if (hit.GetAttacker() != _pet || _petDef == null) return;
				float target = DamageFor(_petDef);
				float avg = _avgHit > 0f ? _avgHit : hit.GetTotalDamage();
				if (avg > 0f) hit.m_damage.Modify(target / avg);
			}
		}

		// ---------- hunger: the cue, the hover text, feeding ----------

		private static void HungerCue(Player p, bool hungry)
		{
			const string seName = "LLA_PetHungry";
			int hash = seName.GetStableHashCode();
			SEMan seman = p.GetSEMan();
			if (hungry)
			{
				if (!seman.HaveStatusEffect(hash))
				{
					var se = ScriptableObject.CreateInstance<StatusEffect>();
					se.name = seName;
					se.m_name = "Your pet is hungry";
					se.m_tooltip = $"Your {_petDef?.Name ?? "pet"} has half its health until it eats. Use any food on it.";
					se.m_ttl = 0f; // until fed
					se.m_icon = HungryIcon();
					seman.AddStatusEffect(se, true, 0, 0f, 0);
				}
				if (!_hungryShown)
				{
					_hungryShown = true;
					p.Message(MessageHud.MessageType.Center, $"Your {_petDef?.Name ?? "pet"} is hungry. Give it any food.");
				}
			}
			else if (seman.HaveStatusEffect(hash)) seman.RemoveStatusEffect(hash, true);
		}

		private static Sprite _hungryIcon;

		/// <summary>The icon for "hungry": the pet's trophy if it has one, else cooked meat.</summary>
		private static Sprite HungryIcon()
		{
			string trophy = _petDef != null ? Trophy(_petDef.Prefab) : null;
			Sprite s = ItemIcon(trophy) ?? ItemIcon("CookedMeat");
			return s ?? _hungryIcon;
		}

		/// <summary>The pet's trophy item name (TrophyBoar...; "moose" -> TrophyMoose).</summary>
		public static string Trophy(string prefab) =>
			string.IsNullOrEmpty(prefab) ? null : "Trophy" + char.ToUpperInvariant(prefab[0]) + prefab.Substring(1);

		public static Sprite ItemIcon(string prefab)
		{
			if (string.IsNullOrEmpty(prefab) || ObjectDB.instance == null) return null;
			GameObject go = ObjectDB.instance.GetItemPrefab(prefab);
			ItemDrop d = go != null ? go.GetComponent<ItemDrop>() : null;
			return d != null && d.m_itemData.m_shared.m_icons.Length > 0 ? d.m_itemData.m_shared.m_icons[0] : null;
		}

		public static bool IsFood(ItemDrop.ItemData item) =>
			item != null && (item.m_shared.m_food > 0f || item.m_shared.m_foodStamina > 0f || item.m_shared.m_foodEitr > 0f);

		/// <summary>Feeds the pet one of that food. True if it ate.</summary>
		public static bool Feed(Character pet, Humanoid user, ItemDrop.ItemData item)
		{
			if (pet == null || pet != _pet || !(user is Player p) || p != Player.m_localPlayer || !IsFood(item)) return false;
			p.GetInventory().RemoveItem(item, 1);
			MakeHappy();
			p.Message(MessageHud.MessageType.Center, $"Your {_petDef?.Name ?? "pet"} is happy ({Data.HappyMinutes:0} minutes).");
			Tameable t = pet.GetComponent<Tameable>();
			if (t != null) t.m_sootheEffect.Create(pet.GetCenterPoint(), Quaternion.identity);
			Tick(p);
			return true;
		}

		/// <summary>The pet's hover line: hungry, or how long it stays happy.</summary>
		public static string HoverLine(Character pet)
		{
			if (pet == null || pet != _pet) return "";
			if (Hungry) return "\n<color=#E0A040>Hungry: use any food on it</color>";
			return $"\n<color=#A0D080>Happy ({Math.Ceiling(HappyLeft() / 60d):0} min)</color>";
		}

		[HarmonyPatch(typeof(Tameable), nameof(Tameable.UseItem))]
		private static class Patch_TameableFeed
		{
			private static bool Prefix(Tameable __instance, Humanoid user, ItemDrop.ItemData item, ref bool __result)
			{
				Character c = __instance.GetComponent<Character>();
				if (c == null || c != _pet || !IsFood(item)) return true;
				__result = Feed(c, user, item);
				return false;
			}
		}

		/// <summary>The game's own tame hunger doesn't apply to our pets (ours is the 30-minute happy timer).</summary>
		[HarmonyPatch(typeof(Tameable), nameof(Tameable.IsHungry))]
		private static class Patch_VanillaHunger
		{
			private static void Postfix(Tameable __instance, ref bool __result)
			{
				if (__result && _pet != null && __instance.gameObject == _pet.gameObject) __result = false;
			}
		}

		[HarmonyPatch(typeof(Tameable), nameof(Tameable.GetHoverText))]
		private static class Patch_TameableHover
		{
			private static void Postfix(Tameable __instance, ref string __result)
			{
				Character c = __instance.GetComponent<Character>();
				if (c != null && c == _pet) __result += HoverLine(c);
			}
		}
	}

	/// <summary>Hover text and feeding for a pet with no Tameable (Abomination, Seeker...).</summary>
	public class PetFeeder : MonoBehaviour, Hoverable, Interactable
	{
		private Character _c;
		private void Awake() => _c = GetComponent<Character>();

		public string GetHoverText() => _c == null ? "" : _c.GetHoverName() + HunterPet.HoverLine(_c);
		public string GetHoverName() => _c != null ? _c.GetHoverName() : "";
		public float GetHoverOffset() => 0f;
		public bool Interact(Humanoid user, bool hold, bool alt) => false;
		public bool UseItem(Humanoid user, ItemDrop.ItemData item) => HunterPet.Feed(_c, user, item);
	}
}
