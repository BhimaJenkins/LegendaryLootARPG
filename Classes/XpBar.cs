using HarmonyLib;
using LegendaryLoot.Visuals;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// The class XP bar along the bottom of the screen: a weathered bar with your level in a box on its left, your class
	/// name (Spectral SC Bold) and "4,050 / 5,220 XP" (Faculty Glyphic) inside it, and three arrows on its right when a
	/// level is ready to train. Hidden with the HUD, with no class, when the class system is off, or with Show XP bar off.
	/// </summary>
	public static class XpBar
	{
		// Reference 1920x1080 HUD units.
		// K scales the bar's height, padding and text (1 = a 30-unit bar; 0.5 = half as tall), from the XP bar size
		// setting. The XP bar opacity setting fades the whole bar, text included. Changing either rebuilds the bar.
		private static float K = 0.5f;
		private const float Width = 820f;
		private static float Height => 30f * K;
		private static float Bottom => 4f * K;
		private static float Border => 2f * K;
		private static float Pad => 14f * K;
		private static float _builtSize = -1f;

		private static GameObject _root, _arrows;
		private static Image _fill, _resFill, _resBreak;
		private static GameObject _res, _combo;
		private static Image[] _pips, _pipEdges;
		private static TextMeshProUGUI _comboText;
		private static int _shownPips;
		private static float _pipPopUntil;
		private static float PipSize => Mathf.Max(11f, Height * 0.85f);
		private static float PipLift => Border * 2f + 7f * K;   // the gap between the circles and the XP bar
		private static TextMeshProUGUI _resName, _resValue;
		private static TextMeshProUGUI _level, _name, _xp, _gainLabel;
		private static float _gainShownUntil;
		private static float _gain;

		private static readonly Color Edge = new Color(0.72f, 0.68f, 0.64f, 0.9f);       // the thin light outline
		private static readonly Color Track = new Color(0.20f, 0.15f, 0.12f, 0.92f);     // empty part of the bar
		private static readonly Color BoxColor = new Color(0.16f, 0.12f, 0.10f, 0.95f);  // the level box
		private static readonly Color FillColor = new Color(0.50f, 0.30f, 0.62f, 1f);    // purple XP
		private static readonly Color LevelText = new Color(0.93f, 0.48f, 0.18f);        // orange level number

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
			float size = Mathf.Clamp(Plugin.XpBarSize?.Value ?? 0.5f, 0.3f, 1.5f);
			if (_root != null && !Mathf.Approximately(size, _builtSize)) { Object.Destroy(_root); _root = null; }
			if (_root == null) { K = size; _builtSize = size; Build(hud); }
			_root.GetComponent<CanvasGroup>().alpha = Mathf.Clamp(Plugin.XpBarOpacity?.Value ?? 0.8f, 0.2f, 1f);
			if (!_root.activeSelf) _root.SetActive(true);

			Data.ClassDef c = ClassSystem.Current;
			float need = ClassSystem.XpToNext(pr.Level);
			bool cap = need <= 0f;
			bool ready = ClassSystem.ReadyToTrain;
			_fill.fillAmount = cap ? 1f : Mathf.Clamp01(pr.Xp / need);

			_level.text = pr.Level.ToString();
			_name.text = c != null ? c.Name : "";
			_xp.text = cap ? "MAX" : $"{pr.Xp:N0} / {need:N0} XP";

			// The arrows: only with a level ready to train, bobbing gently.
			if (_arrows.activeSelf != ready) _arrows.SetActive(ready);
			if (ready)
				((RectTransform)_arrows.transform).anchoredPosition = new Vector2(8f * K, (2f + 2.5f * Mathf.Sin(Time.time * 4f)) * K);

			bool gain = Time.time < _gainShownUntil;
			_gainLabel.text = gain ? $"+{_gain:N0} XP" : "";

			// The class resource (Instinct...), just above: only once the class has an ability.
			string res = ClassAbility.ResourceName, ability = ClassAbility.AbilityName;
			bool showRes = res != null && ability != null;
			bool combo = showRes && ClassAbility.IsCombo;
			if (_res.activeSelf != (showRes && !combo)) _res.SetActive(showRes && !combo);
			if (_combo.activeSelf != combo) _combo.SetActive(combo);
			if (combo) RefreshCombo(c);
			else if (showRes)
			{
				Color mid = TalentScreen.PaletteFor(c?.Id).Mid;
				_resFill.color = mid;
				_resFill.fillAmount = ClassAbility.Value / ClassAbility.Max;
				// Wrath's first break point (50): a notch across the bar.
				bool notch = ClassAbility.Threshold < ClassAbility.Max && !ClassAbility.IsCombo;
				if (_resBreak.gameObject.activeSelf != notch) _resBreak.gameObject.SetActive(notch);
				if (notch) ((RectTransform)_resBreak.transform).anchorMin = ((RectTransform)_resBreak.transform).anchorMax = new Vector2(ClassAbility.Threshold / ClassAbility.Max, 0.5f);
				_resName.text = res;
				if (!ClassAbility.AbilityActive) _resValue.text = $"{ability}: not active yet";
				else if (ClassAbility.Ready)
				{
					string key = ZInput.IsGamepadActive() ? "RT" : Plugin.ClassAbilityKey.Value.MainKey.ToString();
					float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 6f);
					string tier = ClassAbility.IsCombo ? $" {ClassAbility.Value:0}/{ClassAbility.Max:0}"
						: ClassAbility.Threshold < ClassAbility.Max ? (ClassAbility.Full ? " (full)" : " (half)") : "";
					_resValue.text = $"<alpha=#{Mathf.RoundToInt(pulse * 255f):X2}>{ability}{tier} ready ({key})";
				}
				else _resValue.text = $"{ClassAbility.Value:0} / {ClassAbility.Max:0}";
			}

			// Talent cooldown icons, just above the resource bar (or the XP bar when there's no resource bar).
			float above = combo ? PipLift + PipSize + Border + 5f * K
				: showRes ? Border * 2f + 2f * K + Mathf.Max(6f, Height * 0.6f) + Border + 5f * K : Border + 5f * K;
			TalentTimers.Refresh(_root.transform, K, above);
		}

		/// <summary>Combo points: five circles, filled up to your points; a little pop on each new point.</summary>
		private static void RefreshCombo(Data.ClassDef c)
		{
			int have = Mathf.RoundToInt(ClassAbility.Value);
			if (have > _shownPips) _pipPopUntil = Time.time + 0.25f;
			_shownPips = have;
			Color mid = TalentScreen.PaletteFor(c?.Id).Mid;
			bool full = have >= _pips.Length;
			float glow = full ? 0.85f + 0.15f * Mathf.Sin(Time.time * 6f) : 1f;
			for (int i = 0; i < _pips.Length; i++)
			{
				bool on = i < have;
				if (_pips[i].enabled != on) _pips[i].enabled = on;
				_pips[i].color = new Color(Mathf.Min(1f, mid.r * glow * 1.15f), Mathf.Min(1f, mid.g * glow * 1.15f), Mathf.Min(1f, mid.b * glow * 1.15f), 1f);
				// A filled circle's outline takes a light shade of the class color; an empty one keeps the bars' outline.
				_pipEdges[i].color = on ? Color.Lerp(mid, Color.white, 0.45f) : Edge;
				float pop = on && i == have - 1 && Time.time < _pipPopUntil ? 1f + 0.25f * ((_pipPopUntil - Time.time) / 0.25f) : 1f;
				_pips[i].transform.localScale = new Vector3(pop, pop, 1f);
			}
			string ability = ClassAbility.AbilityName;
			if (!ClassAbility.AbilityActive) _comboText.text = $"{ability}: not active yet";
			else if (ClassAbility.Ready)
			{
				string key = ZInput.IsGamepadActive() ? "RT" : Plugin.ClassAbilityKey.Value.MainKey.ToString();
				float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 6f);
				_comboText.text = $"<alpha=#{Mathf.RoundToInt(pulse * 255f):X2}>{ability} ready ({key})";
			}
			else _comboText.text = "";
		}

		// ---------- building ----------

		private static void Build(Hud hud)
		{
			_root = new GameObject("LLA_XpBar", typeof(RectTransform));
			_root.transform.SetParent(hud.m_rootObject.transform, false);
			var rt = (RectTransform)_root.transform;
			rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
			rt.pivot = new Vector2(0.5f, 0f);
			rt.sizeDelta = new Vector2(Width, Height);
			rt.anchoredPosition = new Vector2(0f, Bottom);
			_root.AddComponent<CanvasGroup>().interactable = false;

			Sprite worn = WornSprite(512, 32, 3.7f);
			Sprite wornBox = WornSprite(32, 32, 9.1f);

			// Outline, then the level box on the left and the bar track to its right.
			Img("Edge", _root.transform, Vector2.zero, Vector2.one, new Vector2(-Border, -Border), new Vector2(Border, Border), worn, Edge);
			float box = Height;
			Img("Box", _root.transform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(box, 0f), wornBox, BoxColor);
			Img("Divider", _root.transform, Vector2.zero, new Vector2(0f, 1f), new Vector2(box, 0f), new Vector2(box + Border, 0f), null, Edge);
			Transform bar = Img("Track", _root.transform, Vector2.zero, Vector2.one, new Vector2(box + Border, 0f), Vector2.zero, worn, Track).transform;

			// The fill: the same weathered texture, cut off at the XP fraction (so the texture never stretches).
			_fill = Img("Fill", bar, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, worn, FillColor);
			_fill.type = Image.Type.Filled;
			_fill.fillMethod = Image.FillMethod.Horizontal;
			_fill.fillOrigin = (int)Image.OriginHorizontal.Left;
			_fill.fillAmount = 0f;
			// A soft dark band along the bottom gives the bar a little depth.
			Img("Shade", bar, Vector2.zero, new Vector2(1f, 0.35f), Vector2.zero, Vector2.zero, null, new Color(0f, 0f, 0f, 0.18f));

			// Text: the level (Faculty Glyphic, orange), the class name (Spectral SC Bold), the XP (Faculty Glyphic).
			_level = Label("Level", _root.transform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(box, 0f),
				FontRole.Value, 20f * K, TextAlignmentOptions.Center, LevelText);
			_name = Label("Class", bar, Vector2.zero, Vector2.one, new Vector2(Pad, 0f), new Vector2(-Pad, 0f),
				FontRole.Heading, 19f * K, TextAlignmentOptions.Left, new Color(0.96f, 0.93f, 0.88f));
			_name.fontStyle |= FontStyles.SmallCaps;
			_xp = Label("Xp", bar, Vector2.zero, Vector2.one, new Vector2(Pad, 0f), new Vector2(-Pad, 0f),
				FontRole.Value, 18f * K, TextAlignmentOptions.Right, new Color(0.96f, 0.93f, 0.88f));

			// The level-up arrows, just right of the bar.
			_arrows = new GameObject("Arrows", typeof(RectTransform));
			_arrows.transform.SetParent(_root.transform, false);
			var art = (RectTransform)_arrows.transform;
			art.anchorMin = art.anchorMax = new Vector2(1f, 0.5f);
			art.pivot = new Vector2(0f, 0.5f);
			art.sizeDelta = new Vector2(Height + 6f * K, Height + 6f * K);
			var arrowImg = _arrows.AddComponent<Image>();
			// levelup.png is finished art (gold, already textured): shown as it is, not tinted or weathered.
			arrowImg.sprite = Weathering.LoadOverride("levelup.png", 0, quiet: true);
			arrowImg.preserveAspect = true;
			arrowImg.color = Color.white;
			arrowImg.raycastTarget = false;
			_arrows.SetActive(false);

			// "+N XP" for a moment after a kill, past the arrows.
			// The class resource bar, a slimmer copy of the XP bar just above it (same width, from the bar's left edge).
			float rh = Mathf.Max(6f, Height * 0.6f);
			_res = new GameObject("Resource", typeof(RectTransform));
			_res.transform.SetParent(_root.transform, false);
			var rrt = (RectTransform)_res.transform;
			rrt.anchorMin = new Vector2(0f, 1f);
			rrt.anchorMax = new Vector2(1f, 1f);
			rrt.pivot = new Vector2(0.5f, 0f);
			rrt.offsetMin = new Vector2(box + Border, Border * 2f + 2f * K);
			rrt.offsetMax = new Vector2(0f, Border * 2f + 2f * K + rh);
			Img("Edge", _res.transform, Vector2.zero, Vector2.one, new Vector2(-Border, -Border), new Vector2(Border, Border), worn, Edge);
			Transform rbar = Img("Track", _res.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, worn, Track).transform;
			_resFill = Img("Fill", rbar, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, worn, FillColor);
			_resFill.type = Image.Type.Filled;
			_resFill.fillMethod = Image.FillMethod.Horizontal;
			_resFill.fillOrigin = (int)Image.OriginHorizontal.Left;
			// The break point notch (Wrath at 50): a dark line with a light edge, the bar's height.
			_resBreak = new GameObject("Break", typeof(RectTransform)).AddComponent<Image>();
			_resBreak.transform.SetParent(rbar, false);
			var brt = (RectTransform)_resBreak.transform;
			brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 0.5f);
			brt.pivot = new Vector2(0.5f, 0.5f);
			brt.sizeDelta = new Vector2(Mathf.Max(2f, 3f * K), Mathf.Max(6f, Height * 0.6f) + 2f * K);
			_resBreak.color = new Color(0.08f, 0.06f, 0.04f, 0.95f);
			_resBreak.raycastTarget = false;
			var glint = new GameObject("Glint", typeof(RectTransform)).AddComponent<Image>();
			glint.transform.SetParent(brt, false);
			var grt = (RectTransform)glint.transform;
			grt.anchorMin = new Vector2(1f, 0f); grt.anchorMax = new Vector2(1f, 1f);
			grt.pivot = new Vector2(0f, 0.5f);
			grt.sizeDelta = new Vector2(Mathf.Max(1f, 1f * K), 0f);
			glint.color = new Color(1f, 0.9f, 0.7f, 0.45f);
			glint.raycastTarget = false;
			_resBreak.gameObject.SetActive(false);
			_resName = Label("Name", rbar, Vector2.zero, Vector2.one, new Vector2(Pad, 0f), new Vector2(-Pad, 0f),
				FontRole.Heading, 15f * K, TextAlignmentOptions.Left, new Color(0.96f, 0.93f, 0.88f));
			_resName.fontStyle |= FontStyles.SmallCaps;
			_resValue = Label("Value", rbar, Vector2.zero, Vector2.one, new Vector2(Pad, 0f), new Vector2(-Pad, 0f),
				FontRole.Value, 14f * K, TextAlignmentOptions.Right, new Color(0.96f, 0.93f, 0.88f));
			_res.SetActive(false);

			// Combo points (Rogue): five circles in the resource bar's place, centered over the bar.
			BuildCombo(worn);

			_gainLabel = Label("Gain", _root.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(Height + 18f * K, 0f), new Vector2(Height + 160f, 0f),
				FontRole.Value, 16f * K, TextAlignmentOptions.Left, new Color(0.62f, 0.88f, 1f));
		}

		private static void BuildCombo(Sprite worn)
		{
			float d = PipSize, gap = d * 0.6f, rowY = PipLift;
			_combo = new GameObject("Combo", typeof(RectTransform));
			_combo.transform.SetParent(_root.transform, false);
			var crt = (RectTransform)_combo.transform;
			crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 1f);
			crt.pivot = new Vector2(0.5f, 0f);
			crt.sizeDelta = new Vector2(5 * d + 4 * gap, d);
			crt.anchoredPosition = new Vector2(0f, rowY);
			Sprite ring = CircleSprite(64, 3.7f, false), disc = CircleSprite(64, 5.3f, false), shaded = CircleSprite(64, 5.3f, true);
			_pips = new Image[5];
			_pipEdges = new Image[5];
			for (int i = 0; i < 5; i++)
			{
				var pip = new GameObject("Pip" + i, typeof(RectTransform));
				pip.transform.SetParent(_combo.transform, false);
				var prt = (RectTransform)pip.transform;
				prt.anchorMin = prt.anchorMax = new Vector2(0f, 0.5f);
				prt.pivot = new Vector2(0.5f, 0.5f);
				prt.sizeDelta = new Vector2(d, d);
				prt.anchoredPosition = new Vector2(d / 2f + i * (d + gap), 0f);
				// The same look as the bars: a thin light outline, the dark track, and the class color when filled.
				float stroke = Mathf.Max(1.5f, 2.5f * K);
				_pipEdges[i] = Img("Edge", pip.transform, Vector2.zero, Vector2.one, new Vector2(-stroke, -stroke), new Vector2(stroke, stroke), ring, Edge);
				Img("Track", pip.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, disc, Track);
				_pips[i] = Img("Fill", pip.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, shaded, FillColor);
				_pips[i].enabled = false;
			}
			_comboText = Label("Ready", _combo.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(Pad, 0f), new Vector2(Pad + 400f, 0f),
				FontRole.Value, 15f * K, TextAlignmentOptions.Left, new Color(0.96f, 0.93f, 0.88f));
			_combo.SetActive(false);
		}

		/// <summary>
		/// A weathered disc (the bars' texture, cut to a circle with a soft edge). Shaded: lit from the top, darker toward
		/// the bottom, with a soft highlight up top (a subtle gradient once tinted).
		/// </summary>
		private static Sprite CircleSprite(int size, float seed, bool shaded)
		{
			Sprite worn = WornSprite(size, size, seed);
			Texture2D src = worn.texture;
			var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
			float r = size / 2f;
			for (int y = 0; y < size; y++)
			for (int x = 0; x < size; x++)
			{
				float dist = Mathf.Sqrt((x + 0.5f - r) * (x + 0.5f - r) + (y + 0.5f - r) * (y + 0.5f - r));
				Color c = src.GetPixel(x, y);
				if (shaded)
				{
					float v = y / (float)(size - 1);                                    // 0 at the bottom, 1 at the top
					float light = Mathf.Lerp(0.62f, 1.05f, v);
					float hx = (x + 0.5f - r) / r, hy = (y + 0.5f - r * 1.45f) / r;     // highlight just above center
					light += 0.22f * Mathf.Clamp01(1f - Mathf.Sqrt(hx * hx * 1.6f + hy * hy * 3f));
					c = new Color(Mathf.Clamp01(c.r * light), Mathf.Clamp01(c.g * light), Mathf.Clamp01(c.b * light), 1f);
				}
				c.a = Mathf.Clamp01(r - dist);   // 1 inside, fading over the last pixel: a smooth edge
				tex.SetPixel(x, y, c);
			}
			tex.Apply();
			return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
		}

		private static Image Img(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax, Sprite sprite, Color color)
		{
			var go = new GameObject(name, typeof(RectTransform));
			go.transform.SetParent(parent, false);
			var r = (RectTransform)go.transform;
			r.anchorMin = aMin;
			r.anchorMax = aMax;
			r.offsetMin = oMin;
			r.offsetMax = oMax;
			var img = go.AddComponent<Image>();
			img.sprite = sprite;
			img.color = color;
			img.raycastTarget = false;
			return img;
		}

		private static TextMeshProUGUI Label(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax,
			FontRole role, float size, TextAlignmentOptions align, Color color)
		{
			var go = new GameObject(name, typeof(RectTransform));
			go.transform.SetParent(parent, false);
			var r = (RectTransform)go.transform;
			r.anchorMin = aMin;
			r.anchorMax = aMax;
			r.offsetMin = oMin;
			r.offsetMax = oMax;
			TMP_FontAsset font = TooltipFonts.Get(role);
			var t = UiText.Add(go, font);
			if (font == null)
			{
				TMP_Text any = Hud.instance != null ? Hud.instance.m_rootObject.GetComponentInChildren<TMP_Text>(true) : null;
				if (any != null) t.font = any.font;
			}
			t.fontSize = size;
			t.alignment = align;
			t.color = color;
			t.raycastTarget = false;
			t.enableWordWrapping = false;
			t.overflowMode = TextOverflowModes.Overflow;
			t.richText = true;
			// A soft shadow keeps the text readable over the fill.
			t.fontMaterial.EnableKeyword("UNDERLAY_ON");
			t.fontMaterial.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.6f));
			t.fontMaterial.SetFloat("_UnderlayOffsetX", 0.5f);
			t.fontMaterial.SetFloat("_UnderlayOffsetY", -0.5f);
			t.fontMaterial.SetFloat("_UnderlaySoftness", 0.4f);
			return t;
		}

		/// <summary>
		/// A white weathered texture (the talent icons' mottling and pits, lit from the top) that each part tints.
		/// The grain is in pixels, so a wide bar gets blotches all along its length.
		/// </summary>
		private const float Contrast = 0.6f; // 1 = the talent icons' full texture; 0.6 = 40% less

		private static Sprite WornSprite(int w, int h, float seed)
		{
			var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
			const float S = 128f; // pixels per noise unit, the same grain as the talent icons
			for (int y = 0; y < h; y++)
			for (int x = 0; x < w; x++)
			{
				float u = x / S, v = y / S;
				float fbm = 0f, amp = 0.5f, f = 3f;
				for (int o = 0; o < 4; o++) { fbm += amp * Mathf.PerlinNoise(seed + u * f, seed * 1.7f + v * f); amp *= 0.5f; f *= 2.1f; }
				float shade = Mathf.Lerp(0.78f, 1.04f, fbm / 0.9375f);
				float pit = Mathf.PerlinNoise(seed * 3.1f + u * 22f, seed + v * 22f);
				if (pit > 0.72f) shade *= Mathf.Lerp(1f, 0.65f, Mathf.Clamp01((pit - 0.72f) / 0.08f));
				shade *= Mathf.Lerp(0.82f, 1.02f, y / (float)(h - 1)); // lit from the top (rows go up)
				shade = Mathf.Clamp01(Mathf.Lerp(0.88f, shade, Contrast)); // pulled toward its average: a quieter texture
				tex.SetPixel(x, y, new Color(shade, shade, shade, 1f));
			}
			tex.Apply();
			return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
		}
	}
}
