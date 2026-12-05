using System;
using System.Collections.Generic;
using HarmonyLib;
using LegendaryLoot.Data;
using UnityEngine;
using Random = UnityEngine.Random;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// A class trainer's Viking: dressed in the class's gear, turns to face you, greets you the first time, and talks
	/// now and then. The look (body, hair, gear) is written once on the placed piece by whoever owns it, the same way
	/// a player's gear is saved, so every player sees it; the building ghost gets it directly.
	/// </summary>
	public class TrainerNpc : MonoBehaviour
	{
		public string ClassId;
		private const string LookKey = "LLA.trainerLook"; // which look is saved on the piece (changes when classes.yml does)

		private ZNetView _nview;
		private VisEquipment _vis;
		private bool _greeted;

		public ClassDef Class => DataStore.Classes.Find(ClassId);
		public bool Live => _nview != null && _nview.IsValid();

		private void Awake()
		{
			_nview = GetComponentInParent<ZNetView>();
			_vis = GetComponent<VisEquipment>();
			Look look = LookFor(Class);
			if (look != null && _vis != null) look.ApplyTo(_vis); // the ghost (and the first frame) shows the gear too
		}

		private void Update()
		{
			if (!Live) return;
			ZDO zdo = _nview.GetZDO();
			Look look = LookFor(Class);
			if (look != null && _nview.IsOwner() && zdo.GetInt(LookKey) != look.Id)
			{
				look.Save(zdo);
				zdo.Set(LookKey, look.Id);
			}

			Player p = Player.GetClosestPlayer(transform.position, 12f);
			if (p == null) { _greeted = false; return; }
			Vector3 to = p.transform.position - transform.position;
			to.y = 0f;
			if (to.sqrMagnitude > 0.01f)
				transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 120f * Time.deltaTime);
			if (!_greeted && p == Player.m_localPlayer && to.magnitude < 5f) _greeted = true;
		}

		public static TrainerNpc Of(Trader t) => t != null ? t.GetComponent<TrainerNpc>() : null;

		// ---------- the look ----------

		private class Look
		{
			public int Model;
			public Vector3 Skin = Vector3.one, HairColor = Vector3.one;
			public int Hair, Beard;
			public int Helmet, Chest, Legs, Shoulder, Utility, Right, Left;
			public int Id => (Model, Skin, HairColor, Hair, Beard, Helmet, Chest, Legs, Shoulder, Utility, Right, Left).GetHashCode() | 1;

			public void ApplyTo(VisEquipment v)
			{
				v.m_modelIndex = Model;
				v.m_skinColor = Skin;
				v.m_hairColor = HairColor;
				v.m_hairItem = Hair;
				v.m_beardItem = Beard;
				v.m_helmetItem = Helmet;
				v.m_chestItem = Chest;
				v.m_legItem = Legs;
				v.m_shoulderItem = Shoulder;
				v.m_utilityItem = Utility;
				v.m_rightItem = Right;
				v.m_leftItem = Left;
			}

			public void Save(ZDO z)
			{
				z.Set(ZDOVars.s_modelIndex, Model);
				z.Set(ZDOVars.s_skinColor, Skin);
				z.Set(ZDOVars.s_hairColor, HairColor);
				z.Set(ZDOVars.s_hairItem, Hair);
				z.Set(ZDOVars.s_beardItem, Beard);
				z.Set(ZDOVars.s_helmetItem, Helmet);
				z.Set(ZDOVars.s_chestItem, Chest);
				z.Set(ZDOVars.s_legItem, Legs);
				z.Set(ZDOVars.s_shoulderItem, Shoulder);
				z.Set(ZDOVars.s_utilityItem, Utility);
				z.Set(ZDOVars.s_rightItem, Right);
				z.Set(ZDOVars.s_leftItem, Left);
			}
		}

		private static readonly Dictionary<string, Look> Looks = new Dictionary<string, Look>(StringComparer.OrdinalIgnoreCase);
		private static readonly HashSet<string> Warned = new HashSet<string>();

		private static Vector3 Vec(List<float> l, Vector3 fallback) => l != null && l.Count >= 3 ? new Vector3(l[0], l[1], l[2]) : fallback;
		private static int Hash(string s) => string.IsNullOrEmpty(s) ? 0 : s.GetStableHashCode();

		private static ClassFile _lookFile;

		private static Look LookFor(ClassDef c)
		{
			if (c == null) return null;
			if (_lookFile != DataStore.Classes) { _lookFile = DataStore.Classes; Looks.Clear(); } // classes.yml reloaded
			if (Looks.TryGetValue(c.Id, out Look cached)) return cached;
			if (ObjectDB.instance == null || ObjectDB.instance.m_items.Count == 0) return null;
			TrainerDef t = c.Trainer ?? new TrainerDef();
			var look = new Look
			{
				Model = string.Equals(t.Body, "female", StringComparison.OrdinalIgnoreCase) ? 1 : 0,
				Skin = Vec(t.SkinColor, Vector3.one),
				HairColor = Vec(t.HairColor, new Vector3(0.3f, 0.2f, 0.1f)),
				Hair = Hash(t.Hair),
				Beard = Hash(t.Beard),
			};
			foreach (string name in t.Gear ?? new List<string>())
			{
				GameObject item = Trainers.Item(name);
				ItemDrop drop = item != null ? item.GetComponent<ItemDrop>() : null;
				if (drop == null)
				{
					if (Warned.Add(c.Id + name))
						Plugin.Log.LogWarning($"classes.yml: {c.Name} trainer's gear '{name}' isn't an item (try lla-items <part of the name>).");
					continue;
				}
				int h = Hash(item.name);
				switch (drop.m_itemData.m_shared.m_itemType)
				{
					case ItemDrop.ItemData.ItemType.Helmet: look.Helmet = h; break;
					case ItemDrop.ItemData.ItemType.Chest: look.Chest = h; break;
					case ItemDrop.ItemData.ItemType.Legs: look.Legs = h; break;
					case ItemDrop.ItemData.ItemType.Shoulder: look.Shoulder = h; break;
					case ItemDrop.ItemData.ItemType.Utility: look.Utility = h; break;
					case ItemDrop.ItemData.ItemType.Bow:
					case ItemDrop.ItemData.ItemType.Shield:
					case ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft:
					case ItemDrop.ItemData.ItemType.Torch:
						look.Left = h; break;
					default: look.Right = h; break;
				}
			}
			Looks[c.Id] = look;
			return look;
		}

		// ---------- the vanilla Trader, steered (it expects Haldor's animations) ----------

		[HarmonyPatch(typeof(Trader), nameof(Trader.Update))]
		private static class Patch_Update
		{
			private static bool Prefix(Trader __instance) => Of(__instance) == null;
		}

		[HarmonyPatch(typeof(Trader), nameof(Trader.RandomTalk))]
		private static class Patch_RandomTalk
		{
			private static bool Prefix(Trader __instance)
			{
				TrainerNpc v = Of(__instance);
				if (v == null) return true;
				if (!v.Live || StoreGui.IsVisible() || !Player.IsPlayerInRange(__instance.transform.position, __instance.m_greetRange)) return false;
				if (__instance.m_randomTalk.Count > 0)
					__instance.Say(__instance.m_randomTalk[Random.Range(0, __instance.m_randomTalk.Count)], "");
				return false;
			}
		}

		[HarmonyPatch(typeof(Trader), nameof(Trader.Say), typeof(string), typeof(string))]
		private static class Patch_Say
		{
			private static bool Prefix(Trader __instance, string text)
			{
				TrainerNpc v = Of(__instance);
				if (v == null) return true;
				if (v.Live && Chat.instance != null)
					Chat.instance.SetNpcText(__instance.gameObject, Vector3.up * __instance.m_dialogHeight, 20f, __instance.m_hideDialogDelay, "", text, false);
				return false;
			}
		}

		private const string MetKey = "LLA.trainersMet";

		[HarmonyPatch(typeof(Trader), nameof(Trader.Interact))]
		private static class Patch_Interact
		{
			private static bool Prefix(Trader __instance, Humanoid character, ref bool __result)
			{
				TrainerNpc v = Of(__instance);
				if (v == null) return true;
				if (!v.Live) { __result = false; return false; }
				if (!ClassSystem.Enabled)
				{
					(character as Player)?.Message(MessageHud.MessageType.Center, "The class system is off (configuration manager: 6 - Classes / Enabled).");
					__result = false;
					return false;
				}
				return true;
			}

			private static void Postfix(Trader __instance, Humanoid character)
			{
				TrainerNpc v = Of(__instance);
				if (v == null || character != Player.m_localPlayer || !ClassSystem.Enabled) return;
				string greeting = v.Class?.Trainer?.Greeting;
				Player p = (Player)character;
				p.m_customData.TryGetValue(MetKey, out string met);
				var set = new HashSet<string>((met ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
				if (string.IsNullOrEmpty(greeting) || set.Contains(v.ClassId)) return;
				set.Add(v.ClassId);
				p.m_customData[MetKey] = string.Join(",", set);
				__instance.Say(greeting, "");
			}
		}
	}
}
