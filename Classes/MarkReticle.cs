using System.Collections.Generic;
using LegendaryLoot.Data;
using UnityEngine;
using UnityEngine.UI;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// Marked Prey's reticle: a red target (the talent's own icon, H-AM1.png) floating over the marked enemy's head,
	/// turned to face the camera, for as long as the mark lasts. Only on the hunter's own game.
	/// </summary>
	public class MarkReticle : MonoBehaviour
	{
		private static readonly Dictionary<Character, MarkReticle> Shown = new Dictionary<Character, MarkReticle>();
		private static Sprite _sprite;
		private static readonly Color Red = new Color(0.95f, 0.15f, 0.12f, 0.95f);

		private Character _target;
		private float _until;

		public static void Show(Character target, float seconds)
		{
			if (target == null) return;
			if (Shown.TryGetValue(target, out MarkReticle r) && r != null) { r._until = Time.time + seconds; return; }
			var go = new GameObject("LLA_MarkReticle");
			var canvas = go.AddComponent<Canvas>();
			canvas.renderMode = RenderMode.WorldSpace;
			var rt = (RectTransform)go.transform;
			rt.sizeDelta = new Vector2(100f, 100f);
			go.transform.localScale = Vector3.one * 0.006f; // about 0.6 m across
			var img = new GameObject("Icon", typeof(RectTransform)).AddComponent<Image>();
			img.transform.SetParent(go.transform, false);
			((RectTransform)img.transform).sizeDelta = new Vector2(100f, 100f);
			img.sprite = SpriteFor();
			img.color = Red;
			img.raycastTarget = false;
			r = go.AddComponent<MarkReticle>();
			r._target = target;
			r._until = Time.time + seconds;
			Shown[target] = r;
			r.Place();
		}

		private static Sprite SpriteFor()
		{
			if (_sprite != null) return _sprite;
			TalentNode node = ClassSystem.Tree?.Get("H-AM1");
			_sprite = node != null ? TalentScreen.IconFor(node) : null;
			return _sprite;
		}

		private void LateUpdate()
		{
			if (_target == null || _target.IsDead() || Time.time >= _until)
			{
				if (_target != null) Shown.Remove(_target);
				Destroy(gameObject);
				return;
			}
			Place();
		}

		private void Place()
		{
			transform.position = _target.GetTopPoint() + Vector3.up * 0.6f;
			Camera cam = Utils.GetMainCamera();
			if (cam != null) transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position);
		}

		private void OnDestroy()
		{
			if (_target != null && Shown.TryGetValue(_target, out MarkReticle r) && r == this) Shown.Remove(_target);
		}
	}
}
