using System;
using System.Collections.Generic;
using HarmonyLib;
using LegendaryLoot.Core;
using UnityEngine;

namespace LegendaryLoot.Effects
{
	/// <summary>
	/// Throwable affix: the weapon's secondary attack throws it, the way a spear is thrown (Valheim's own spear throw,
	/// with the weapon's own damage and skill). The weapon lands where it hits and is picked up again, unless
	/// something recalls it. Spears already throw, so they don't get this affix.
	/// </summary>
	public static class ThrowWeapon
	{
		public const string Id = "Throwable";
		private static Attack _spearThrow;
		private static readonly HashSet<ItemDrop.ItemData> Thrown = new HashSet<ItemDrop.ItemData>();

		public static bool HasAffix(ItemDrop.ItemData item, string id)
		{
			MagicItem m = item?.GetMagic();
			if (m == null) return false;
			foreach (RolledAffix a in m.Affixes)
				if (string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase)) return true;
			return false;
		}

		/// <summary>The Flint Spear's throw, borrowed as the template for every thrown weapon.</summary>
		private static Attack SpearThrow()
		{
			if (_spearThrow != null) return _spearThrow;
			GameObject spear = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab("SpearFlint") : null;
			ItemDrop drop = spear != null ? spear.GetComponent<ItemDrop>() : null;
			_spearThrow = drop?.m_itemData?.m_shared?.m_secondaryAttack;
			return _spearThrow;
		}

		private static bool CanThrow(ItemDrop.ItemData w)
		{
			if (w == null || !HasAffix(w, Id)) return false;
			if (w.m_shared.m_skillType == Skills.SkillType.Spears) return false;   // already thrown the vanilla way
			ItemCategory c = ItemClassifier.Classify(w.m_shared);
			return c == ItemCategory.OneHanded || c == ItemCategory.TwoHanded || c == ItemCategory.TwoHandedLeft;
		}

		/// <summary>For this one attack, the weapon's secondary attack is the spear throw (put back right after).</summary>
		[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack))]
		private static class Patch_StartAttack
		{
			private static void Prefix(Humanoid __instance, bool secondaryAttack, out KeyValuePair<ItemDrop.ItemData, Attack> __state)
			{
				__state = default;
				if (!secondaryAttack || !(__instance is Player p) || p != Player.m_localPlayer) return;
				ItemDrop.ItemData w = p.GetCurrentWeapon();
				if (!CanThrow(w)) return;
				Attack spear = SpearThrow();
				if (spear == null) return;
				__state = new KeyValuePair<ItemDrop.ItemData, Attack>(w, w.m_shared.m_secondaryAttack);
				w.m_shared.m_secondaryAttack = spear;
				Thrown.Add(w);
			}

			private static Exception Finalizer(Exception __exception, KeyValuePair<ItemDrop.ItemData, Attack> __state)
			{
				if (__state.Key != null) __state.Key.m_shared.m_secondaryAttack = __state.Value;
				return __exception;
			}
		}

		/// <summary>The flying projectile shows the thrown weapon instead of a spear (on the thrower's screen).</summary>
		[HarmonyPatch(typeof(Projectile), nameof(Projectile.Setup))]
		private static class Patch_Look
		{
			private static void Postfix(Projectile __instance, ItemDrop.ItemData item)
			{
				if (item == null || !Thrown.Remove(item) || item.m_dropPrefab == null) return;
				try
				{
					Transform model = item.m_dropPrefab.transform.Find("attach");
					if (model == null) return;
					foreach (Renderer r in __instance.GetComponentsInChildren<Renderer>())
						if (!(r is ParticleSystemRenderer) && !(r is TrailRenderer)) r.enabled = false;
					GameObject look = UnityEngine.Object.Instantiate(model.gameObject, __instance.transform);
					look.transform.localPosition = Vector3.zero;
					look.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
					foreach (Collider c in look.GetComponentsInChildren<Collider>()) UnityEngine.Object.Destroy(c);
					foreach (Rigidbody b in look.GetComponentsInChildren<Rigidbody>()) UnityEngine.Object.Destroy(b);
				}
				catch (Exception e) { Plugin.Debug($"[Throw] look: {e.Message}"); }
			}
		}
	}
}
