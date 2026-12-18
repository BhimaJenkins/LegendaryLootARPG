using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using LegendaryLoot.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace LegendaryLoot
{
	/// <summary>
	/// The words that pop up over your head when a talent goes off ("Overload!"), with an optional icon beside them.
	/// Every look and timing comes from proctext.yml in the config folder, so it can be tuned in game: save the
	/// file and type "lla-proctext Overload" to see it (the file is re-read whenever it changed). Effects missing
	/// from the file use the built-in values. Each player's own file: not synced.
	/// </summary>
	public static class ProcText
	{
		public class Style
		{
			public string Text { get; set; } = "";
			public string Icon { get; set; } = "";
			public string IconSide { get; set; } = "right";
			public float IconScale { get; set; } = 1.1f;
			public float IconGap { get; set; } = 8f;
			public string Font { get; set; } = "Norse";
			public float Size { get; set; } = 40f;
			public List<string> Colors { get; set; } = new List<string> { "#FFFFFF" };
			public float GradientSpeed { get; set; } = 1.6f;
			public float Stroke { get; set; } = 0.18f;
			public float Boldness { get; set; } = 0.2f;
			public float Height { get; set; } = 2.4f;
			public float Offset { get; set; } = 0f;
			public float PopFrom { get; set; } = 0.6f;
			public float PopPeak { get; set; } = 1.15f;
			public float PopTime { get; set; } = 0.12f;
			public float SettleTime { get; set; } = 0.13f;
			public float HoldStill { get; set; } = 0.5f;
			public float Rise { get; set; } = 0.15f;
			public float FadeStart { get; set; } = 1.0f;
			public float Duration { get; set; } = 1.5f;
		}

		public class StyleFile
		{
			public Dictionary<string, Style> Effects { get; set; } = new Dictionary<string, Style>();
		}

		private const string FileName = "proctext.yml";
		private static readonly string FilePath = Path.Combine(DataStore.Folder, FileName);
		private static Dictionary<string, Style> _styles, _defaults;
		private static DateTime _stamp;

		private static readonly IDeserializer Yaml = new DeserializerBuilder()
			.WithNamingConvention(CamelCaseNamingConvention.Instance)
			.IgnoreUnmatchedProperties()
			.Build();

		/// <summary>The current styles: the built-in ones, overridden by the file (re-read when it changed).</summary>
		public static Dictionary<string, Style> Styles
		{
			get
			{
				if (_defaults == null)
				{
					_defaults = Read(DataStore.ReadDefault(FileName));
					try { Directory.CreateDirectory(DataStore.Folder); DataStore.UpdateFromDefault(FileName, FilePath); }
					catch (Exception ex) { Plugin.Debug($"proctext.yml: {ex.Message}"); }
				}
				try
				{
					DateTime stamp = File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue;
					if (_styles == null || stamp != _stamp)
					{
						_stamp = stamp;
						var merged = new Dictionary<string, Style>(_defaults, StringComparer.OrdinalIgnoreCase);
						if (File.Exists(FilePath))
							foreach (KeyValuePair<string, Style> kv in Read(File.ReadAllText(FilePath))) merged[kv.Key] = kv.Value;
						_styles = merged;
					}
				}
				catch (Exception ex)
				{
					Plugin.Log.LogWarning($"Could not read {FileName}: {ex.Message}. Keeping the previous look.");
					if (_styles == null) _styles = new Dictionary<string, Style>(_defaults, StringComparer.OrdinalIgnoreCase);
				}
				return _styles;
			}
		}

		private static Dictionary<string, Style> Read(string text)
		{
			var d = new Dictionary<string, Style>(StringComparer.OrdinalIgnoreCase);
			if (string.IsNullOrWhiteSpace(text)) return d;
			StyleFile f = Yaml.Deserialize<StyleFile>(text);
			if (f?.Effects != null)
				foreach (KeyValuePair<string, Style> kv in f.Effects)
					if (kv.Value != null) d[kv.Key] = kv.Value;
			return d;
		}

		/// <summary>Shows this effect (by its name in proctext.yml) over this character.</summary>
		public static void Show(string effect, Transform follow)
		{
			if (!Styles.TryGetValue(effect, out Style st)) { Plugin.Debug($"proctext.yml has no '{effect}'."); return; }
			Show(st, follow);
		}

		public static void Show(Style st, Transform follow)
		{
			if (Hud.instance == null || Hud.instance.m_rootObject == null || follow == null || st == null) return;
			try
			{
				var root = new GameObject("LLA_ProcText", typeof(RectTransform));
				root.transform.SetParent(Hud.instance.m_rootObject.transform, false);
				var rootRt = (RectTransform)root.transform;
				rootRt.sizeDelta = new Vector2(10f, 10f);

				// The words.
				var textGo = new GameObject("Text", typeof(RectTransform));
				textGo.transform.SetParent(root.transform, false);
				TextMeshProUGUI t = UiText.Add(textGo, FindFont(st.Font));
				t.text = st.Text ?? "";
				t.color = Color.white;
				t.fontSize = st.Size;
				t.alignment = TextAlignmentOptions.Center;
				t.enableWordWrapping = false;
				t.raycastTarget = false;
				t.enableVertexGradient = true;
				Stroke(t, st);
				Vector2 textSize = t.GetPreferredValues(t.text);
				((RectTransform)textGo.transform).sizeDelta = textSize + new Vector2(20f, 10f);

				// The icon, beside them.
				Image icon = null;
				Sprite sprite = LoadIcon(st.Icon);
				float iconSize = 0f;
				if (sprite != null)
				{
					iconSize = st.Size * Mathf.Max(0.1f, st.IconScale);
					var iconGo = new GameObject("Icon", typeof(RectTransform));
					iconGo.transform.SetParent(root.transform, false);
					icon = iconGo.AddComponent<Image>();
					icon.sprite = sprite;
					icon.preserveAspect = true;
					icon.raycastTarget = false;
					((RectTransform)iconGo.transform).sizeDelta = new Vector2(iconSize, iconSize);
					iconGo.AddComponent<Gradient4>();   // same flowing colours as the words
					if (st.Stroke > 0f)
					{
						Outline o = iconGo.AddComponent<Outline>();
						float d = Mathf.Max(1f, st.Stroke * 10f);
						o.effectColor = Color.black;
						o.effectDistance = new Vector2(d, -d);
						Outline o2 = iconGo.AddComponent<Outline>();
						o2.effectColor = Color.black;
						o2.effectDistance = new Vector2(-d, d);
					}
				}

				// Centre the pair: words and icon side by side.
				float total = textSize.x + (icon != null ? st.IconGap + iconSize : 0f);
				bool left = string.Equals(st.IconSide, "left", StringComparison.OrdinalIgnoreCase);
				float textX = -total / 2f + textSize.x / 2f, iconX = total / 2f - iconSize / 2f;
				if (left) { iconX = -total / 2f + iconSize / 2f; textX = total / 2f - textSize.x / 2f; }
				((RectTransform)textGo.transform).anchoredPosition = new Vector2(textX, 0f);
				if (icon != null) ((RectTransform)icon.transform).anchoredPosition = new Vector2(iconX, 0f);

				var anim = root.AddComponent<Anim>();
				anim.St = st;
				anim.Follow = follow;
				anim.Text = t;
				anim.Icon = icon;
				anim.Colors = ParseColors(st.Colors);
				anim.Update();
			}
			catch (Exception ex) { Plugin.Debug($"Proc text: {ex.Message}"); }
		}

		private static void Stroke(TextMeshProUGUI t, Style st)
		{
			if (st.Stroke <= 0f && st.Boldness <= 0f) return;
			// On this text's own copy of the material (never the game's). The letters are fattened first so the
			// outline sits around them instead of eating into them; extra padding keeps it from being clipped.
			try
			{
				Material m = t.fontMaterial;
				if (st.Stroke > 0f)
				{
					m.EnableKeyword("OUTLINE_ON");
					m.SetFloat("_OutlineWidth", st.Stroke);
					m.SetColor("_OutlineColor", Color.black);
					m.SetFloat("_OutlineSoftness", 0f);
				}
				m.SetFloat("_FaceDilate", st.Boldness);
				t.fontMaterial = m;
				t.extraPadding = true;
			}
			catch { /* a material without these: plain text */ }
		}

		private static TMP_FontAsset FindFont(string name)
		{
			if (string.IsNullOrEmpty(name)) name = "Norse";
			if (Enum.TryParse(name, true, out FontRole role)) return TooltipFonts.Get(role) ?? TooltipFonts.Get(FontRole.Heading);
			return TooltipStyle.FindGameFont(name) ?? TooltipFonts.Get(FontRole.Heading);
		}

		private static readonly Dictionary<string, Sprite> Icons = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

		/// <summary>A talent id (textures/talents/&lt;id&gt;.png) or a file in the textures folder.</summary>
		private static Sprite LoadIcon(string icon)
		{
			if (string.IsNullOrWhiteSpace(icon)) return null;
			if (Icons.TryGetValue(icon, out Sprite s) && s != null) return s;
			string file = icon.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? icon : icon + ".png";
			s = Weathering.LoadOverride(Path.Combine("talents", file), 0, quiet: true) ?? Weathering.LoadOverride(file, 0, quiet: true);
			Icons[icon] = s;
			return s;
		}

		private static Color[] ParseColors(List<string> list)
		{
			var colors = new List<Color>();
			if (list != null)
				foreach (string hex in list)
					if (!string.IsNullOrWhiteSpace(hex) && ColorUtility.TryParseHtmlString(hex.Trim().StartsWith("#") ? hex.Trim() : "#" + hex.Trim(), out Color c))
						colors.Add(c);
			if (colors.Count == 0) colors.Add(Color.white);
			return colors.ToArray();
		}

		private static Color At(Color[] colors, float p)
		{
			int n = colors.Length;
			if (n == 1) return colors[0];
			p = Mathf.Repeat(p, n);
			int i = Mathf.FloorToInt(p);
			return Color.Lerp(colors[i % n], colors[(i + 1) % n], Mathf.SmoothStep(0f, 1f, p - i));
		}

		private class Anim : MonoBehaviour
		{
			public Style St;
			public Transform Follow;
			public TextMeshProUGUI Text;
			public Image Icon;
			public Color[] Colors;
			private float _t;

			public void Update()
			{
				_t += Time.deltaTime;
				float duration = Mathf.Max(0.1f, St.Duration);
				if (_t >= duration || Follow == null || Text == null) { Destroy(gameObject); return; }

				// Pop in, settle, hold, then fade.
				float popT = Mathf.Max(0.01f, St.PopTime), settleT = Mathf.Max(0.01f, St.SettleTime);
				float scale = _t < popT ? Mathf.Lerp(St.PopFrom, St.PopPeak, _t / popT)
					: _t < popT + settleT ? Mathf.Lerp(St.PopPeak, 1f, (_t - popT) / settleT) : 1f;
				float fadeStart = Mathf.Clamp(St.FadeStart, 0f, duration - 0.01f);
				float alpha = _t < fadeStart ? Mathf.Min(1f, _t / 0.06f) : 1f - (_t - fadeStart) / (duration - fadeStart);
				alpha = Mathf.Clamp01(alpha);
				transform.localScale = new Vector3(scale, scale, 1f);

				// The colours flow across the words and the icon: each corner a little further along the cycle.
				float phase = _t * St.GradientSpeed;
				Color tl = At(Colors, phase), tr = At(Colors, phase + 0.5f), bl = At(Colors, phase + 0.35f), br = At(Colors, phase + 0.85f);
				Text.colorGradient = new VertexGradient(tl, tr, bl, br);
				Text.alpha = alpha;
				if (Icon != null)
				{
					Gradient4 g = Icon.GetComponent<Gradient4>();
					if (g != null) { g.TopLeft = tl; g.TopRight = tr; g.BottomLeft = bl; g.BottomRight = br; g.Alpha = alpha; Icon.SetVerticesDirty(); }
					foreach (Outline o in Icon.GetComponents<Outline>()) o.effectColor = new Color(0f, 0f, 0f, alpha);
				}

				// Still at first, then a slow drift up.
				float hold = Mathf.Clamp(St.HoldStill, 0f, duration);
				float rise = _t <= hold ? 0f : St.Rise * (_t - hold) / Mathf.Max(0.01f, duration - hold);
				Camera cam = Utils.GetMainCamera();
				if (cam == null) return;
				Vector3 screen = cam.WorldToScreenPoint(Follow.position + Vector3.up * (St.Height + rise));
				if (screen.z < 0f) { Text.alpha = 0f; return; }
				var parent = transform.parent as RectTransform;
				Canvas canvas = GetComponentInParent<Canvas>();
				Camera uiCam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
				if (parent != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, uiCam, out Vector2 local))
					((RectTransform)transform).localPosition = local + new Vector2(St.Offset, 0f);
			}
		}

		/// <summary>Colours an image's four corners (white pictures take the colours fully).</summary>
		private class Gradient4 : BaseMeshEffect
		{
			public Color TopLeft = Color.white, TopRight = Color.white, BottomLeft = Color.white, BottomRight = Color.white;
			public float Alpha = 1f;

			public override void ModifyMesh(VertexHelper vh)
			{
				if (!IsActive() || vh.currentVertCount == 0) return;
				var v = new UIVertex();
				float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
				for (int i = 0; i < vh.currentVertCount; i++)
				{
					vh.PopulateUIVertex(ref v, i);
					minX = Mathf.Min(minX, v.position.x); maxX = Mathf.Max(maxX, v.position.x);
					minY = Mathf.Min(minY, v.position.y); maxY = Mathf.Max(maxY, v.position.y);
				}
				float w = Mathf.Max(0.001f, maxX - minX), h = Mathf.Max(0.001f, maxY - minY);
				for (int i = 0; i < vh.currentVertCount; i++)
				{
					vh.PopulateUIVertex(ref v, i);
					float x = (v.position.x - minX) / w, y = (v.position.y - minY) / h;
					Color c = Color.Lerp(Color.Lerp(BottomLeft, BottomRight, x), Color.Lerp(TopLeft, TopRight, x), y);
					c.a *= Alpha;
					v.color = c;
					vh.SetUIVertex(v, i);
				}
			}
		}

		// ---------- trying them out ----------

		[HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
		private static class Patch_Command
		{
			private static void Postfix()
			{
				new Terminal.ConsoleCommand("lla-proctext", "[effect] - Legendary Loot: show a talent's pop-up text (tune it in proctext.yml)", args =>
				{
					Dictionary<string, Style> styles = Styles;   // re-reads the file if it changed
					if (args.Length < 2)
					{
						args.Context.AddString("Effects in proctext.yml: " + string.Join(", ", styles.Keys));
						args.Context.AddString("Type lla-proctext <effect> to show one. The file: " + FilePath);
						return;
					}
					if (Player.m_localPlayer == null) { args.Context.AddString("Load into a world first."); return; }
					if (!styles.TryGetValue(args[1], out Style st)) { args.Context.AddString($"No '{args[1]}' in proctext.yml."); return; }
					Show(st, Player.m_localPlayer.transform);
				});
			}
		}
	}
}
