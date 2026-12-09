using System;
using HarmonyLib;
using LegendaryLoot.Data;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// A talent tree button in the inventory, under the armor and weight readouts: your class's icon, the points you
	/// have to spend, and a button hint (the gamepad button or the keyboard key). Click it to open the tree.
	/// Built by copying the armor readout, so it matches the inventory's look.
	/// </summary>
	public static class TalentButton
	{
		private static GameObject _root;
		private static Image _icon, _outline;
		private static TMP_Text _points, _hint;
		private static string _iconFor;
		private static bool _failed; // the inventory didn't look as expected: don't keep trying

		[HarmonyPatch(typeof(InventoryGui), "Update")]
		private static class Patch_Update
		{
			private static void Postfix(InventoryGui __instance)
			{
				try { Tick(__instance); }
				catch (Exception e) { Plugin.Debug($"[Talents] inventory button: {e.Message}"); }
			}
		}

		private static void Tick(InventoryGui gui)
		{
			bool show = ClassSystem.Enabled && ClassSystem.Current != null && ClassSystem.Tree != null && InventoryGui.IsVisible();
			if (!show) { if (_root != null && _root.activeSelf) _root.SetActive(false); return; }
			if (_root == null)
			{
				if (_failed) return;
				if (!Build(gui)) { _failed = true; return; }
			}
			if (!_root.activeSelf) _root.SetActive(true);
			Place(gui);   // the bag can grow (more rows) and move the weight tab

			ClassDef c = ClassSystem.Current;
			if (_iconFor != c.Id)
			{
				_iconFor = c.Id;
				TalentNode root = null;
				foreach (TalentNode n in ClassSystem.Tree.Nodes) if (n.Kind == TalentKind.Root) { root = n; break; }
				Sprite sp = root != null ? TalentScreen.IconFor(root) : null;
				// Grey like the armor and weight icons, with an outline in the class's color behind it.
				if (_icon != null && sp != null)
				{
					_icon.sprite = sp;
					_icon.preserveAspect = true;
					_icon.color = new Color(0.72f, 0.72f, 0.74f, 1f);
					if (_outline == null)
					{
						_outline = UnityEngine.Object.Instantiate(_icon.gameObject, _icon.transform.parent).GetComponent<Image>();
						_outline.name = "ClassOutline";
						foreach (Transform child in _outline.transform) UnityEngine.Object.Destroy(child.gameObject);
						_outline.transform.SetSiblingIndex(_icon.transform.GetSiblingIndex());
						_outline.raycastTarget = false;
					}
					_outline.sprite = Outline(sp);
					_outline.preserveAspect = true;
					_outline.color = TalentScreen.PaletteFor(c.Id).Mid;
					_outline.enabled = _outline.sprite != null; // no outline rather than a solid square
				}
			}
			int left = ClassSystem.PointsLeft;
			if (_points != null) _points.text = left > 0 ? $"<color=#FFD040>{left}</color>" : "0";
			if (_hint != null)
			{
				bool pad = ZInput.IsGamepadActive() && !string.IsNullOrEmpty(Plugin.TalentPadButton.Value);
				string key = pad ? PadName(Plugin.TalentPadButton.Value) : Plugin.TalentKey.Value.MainKey.ToString();
				if (_hint.text != key) _hint.text = key;
			}
		}

		/// <summary>
		/// The icon's shape grown outward by a few pixels (white; tinted by the class color): drawn behind the grey icon
		/// it shows as an outline around it.
		/// </summary>
		private static Sprite Outline(Sprite src)
		{
			try
			{
				Texture2D t = src.texture;
				int w = t.width, h = t.height, r = Mathf.Max(2, Mathf.RoundToInt(w / 20f));
				Color[] px = t.GetPixels();
				var a = new float[w * h];
				for (int i = 0; i < a.Length; i++) a[i] = px[i].a;
				var output = new Color[w * h];
				for (int y = 0; y < h; y++)
				for (int x = 0; x < w; x++)
				{
					float best = 0f;
					for (int dy = -r; dy <= r && best < 1f; dy++)
					for (int dx = -r; dx <= r; dx++)
					{
						if (dx * dx + dy * dy > r * r) continue;
						int xx = x + dx, yy = y + dy;
						if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
						float v = a[yy * w + xx];
						if (v > best) best = v;
					}
					output[y * w + x] = new Color(1f, 1f, 1f, best);
				}
				var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
				tex.SetPixels(output);
				tex.Apply();
				return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
			}
			catch (Exception e)
			{
				Plugin.Debug($"[Talents] outline: {e.Message}");
				return null;
			}
		}

		/// <summary>Short names for the usual gamepad buttons (the default is the left stick click).</summary>
		private static string PadName(string button)
		{
			switch (button)
			{
				case "JoyLStick": return "LS";
				case "JoyRStick": return "RS";
				case "JoyBack": return "View";
				case "JoyStart": return "Menu";
				default: return button.StartsWith("Joy") ? button.Substring(3) : button;
			}
		}

		/// <summary>
		/// Halfway between the armor and weight tabs, which keeps it on the side of the inventory at any bag size
		/// (vanilla spreads those two apart as rows are added). If they're ever too close for it to fit between,
		/// it goes just under the weight tab instead.
		/// </summary>
		private static void Place(InventoryGui gui)
		{
			var armor = gui.m_armor != null ? gui.m_armor.transform.parent as RectTransform : null;
			var weight = gui.m_weight != null ? gui.m_weight.transform.parent as RectTransform : null;
			if (_root == null || armor == null) return;
			var rt = (RectTransform)_root.transform;
			float h = armor.rect.height * armor.lossyScale.y;   // a tab's height, in world units
			float y;
			if (weight != null && armor.position.y - weight.position.y >= h * 2.1f)
				y = (armor.position.y + weight.position.y) * 0.5f;
			else
				y = (weight != null ? weight.position.y : armor.position.y) - h * 1.15f;
			Vector3 at = new Vector3(armor.position.x, y, rt.position.z);
			if ((rt.position - at).sqrMagnitude > 0.01f) rt.position = at;
		}

		private static bool Build(InventoryGui gui)
		{
			if (gui.m_armor == null) return false;
			var armor = gui.m_armor.transform.parent as RectTransform;
			if (armor == null) return false;
			// Only a small readout (an icon and a number) is safe to copy.
			if (armor.rect.width > 260f || armor.rect.height > 120f || armor.childCount > 6)
			{
				Plugin.Debug($"[Talents] armor readout '{armor.name}' isn't the small widget we expected; no inventory button.");
				return false;
			}

			_root = UnityEngine.Object.Instantiate(armor.gameObject, armor.parent);
			_root.name = "LLA_TalentButton";
			var rt = (RectTransform)_root.transform;
			// Same layer as the armor tab (just after it), so it slides out from under the inventory panel like the
			// armor and weight tabs do, instead of sitting on top of it.
			rt.SetSiblingIndex(armor.GetSiblingIndex() + 1);

			Place(gui);

			// The copy's number becomes your unspent points; its icon becomes your class's icon.
			_points = null;
			foreach (TMP_Text t in _root.GetComponentsInChildren<TMP_Text>(true))
				if (t.name == gui.m_armor.name) _points = t;
			if (_points == null) _points = _root.GetComponentInChildren<TMP_Text>(true);
			_icon = null;
			Image last = null;
			foreach (Image img in _root.GetComponentsInChildren<Image>(true))
			{
				if (img.gameObject == _root) continue;
				last = img;
				if (img.name.IndexOf("icon", StringComparison.OrdinalIgnoreCase) >= 0) _icon = img;
			}
			if (_icon == null) _icon = last;
			_iconFor = null;

			// Its tooltip says what it is.
			foreach (UITooltip tip in _root.GetComponentsInChildren<UITooltip>(true))
			{
				tip.m_topic = "Talents";
				tip.m_text = "Open your talent tree.";
			}

			// Click: open the tree.
			var hit = _root.GetComponent<Image>() ?? _root.AddComponent<Image>();
			if (hit.sprite == null) hit.color = new Color(0f, 0f, 0f, 0f);
			hit.raycastTarget = true;
			var trigger = _root.AddComponent<EventTrigger>();
			var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
			click.callback.AddListener(_ => TalentScreen.Open());
			trigger.triggers.Add(click);

			// The button hint: a small dark badge with the key or button name, to the right of the readout.
			var badge = new GameObject("Hint", typeof(RectTransform));
			badge.transform.SetParent(_root.transform, false);
			var brt = (RectTransform)badge.transform;
			brt.anchorMin = brt.anchorMax = new Vector2(1f, 0.5f);
			brt.pivot = new Vector2(0f, 0.5f);
			brt.sizeDelta = new Vector2(30f, 22f);
			brt.anchoredPosition = new Vector2(6f, 0f);
			var bimg = badge.AddComponent<Image>();
			bimg.sprite = TalentScreen.Shape(false);
			bimg.type = Image.Type.Simple;
			bimg.color = new Color(0.08f, 0.07f, 0.06f, 0.9f);
			bimg.raycastTarget = false;
			var text = new GameObject("Key", typeof(RectTransform));
			text.transform.SetParent(badge.transform, false);
			var trt = (RectTransform)text.transform;
			trt.anchorMin = Vector2.zero;
			trt.anchorMax = Vector2.one;
			trt.offsetMin = trt.offsetMax = Vector2.zero;
			_hint = UiText.Add(text, _points != null ? _points.font : null);
			_hint.fontSize = 13f;
			_hint.alignment = TextAlignmentOptions.Center;
			_hint.color = new Color(0.95f, 0.9f, 0.8f);
			_hint.raycastTarget = false;
			_hint.enableWordWrapping = false;
			return true;
		}
	}
}
