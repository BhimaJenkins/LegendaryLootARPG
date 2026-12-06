using TMPro;
using UnityEngine;

namespace LegendaryLoot
{
	/// <summary>
	/// Adds a TextMeshPro text with its font already set. A plain AddComponent wakes the text up before we can give it a
	/// font, and TMP then looks for its default font (LiberationSans SDF, which Valheim doesn't ship) and logs a
	/// warning for every text. So: add it while the object is inactive, set the font, then turn the object back on.
	/// </summary>
	public static class UiText
	{
		private static TMP_FontAsset _fallback;

		public static TextMeshProUGUI Add(GameObject go, TMP_FontAsset font)
		{
			bool wasActive = go.activeSelf;
			go.SetActive(false);
			var t = go.AddComponent<TextMeshProUGUI>();
			t.font = font != null ? font : Fallback();
			go.SetActive(wasActive);
			return t;
		}

		/// <summary>Any font the game has loaded (its own UI fonts), for texts whose font is set a moment later.</summary>
		private static TMP_FontAsset Fallback()
		{
			if (_fallback != null) return _fallback;
			foreach (TMP_FontAsset f in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
				if (f != null) { _fallback = f; break; }
			return _fallback;
		}
	}
}
