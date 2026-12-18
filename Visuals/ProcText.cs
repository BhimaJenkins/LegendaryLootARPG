using TMPro;
using UnityEngine;

namespace LegendaryLoot
{
	/// <summary>
	/// A short word over your head for a talent going off ("Overload!"): it pops in (a quick swell past full size,
	/// then settles), holds, and fades out, all in about 1.75 s, following you as you move.
	/// </summary>
	public static class ProcText
	{
		public const float Duration = 1.75f;

		public static void Show(string text, Color color, Transform follow, float height = 2.4f, float size = 34f)
		{
			if (Hud.instance == null || Hud.instance.m_rootObject == null || follow == null) return;
			try
			{
				var go = new GameObject("LLA_ProcText", typeof(RectTransform));
				go.transform.SetParent(Hud.instance.m_rootObject.transform, false);
				TextMeshProUGUI t = UiText.Add(go, TooltipFonts.Get(FontRole.Heading));
				t.text = text;
				t.color = color;
				t.fontSize = size;
				t.alignment = TextAlignmentOptions.Center;
				t.enableWordWrapping = false;
				t.raycastTarget = false;
				try { t.outlineWidth = 0.2f; t.outlineColor = new Color32(0, 0, 0, 255); } catch { /* font without outline */ }
				((RectTransform)go.transform).sizeDelta = new Vector2(600f, 80f);
				var anim = go.AddComponent<Anim>();
				anim.Follow = follow;
				anim.Height = height;
				anim.Text = t;
				anim.Update();
			}
			catch (System.Exception ex) { Plugin.Debug($"Proc text: {ex.Message}"); }
		}

		private class Anim : MonoBehaviour
		{
			public Transform Follow;
			public float Height;
			public TextMeshProUGUI Text;
			private float _t;

			public void Update()
			{
				_t += Time.deltaTime;
				if (_t >= Duration || Follow == null || Text == null) { Destroy(gameObject); return; }

				// Pop: 0.6 -> 1.15 in 0.12 s, settle to 1 by 0.25 s. Fade: full until 0.9 s, then out by the end.
				float scale = _t < 0.12f ? Mathf.Lerp(0.6f, 1.15f, _t / 0.12f)
					: _t < 0.25f ? Mathf.Lerp(1.15f, 1f, (_t - 0.12f) / 0.13f) : 1f;
				float alpha = _t < 0.9f ? Mathf.Min(1f, _t / 0.06f) : 1f - (_t - 0.9f) / (Duration - 0.9f);
				transform.localScale = new Vector3(scale, scale, 1f);
				Text.alpha = Mathf.Clamp01(alpha);

				Camera cam = Utils.GetMainCamera();
				if (cam == null) return;
				Vector3 world = Follow.position + Vector3.up * (Height + 0.3f * Mathf.Clamp01(_t / Duration));
				Vector3 screen = cam.WorldToScreenPoint(world);
				if (screen.z < 0f) { Text.alpha = 0f; return; }
				var parent = transform.parent as RectTransform;
				Canvas canvas = GetComponentInParent<Canvas>();
				Camera uiCam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
				if (parent != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, uiCam, out Vector2 local))
					((RectTransform)transform).localPosition = local;
			}
		}
	}
}
