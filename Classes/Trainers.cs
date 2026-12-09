using System;
using System.Collections.Generic;
using HarmonyLib;
using LegendaryLoot.Data;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// Class trainers (classes.yml, each class's "trainer"): one hammer piece per class in the Misc tab, free to place
	/// and remove. Each is a Viking (Valheim's own player body, no AI) wearing the class's gear, running a vanilla
	/// Trader whose shop lists the class choice and level training (TrainerShop), with the usual Sell gear button.
	/// You can build a trainer for any class you've played; with no class yet, any trainer.
	/// The look is saved on the placed piece (the same values a player's gear uses), so everyone sees the same Viking.
	/// </summary>
	public static class Trainers
	{
		public const string Prefix = "LLA_Trainer_";
		internal static readonly Dictionary<string, GameObject> Prefabs = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
		private static GameObject _holder;
		private static bool _built;

		public static string ClassOf(GameObject go)
		{
			if (go == null) return null;
			string name = Utils.GetPrefabName(go);
			return name.StartsWith(Prefix, StringComparison.Ordinal) ? name.Substring(Prefix.Length) : null;
		}

		// ---------- registration (like the stalls: once both the piece list and the item list exist) ----------

		[HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.Awake))]
		private static class Patch_Scene
		{
			[HarmonyPriority(Priority.Low)]
			private static void Postfix() => TryBuild();
		}

		[HarmonyPatch(typeof(ObjectDB), nameof(ObjectDB.Awake))]
		private static class Patch_Db
		{
			[HarmonyPriority(Priority.Low)]
			private static void Postfix() => TryBuild();
		}

		private static void TryBuild()
		{
			ZNetScene scene = ZNetScene.instance;
			if (scene == null || ObjectDB.instance == null || ObjectDB.instance.m_items.Count == 0) return;
			try
			{
				if (!_built)
				{
					_built = true;
					_holder = new GameObject("LLA_TrainerPrefabs");
					_holder.SetActive(false);
					Object.DontDestroyOnLoad(_holder);
					foreach (ClassDef c in DataStore.Classes.Classes)
					{
						GameObject prefab = Build(c, scene);
						if (prefab != null) Prefabs[c.Id] = prefab;
					}
				}
				foreach (GameObject prefab in Prefabs.Values)
				{
					if (!scene.m_prefabs.Contains(prefab)) scene.m_prefabs.Add(prefab);
					scene.m_namedPrefabs[prefab.name.GetStableHashCode()] = prefab;
				}
				AddToHammer();
			}
			catch (Exception ex) { Plugin.Log.LogError($"Couldn't build the class trainers: {ex}"); }
		}

		private static void AddToHammer()
		{
			GameObject hammer = ObjectDB.instance.GetItemPrefab("Hammer");
			PieceTable table = hammer != null ? hammer.GetComponent<ItemDrop>().m_itemData.m_shared.m_buildPieces : null;
			if (table == null) return;
			foreach (KeyValuePair<string, GameObject> kv in Prefabs)
			{
				Piece piece = kv.Value.GetComponent<Piece>();
				if (piece.m_icon == null) piece.m_icon = IconFor(DataStore.Classes.Find(kv.Key));
				if (!table.m_pieces.Contains(kv.Value)) table.m_pieces.Add(kv.Value);
			}
		}

		/// <summary>Only trainers you may build show in the hammer (Misc tab): classes you've played, or any with none.</summary>
		[HarmonyPatch(typeof(PieceTable), nameof(PieceTable.UpdateAvailable))]
		private static class Patch_Available
		{
			[HarmonyPriority(Priority.Last)]
			private static void Postfix(PieceTable __instance)
			{
				if (Prefabs.Count == 0 || __instance.m_availablePiecesByCategory == null) return;
				int misc = (int)Piece.PieceCategory.Misc;
				foreach (KeyValuePair<string, GameObject> kv in Prefabs)
				{
					Piece piece = kv.Value.GetComponent<Piece>();
					if (piece == null || !__instance.m_pieces.Contains(kv.Value)) continue;
					bool allowed = MayBuild(kv.Key);
					List<Piece> cat = misc < __instance.m_availablePiecesByCategory.Count ? __instance.m_availablePiecesByCategory[misc] : null;
					if (!allowed)
					{
						__instance.m_availablePieces.Remove(piece);
						foreach (List<Piece> list in __instance.m_availablePiecesByCategory) list?.Remove(piece);
						continue;
					}
					if (!__instance.m_availablePieces.Contains(piece)) __instance.m_availablePieces.Add(piece);
					if (cat != null && !cat.Contains(piece)) cat.Add(piece);
				}
			}
		}

		public static bool MayBuild(string classId)
		{
			if (!ClassSystem.Enabled || Player.m_localPlayer == null) return false;
			return !ClassSystem.AnyPlayed() || ClassSystem.HasPlayed(classId);
		}

		// ---------- the prefab ----------

		private static GameObject Build(ClassDef c, ZNetScene scene)
		{
			TrainerDef t = c.Trainer ?? new TrainerDef();
			GameObject body = scene.GetPrefab("Player");
			if (body == null) { Plugin.Log.LogWarning("Class trainers: the Player prefab wasn't found."); return null; }

			var root = new GameObject(Prefix + c.Id);
			root.transform.SetParent(_holder.transform, false);
			root.layer = LayerMask.NameToLayer("piece");
			ZNetView nview = root.AddComponent<ZNetView>();
			nview.m_persistent = true;
			Piece piece = root.AddComponent<Piece>();
			piece.m_name = string.IsNullOrEmpty(t.Name) ? c.Name + " Trainer" : t.Name;
			piece.m_description = string.IsNullOrEmpty(t.Description) ? $"Trains {c.Name}s." : t.Description;
			piece.m_category = Piece.PieceCategory.Misc;
			piece.m_usage = Piece.UsageTagFlags.Misc;
			piece.m_canBeRemoved = true;
			piece.m_resources = new Piece.Requirement[0];
			GameObject floor = scene.GetPrefab("wood_floor_1x1");
			Piece floorPiece = floor != null ? floor.GetComponent<Piece>() : null;
			if (floorPiece != null)
			{
				piece.m_placeEffect = floorPiece.m_placeEffect;
				piece.m_destroyedLootPrefab = null;
			}

			GameObject npc;
			bool was = ZNetView.m_forceDisableInit;
			ZNetView.m_forceDisableInit = true;
			try { npc = Object.Instantiate(body, root.transform, false); }
			finally { ZNetView.m_forceDisableInit = was; }
			npc.name = "LLA_TrainerNpc_" + c.Id;
			npc.transform.localPosition = Vector3.zero;
			npc.transform.localRotation = Quaternion.identity;

			Strip(npc);
			VisEquipment vis = npc.GetComponent<VisEquipment>();
			if (vis != null) vis.m_nViewOverride = nview; // the look is read from (and saved on) the piece
			foreach (Animator a in npc.GetComponentsInChildren<Animator>(true))
			{
				a.applyRootMotion = false;
				a.fireEvents = false;
			}
			int layer = LayerMask.NameToLayer("piece");
			foreach (Collider col in npc.GetComponentsInChildren<Collider>(true))
			{
				col.gameObject.layer = layer;
				col.isTrigger = false;
			}

			Trader trader = npc.AddComponent<Trader>();
			trader.m_name = piece.m_name;
			trader.m_standRange = 12f;
			trader.m_greetRange = 5f;
			trader.m_byeRange = 8f;
			trader.m_hoverOffset = 0f;
			trader.m_items = new List<Trader.TradeItem>();
			trader.m_useItems = new List<Trader.TraderUseItem>();
			trader.m_hideDialogDelay = 6f;
			trader.m_randomTalkInterval = 45f;
			trader.m_dialogHeight = 2.2f;
			trader.m_randomTalk = new List<string>(t.Talk ?? new List<string>());
			trader.m_randomGreets = new List<string> { "Well met." };
			trader.m_randomGoodbye = new List<string> { "Train hard." };
			trader.m_randomStartTrade = new List<string> { "Ready to learn?" };
			trader.m_randomBuy = new List<string> { "Good." };
			trader.m_randomSell = new List<string> { "That'll do." };
			trader.m_randomGiveItemNo = new List<string> { "I don't need that." };
			trader.m_randomUseItemAlreadyRecieved = new List<string> { "You already gave me that." };
			trader.m_randomTalkConditionals = new List<Trader.ConditionalDialog>();
			trader.m_randomTalkFX = new EffectList();
			trader.m_randomGreetFX = new EffectList();
			trader.m_randomGoodbyeFX = new EffectList();
			trader.m_randomStartTradeFX = new EffectList();
			trader.m_randomBuyFX = new EffectList();
			trader.m_randomSellFX = new EffectList();
			npc.AddComponent<TrainerNpc>().ClassId = c.Id;

			piece.m_icon = IconFor(c);
			Plugin.Log.LogInfo($"Class trainer {piece.m_name} built.");
			return root;
		}

		private static readonly HashSet<string> Keep = new HashSet<string> { "VisEquipment", "Trader", "TrainerNpc", "LODGroup" };

		/// <summary>Only the body, its look and collision stay: the player's scripts and physics go.</summary>
		private static void Strip(GameObject go)
		{
			for (int pass = 0; pass < 4; pass++)
			{
				bool left = false;
				MonoBehaviour[] all = go.GetComponentsInChildren<MonoBehaviour>(true);
				for (int i = all.Length - 1; i >= 0; i--)
				{
					MonoBehaviour mb = all[i];
					if (mb == null || Keep.Contains(mb.GetType().Name)) continue;
					Object.DestroyImmediate(mb);
					if (mb != null) left = true;
				}
				if (!left) break;
			}
			foreach (Rigidbody rb in go.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(rb);
			foreach (Camera cam in go.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(cam.gameObject);
			foreach (AudioListener al in go.GetComponentsInChildren<AudioListener>(true)) Object.DestroyImmediate(al);
		}

		// ---------- gear ----------

		/// <summary>
		/// Finds an item by its prefab name or by the name you see in game ("Hood of Ask"), case ignored. If nothing
		/// matches exactly, the one item whose in-game name contains the text.
		/// </summary>
		public static GameObject Item(string name)
		{
			if (string.IsNullOrEmpty(name) || ObjectDB.instance == null) return null;
			GameObject go = ObjectDB.instance.GetItemPrefab(name);
			if (go != null) return go;
			GameObject partial = null;
			int partials = 0;
			foreach (GameObject i in ObjectDB.instance.m_items)
			{
				if (i == null) continue;
				if (string.Equals(i.name, name, StringComparison.OrdinalIgnoreCase)) return i;
				ItemDrop d = i.GetComponent<ItemDrop>();
				if (d == null) continue;
				string shown = Localization.instance != null ? Localization.instance.Localize(d.m_itemData.m_shared.m_name) : d.m_itemData.m_shared.m_name;
				if (string.Equals(shown, name, StringComparison.OrdinalIgnoreCase)) return i;
				if (shown.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) { partial = i; partials++; }
			}
			return partials == 1 ? partial : null;
		}

		public static Sprite IconOf(ClassDef c) => IconFor(c);

		private static Sprite IconFor(ClassDef c)
		{
			if (c?.Trainer == null || ObjectDB.instance == null) return null;
			var names = new List<string>();
			if (!string.IsNullOrEmpty(c.Trainer.Icon)) names.Add(c.Trainer.Icon);
			for (int i = c.Trainer.Gear.Count - 1; i >= 0; i--) names.Add(c.Trainer.Gear[i]); // the weapon is usually last
			foreach (string n in names)
			{
				ItemDrop d = Item(n)?.GetComponent<ItemDrop>();
				if (d != null && d.m_itemData.m_shared.m_icons.Length > 0) return d.m_itemData.m_shared.m_icons[0];
			}
			return null;
		}
	}
}
