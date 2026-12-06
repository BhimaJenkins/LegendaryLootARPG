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
		private static Image _icon;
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

			ClassDef c = ClassSystem.Current;
			if (_iconFor != c.Id)
			{
				_iconFor = c.Id;
				TalentNode root = null;
				foreach (TalentNode n in ClassSystem.Tree.Nodes) if (n.Kind == TalentKind.Root) { root = n; break; }
				Sprite sp = root != null ? TalentScreen.IconFor(root) : null;
				if (_icon != null && sp != null) { _icon.sprite = sp; _icon.preserveAspect = true; }
				if (_icon != null) _icon.color = TalentScreen.PaletteFor(c.Id).Mid;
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

			// Under the weight readout (armor, weight, talents down the side of the inventory), one weight-to-armor
			// spacing further down. Worked out in world space, so the readouts' anchors don't matter.
			var weight = gui.m_weight != null ? gui.m_weight.transform.parent as RectTransform : null;
			Vector3 down = weight != null && weight.position.y < armor.position.y
				? weight.position - armor.position
				: new Vector3(0f, -armor.rect.height * 1.6f * armor.lossyScale.y, 0f);
			rt.position = (weight != null && weight.position.y < armor.position.y ? weight.position : armor.position) + down;
			// The weight readout may sit a little to the side of the armor one: line up under weight.
			if (weight != null) rt.position = new Vector3(weight.position.x, rt.position.y, rt.position.z);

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
			_hint = text.AddComponent<TextMeshProUGUI>();
			if (_points != null) _hint.font = _points.font;
			_hint.fontSize = 13f;
			_hint.alignment = TextAlignmentOptions.Center;
			_hint.color = new Color(0.95f, 0.9f, 0.8f);
			_hint.raycastTarget = false;
			_hint.enableWordWrapping = false;
			return true;
		}
	}
}
