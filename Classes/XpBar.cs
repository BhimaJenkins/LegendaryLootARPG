using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// A thin XP bar at the bottom of the screen: "Warrior  Level 3  120 / 220 XP". Gold and pulsing when a level is
	/// ready to train. Hidden with the HUD, with no class, when the class system is off, or with Show XP bar off.
	/// </summary>
	public static class XpBar
	{
		private const float Width = 420f, Height = 8f;
		private static GameObject _root;
		private static RectTransform _fill;
		private static Image _fillImage;
		private static TextMeshProUGUI _label;
		private static float _gainShownUntil;
		private static float _gain;

		private static readonly Color Normal = new Color(0.45f, 0.75f, 1f, 0.95f);
		private static readonly Color Ready = new Color(1f, 0.8f, 0.25f, 1f);

		/// <summary>Shows "+N" beside the bar for a moment (XP from the last few seconds adds up).</summary>
		public static void Gained(float amount)
		{
			_gain = Time.time < _gainShownUntil ? _gain + amount : amount;
			_gainShownUntil = Time.time + 3f;
		}

		[HarmonyPatch(typeof(Hud), "Update")]
		private static class Patch_Update
		{
			private static void Postfix(Hud __instance)
			{
				try { Refresh(__instance); }
				catch (System.Exception e) { Plugin.Debug($"[XpBar] {e.Message}"); }
			}
		}

		private static void Refresh(Hud hud)
		{
			ClassSystem.Progress pr = ClassSystem.Mine;
			bool show = pr != null && Plugin.ShowXpBar.Value && Player.m_localPlayer != null && hud.m_rootObject != null;
			if (!show)
			{
				if (_root != null && _root.activeSelf) _root.SetActive(false);
				return;
			}
			if (_root == null) Build(hud);
			if (!_root.activeSelf) _root.SetActive(true);

			Data.ClassDef c = ClassSystem.Current;
			float need = ClassSystem.XpToNext(pr.Level);
			bool cap = need <= 0f;
			bool ready = ClassSystem.ReadyToTrain;
			float frac = cap ? 1f : Mathf.Clamp01(pr.Xp / need);
			_fill.anchorMax = new Vector2(frac, 1f);
			Color col = ready ? Color.Lerp(Ready, Color.white, 0.25f * (0.5f + 0.5f * Mathf.Sin(Time.time * 4f))) : Normal;
			_fillImage.color = col;

			string text = $"{c.Name}   Level {pr.Level}   ";
			if (cap) text += "MAX";
			else if (ready) text += $"<color=#FFD040>Level {pr.Level + 1} ready to train</color>   {pr.Xp:N0} / {need:N0} XP";
			else text += $"{pr.Xp:N0} / {need:N0} XP";
			if (Time.time < _gainShownUntil) text += $"   <color=#9FE0FF>+{_gain:N0}</color>";
			_label.text = text;
		}

		private static void Build(Hud hud)
		{
			_root = new GameObject("LLA_XpBar", typeof(RectTransform));
			_root.transform.SetParent(hud.m_rootObject.transform, false);
			var rt = (RectTransform)_root.transform;
			rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
			rt.pivot = new Vector2(0.5f, 0f);
			rt.sizeDelta = new Vector2(Width, Height);
			rt.anchoredPosition = new Vector2(0f, 14f);

			var bg = _root.AddComponent<Image>();
			bg.color = new Color(0f, 0f, 0f, 0.55f);
			bg.raycastTarget = false;

			var fillGo = new GameObject("Fill", typeof(RectTransform));
			fillGo.transform.SetParent(_root.transform, false);
			_fill = (RectTransform)fillGo.transform;
			_fill.anchorMin = Vector2.zero;
			_fill.anchorMax = new Vector2(0f, 1f);
			_fill.offsetMin = new Vector2(1f, 1f);
			_fill.offsetMax = new Vector2(-1f, -1f);
			_fillImage = fillGo.AddComponent<Image>();
			_fillImage.raycastTarget = false;

			var labelGo = new GameObject("Label", typeof(RectTransform));
			labelGo.transform.SetParent(_root.transform, false);
			var lrt = (RectTransform)labelGo.transform;
			lrt.anchorMin = new Vector2(0f, 1f);
			lrt.anchorMax = new Vector2(1f, 1f);
			lrt.pivot = new Vector2(0.5f, 0f);
			lrt.sizeDelta = new Vector2(200f, 22f);
			lrt.anchoredPosition = new Vector2(0f, 2f);
			_label = labelGo.AddComponent<TextMeshProUGUI>();
			TMP_Text any = hud.m_rootObject.GetComponentInChildren<TMP_Text>(true);
			if (any != null) _label.font = any.font;
			_label.fontSize = 15f;
			_label.alignment = TextAlignmentOptions.Bottom;
			_label.color = new Color(0.92f, 0.88f, 0.8f);
			_label.raycastTarget = false;
			_label.enableWordWrapping = false;
			_label.richText = true;
		}
	}
}
