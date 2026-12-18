using TMPro;
using UnityEngine;

namespace LegendaryLoot
{
	/// <summary>
	/// A short word over your head for a talent going off ("Overload!"), in Valheim's Norse font with a slowly
	/// shifting gradient: it pops in (a quick swell past full size, then settles), holds still for half a second,
	/// then drifts up slowly and fades out quickly, about 1.5 s in all, following you as you move.
	/// </summary>
	public static class ProcText
	{
		public const float Duration = 1.5f, HoldStill = 0.5f, FadeStart = 1.0f, Rise = 0.15f;

		public static void Show(string text, Color[] colors, Transform follow, float height = 2.4f, float size = 40f)
		{
			if (Hud.instance == null || Hud.instance.m_rootObject == null || follow == null) return;
			try
			{
				var go = new GameObject("LLA_ProcText", typeof(RectTransform));
				go.transform.SetParent(Hud.instance.m_rootObject.transform, false);
				TextMeshProUGUI t = UiText.Add(go, TooltipStyle.FindGameFont("Norse") ?? TooltipFonts.Get(FontRole.Heading));
				t.text = text;
				t.color = Color.white;
				t.enableVertexGradient = colors != null && colors.Length > 0;
				t.fontSize = size;
				t.alignment = TextAlignmentOptions.Center;
				t.enableWordWrapping = false;
				t.raycastTarget = false;
				// A thin black stroke on this text's own copy of the material (never the game's). The letters are
				// fattened a little first (face dilate) so the stroke sits around them rather than eating into them,
				// which is what turned them solid black before; extra padding keeps it from being clipped.
				try
				{
					Material m = t.fontMaterial;   // an instance for this text only
					m.EnableKeyword("OUTLINE_ON");
					m.SetFloat("_FaceDilate", 0.2f);
					m.SetFloat("_OutlineWidth", 0.18f);
					m.SetColor("_OutlineColor", Color.black);
					m.SetFloat("_OutlineSoftness", 0f);
					t.fontMaterial = m;
					t.extraPadding = true;
				}
				catch { /* a material without a stroke: plain text */ }
				((RectTransform)go.transform).sizeDelta = new Vector2(600f, 80f);
				var anim = go.AddComponent<Anim>();
				anim.Follow = follow;
				anim.Height = height;
				anim.Text = t;
				anim.Colors = colors;
				anim.Update();
			}
			catch (System.Exception ex) { Plugin.Debug($"Proc text: {ex.Message}"); }
		}

		/// <summary>Orange, yellow and light blue: Overload's colours.</summary>
		public static readonly Color[] Storm =
		{
			new Color(1f, 0.55f, 0.12f), new Color(1f, 0.88f, 0.25f), new Color(0.55f, 0.82f, 1f),
		};

		private class Anim : MonoBehaviour
		{
			private Color At(float p)
			{
				int n = Colors.Length;
				p = Mathf.Repeat(p, n);
				int i = Mathf.FloorToInt(p);
				return Color.Lerp(Colors[i % n], Colors[(i + 1) % n], Mathf.SmoothStep(0f, 1f, p - i));
			}

			public Transform Follow;
			public float Height;
			public TextMeshProUGUI Text;
			public Color[] Colors;
			private float _t;

			public void Update()
			{
				_t += Time.deltaTime;
				if (_t >= Duration || Follow == null || Text == null) { Destroy(gameObject); return; }

				// Pop: 0.6 -> 1.15 in 0.12 s, settle to 1 by 0.25 s. Full until FadeStart, then out quickly.
				float scale = _t < 0.12f ? Mathf.Lerp(0.6f, 1.15f, _t / 0.12f)
					: _t < 0.25f ? Mathf.Lerp(1.15f, 1f, (_t - 0.12f) / 0.13f) : 1f;
				float alpha = _t < FadeStart ? Mathf.Min(1f, _t / 0.06f) : 1f - (_t - FadeStart) / (Duration - FadeStart);
				alpha = Mathf.Clamp01(alpha);
				transform.localScale = new Vector3(scale, scale, 1f);
				Text.alpha = alpha;
				if (Colors != null && Colors.Length > 0)
				{
					// The colours flow across the word: each corner a little further along the cycle.
					float phase = _t * 1.6f;
					Text.colorGradient = new VertexGradient(At(phase), At(phase + 0.5f), At(phase + 0.35f), At(phase + 0.85f));
				}

				Camera cam = Utils.GetMainCamera();
				if (cam == null) return;
				float rise = _t <= HoldStill ? 0f : Rise * (_t - HoldStill) / (Duration - HoldStill);   // still at first, then a slow drift
				Vector3 world = Follow.position + Vector3.up * (Height + rise);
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
