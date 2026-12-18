using System.Collections.Generic;
using LegendaryLoot.Data;
using UnityEngine;
using UnityEngine.UI;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// Attunement's mark: the talent's icon (M-AM2.png) over an enemy you've hit with fire or frost, its left half filled
	/// orange (fire first) or icy blue (frost first). When the other element shatters it, the right half fills with that
	/// element's colour, then the mark wipes off left to right. Only on the mage's own game.
	/// </summary>
	public class AttuneMark : MonoBehaviour
	{
		public static readonly Color Fire = new Color(1f, 0.55f, 0.12f, 1f);
		public static readonly Color Frost = new Color(0.55f, 0.85f, 1f, 1f);
		private static readonly Color Empty = new Color(0.1f, 0.1f, 0.12f, 0.55f);
		private const float Size = 100f, FillTime = 0.15f, HoldTime = 0.25f, WipeTime = 0.3f;

		private static readonly Dictionary<Character, AttuneMark> Shown = new Dictionary<Character, AttuneMark>();
		private static Sprite _sprite;

		private Character _target;
		private float _until;
		private Image _left, _right;
		private RectTransform _mask;
		private float _shatterAt = -1f;

		/// <summary>The enemy was primed by this element: show (or refresh) the half-filled mark until 'seconds' from now.</summary>
		public static void Prime(Character target, bool fire, float seconds)
		{
			if (target == null || SpriteFor() == null) return;
			if (!Shown.TryGetValue(target, out AttuneMark m) || m == null || m._shatterAt >= 0f) m = Create(target);
			m._left.color = fire ? Fire : Frost;
			m._until = Time.time + seconds;
		}

		/// <summary>The other element landed: fill the right half with it, then wipe the mark away.</summary>
		public static void Shatter(Character target, bool completingFire)
		{
			if (target == null || SpriteFor() == null) return;
			if (!Shown.TryGetValue(target, out AttuneMark m) || m == null || m._shatterAt >= 0f)
			{
				m = Create(target);
				m._left.color = completingFire ? Frost : Fire;
			}
			m._right.color = completingFire ? Fire : Frost;
			m._right.fillAmount = 0f;
			m._shatterAt = Time.time;
			m._until = Time.time + FillTime + HoldTime + WipeTime;
		}

		public static void ClearAll()
		{
			foreach (AttuneMark m in Shown.Values) if (m != null) Destroy(m.gameObject);
			Shown.Clear();
		}

		private static AttuneMark Create(Character target)
		{
			if (Shown.TryGetValue(target, out AttuneMark old) && old != null) Destroy(old.gameObject);
			var go = new GameObject("LLA_AttuneMark");
			var canvas = go.AddComponent<Canvas>();
			canvas.renderMode = RenderMode.WorldSpace;
			((RectTransform)go.transform).sizeDelta = new Vector2(Size, Size);
			go.transform.localScale = Vector3.one * 0.006f; // about 0.6 m across, like Marked Prey's reticle

			// Everything sits in a mask anchored on its right edge: shrinking the mask wipes the icon away from the left.
			var maskGo = new GameObject("Mask", typeof(RectTransform));
			maskGo.transform.SetParent(go.transform, false);
			maskGo.AddComponent<RectMask2D>();
			var mask = (RectTransform)maskGo.transform;
			mask.anchorMin = mask.anchorMax = new Vector2(1f, 0.5f);
			mask.pivot = new Vector2(1f, 0.5f);
			mask.anchoredPosition = new Vector2(0f, 0f);
			mask.sizeDelta = new Vector2(Size, Size);

			var m = go.AddComponent<AttuneMark>();
			m._mask = mask;
			Layer(mask, "Empty", Empty, 0, 1f);
			m._left = Layer(mask, "Left", Fire, (int)Image.OriginHorizontal.Left, 0.5f);
			m._right = Layer(mask, "Right", Frost, (int)Image.OriginHorizontal.Right, 0f);
			m._target = target;
			Shown[target] = m;
			m.Place();
			return m;
		}

		private static Image Layer(RectTransform mask, string name, Color color, int origin, float fill)
		{
			var go = new GameObject(name, typeof(RectTransform));
			go.transform.SetParent(mask, false);
			var rt = (RectTransform)go.transform;
			rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
			rt.pivot = new Vector2(1f, 0.5f);
			rt.anchoredPosition = Vector2.zero;
			rt.sizeDelta = new Vector2(Size, Size);
			Image img = go.AddComponent<Image>();
			img.sprite = SpriteFor();
			img.color = color;
			img.raycastTarget = false;
			img.type = Image.Type.Filled;
			img.fillMethod = Image.FillMethod.Horizontal;
			img.fillOrigin = origin;
			img.fillAmount = fill;
			return img;
		}

		private static Sprite SpriteFor()
		{
			if (_sprite != null) return _sprite;
			TalentNode node = ClassSystem.Tree?.Get("M-AM2");
			_sprite = node != null ? TalentScreen.IconFor(node) : null;
			return _sprite;
		}

		private void LateUpdate()
		{
			if (_target == null || _target.IsDead() || Time.time >= _until)
			{
				// A shattered mark has already wiped away; one that just ran out fades over its last moments (below).
				Destroy(gameObject);
				return;
			}
			if (_shatterAt >= 0f)
			{
				float t = Time.time - _shatterAt;
				_right.fillAmount = 0.5f * Mathf.Clamp01(t / FillTime);
				float w = Mathf.Clamp01((t - FillTime - HoldTime) / WipeTime);
				_mask.sizeDelta = new Vector2(Size * (1f - w * w), Size);
			}
			else
			{
				float a = Mathf.Clamp01((_until - Time.time) / 0.4f);   // fades out as the 5 s run out
				SetAlpha(_left, a); SetAlpha(_right, a);
			}
			Place();
		}

		private static void SetAlpha(Image i, float a) { Color c = i.color; c.a = a; i.color = c; }

		private void Place()
		{
			transform.position = _target.GetTopPoint() + Vector3.up * 0.6f;
			Camera cam = Utils.GetMainCamera();
			if (cam != null) transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position);
		}

		private void OnDestroy()
		{
			if (_target != null && Shown.TryGetValue(_target, out AttuneMark m) && m == this) Shown.Remove(_target);
		}
	}
}
