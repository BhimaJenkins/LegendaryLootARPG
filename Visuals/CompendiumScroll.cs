using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace LegendaryLoot
{
	/// <summary>
	/// The Compendium's right-hand text (Character Sheet, Active Effects, Stats...) scrolls with the right stick at a
	/// steady speed on screen. The game moves the scrollbar by a share of its length, and only every tenth of a second,
	/// so a long page (Player Statistics) flew by and a shorter one (the Character Sheet) crawled. This scrolls by
	/// distance instead, every frame.
	/// </summary>
	[HarmonyPatch(typeof(TextsDialog), nameof(TextsDialog.UpdateGamepadInput))]
	public static class CompendiumScroll
	{
		private const float PixelsPerSecond = 700f; // at full stick, in the UI's reference pixels

		private static void Prefix(TextsDialog __instance, out float __state) =>
			__state = __instance.m_rightScrollbar != null ? __instance.m_rightScrollbar.value : -1f;

		private static void Postfix(TextsDialog __instance, float __state)
		{
			Scrollbar bar = __instance.m_rightScrollbar;
			if (__state < 0f || bar == null || !bar.gameObject.activeSelf || !ZInput.IsExclusiveGamepadActive()) return;
			float y = ZInput.GetJoyRightStickY();
			if (Mathf.Abs(y) < 0.1f) return;
			ScrollRect scroll = __instance.m_textArea != null ? __instance.m_textArea.GetComponentInParent<ScrollRect>() : null;
			if (scroll == null || scroll.content == null) return;
			RectTransform view = scroll.viewport != null ? scroll.viewport : (RectTransform)scroll.transform;
			float overflow = scroll.content.rect.height - view.rect.height;
			if (overflow <= 1f) return;
			// Same direction as the game (its value goes down as the stick pushes y up), by distance.
			bar.value = Mathf.Clamp01(__state - y * PixelsPerSecond * Time.unscaledDeltaTime / overflow);
		}
	}
}
