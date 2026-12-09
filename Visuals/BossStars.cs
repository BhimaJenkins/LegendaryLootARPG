using System.Collections.Generic;
using HarmonyLib;
using LegendaryLoot.Enemies;
using UnityEngine;
using UnityEngine.UI;

namespace LegendaryLoot.Visuals
{
	/// <summary>
	/// Boss stars don't change the boss's level, so vanilla's boss bar shows none. This draws a centred row of
	/// the enemy bar's own star picture just above the boss's name.
	/// </summary>
	public static class BossStars
	{
		private const string RowName = "LLA_BossStars";
		private const float Size = 26f, Gap = 4f;
		private static Sprite _star;

		[HarmonyPatch(typeof(EnemyHud), nameof(EnemyHud.UpdateHuds))]
		private static class Patch_UpdateHuds
		{
			private static void Postfix(EnemyHud __instance)
			{
				foreach (KeyValuePair<Character, EnemyHud.HudData> kv in __instance.m_huds)
				{
					Character c = kv.Key;
					EnemyHud.HudData hud = kv.Value;
					if (c == null || hud?.m_name == null || !c.IsBoss()) continue;
					try { Show(hud, Mathf.Max(0, BossScaling.StarsOf(c)), __instance); }
					catch (System.Exception ex) { Plugin.Debug($"Boss stars: {ex.Message}"); }
				}
			}
		}

		private static void Show(EnemyHud.HudData hud, int stars, EnemyHud enemyHud)
		{
			RectTransform name = hud.m_name.rectTransform;
			Transform found = name.Find(RowName);
			if (stars <= 0)
			{
				if (found != null) found.gameObject.SetActive(false);
				return;
			}
			Sprite sprite = Star(enemyHud);
			if (sprite == null) return;

			RectTransform row;
			if (found == null)
			{
				var go = new GameObject(RowName, typeof(RectTransform));
				row = (RectTransform)go.transform;
				row.SetParent(name, false);
				row.anchorMin = row.anchorMax = new Vector2(0.5f, 1f);
				row.pivot = new Vector2(0.5f, 0f);
				row.anchoredPosition = new Vector2(0f, 2f);
			}
			else row = (RectTransform)found;
			row.gameObject.SetActive(true);

			// Make or show one image per star, centred.
			while (row.childCount < stars)
			{
				var s = new GameObject("star", typeof(RectTransform), typeof(Image));
				s.transform.SetParent(row, false);
				var img = s.GetComponent<Image>();
				img.sprite = sprite;
				img.preserveAspect = true;
				img.raycastTarget = false;
			}
			float width = stars * Size + (stars - 1) * Gap;
			row.sizeDelta = new Vector2(width, Size);
			for (int i = 0; i < row.childCount; i++)
			{
				var rt = (RectTransform)row.GetChild(i);
				bool on = i < stars;
				rt.gameObject.SetActive(on);
				if (!on) continue;
				rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
				rt.pivot = new Vector2(0f, 0.5f);
				rt.sizeDelta = new Vector2(Size, Size);
				rt.anchoredPosition = new Vector2(i * (Size + Gap), 0f);
			}
		}

		/// <summary>The star picture from the normal enemy bar (its 1-star row).</summary>
		private static Sprite Star(EnemyHud enemyHud)
		{
			if (_star != null) return _star;
			GameObject baseHud = enemyHud != null ? enemyHud.m_baseHud : null;
			if (baseHud == null) return null;
			foreach (string rowName in new[] { "level_2", "level_3" })
			{
				Transform r = baseHud.transform.Find(rowName);
				if (r == null) continue;
				foreach (Image img in r.GetComponentsInChildren<Image>(true))
					if (img.sprite != null) { _star = img.sprite; return _star; }
			}
			return null;
		}
	}
}
