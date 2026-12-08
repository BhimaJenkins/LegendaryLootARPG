using System.Collections.Generic;
using HarmonyLib;
using LegendaryLoot.Classes;
using TMPro;
using UnityEngine;

namespace LegendaryLoot
{
	/// <summary>
	/// Hunter pets and spirit wolves (anyone's): a taller health bar over their head with "current / max" written on it.
	/// </summary>
	public static class PetHealthBar
	{
		private const string LabelName = "LLA_PetHealth";
		private const float Taller = 2.2f;   // the bar's height, times the game's
		private const float FontSize = 10f;

		[HarmonyPatch(typeof(EnemyHud), nameof(EnemyHud.UpdateHuds))]
		private static class Patch_Update
		{
			private static void Postfix(EnemyHud __instance)
			{
				foreach (KeyValuePair<Character, EnemyHud.HudData> kv in __instance.m_huds)
				{
					Character c = kv.Key;
					EnemyHud.HudData hud = kv.Value;
					if (c == null || hud == null || hud.m_gui == null || hud.m_healthSlow == null || !HunterPet.IsAnyPet(c)) continue;
					TextMeshProUGUI label = Label(hud);
					if (label == null) continue;
					float hp = Mathf.Max(0f, c.GetHealth());
					float max = Mathf.Max(1f, c.GetMaxHealth());
					label.text = $"{Mathf.CeilToInt(hp):N0} / {Mathf.CeilToInt(max):N0}";
				}
			}
		}

		private static TextMeshProUGUI Label(EnemyHud.HudData hud)
		{
			Transform found = hud.m_gui.transform.Find(LabelName);
			if (found != null) return found.GetComponent<TextMeshProUGUI>();
			if (hud.m_name == null) return null;
			var health = hud.m_healthSlow.transform.parent as RectTransform;
			if (health == null) return null;

			// Taller bar: stretch the whole health group (its bars and background) up and down.
			health.localScale = new Vector3(health.localScale.x, health.localScale.y * Taller, health.localScale.z);

			// The numbers sit on the bar but outside the stretched group, so they aren't squashed.
			GameObject go = Object.Instantiate(hud.m_name.gameObject, health.parent, false);
			go.name = LabelName;
			foreach (Component comp in go.GetComponents<Component>())
				if (comp is MonoBehaviour mb && !(mb is TextMeshProUGUI)) Object.Destroy(mb); // no Localize etc.
			var rt = (RectTransform)go.transform;
			rt.anchorMin = health.anchorMin;
			rt.anchorMax = health.anchorMax;
			rt.pivot = health.pivot;
			rt.anchoredPosition = health.anchoredPosition;
			rt.sizeDelta = new Vector2(health.rect.width, health.rect.height * Taller);
			rt.localScale = Vector3.one;
			rt.SetAsLastSibling();
			var tmp = go.GetComponent<TextMeshProUGUI>();
			tmp.alignment = TextAlignmentOptions.Center;
			tmp.enableAutoSizing = false;
			tmp.fontSize = FontSize;
			tmp.color = Color.white;
			tmp.enableWordWrapping = false;
			tmp.overflowMode = TextOverflowModes.Overflow;
			tmp.raycastTarget = false;
			// The outline needs the text's material, which a hud still being set up may not have yet: then it goes without.
			try
			{
				tmp.outlineWidth = 0.3f;
				tmp.outlineColor = new Color32(0, 0, 0, 255);
			}
			catch (System.Exception) { }
			return tmp;
		}
	}
}
