using System.Collections.Generic;
using UnityEngine;

namespace LegendaryLoot
{
	/// <summary>
	/// A glowing shimmer over a character's whole body and gear (Unbroken): every skinned mesh on them is drawn a second
	/// time, additively, in a color with a slowly drifting streaky texture, brightest around the silhouette's edges where
	/// the streaks bunch up. A real outline needs a custom shader the game doesn't have, so this is the closest look:
	/// a light aura that moves with every animation. Removed with Stop (or when the character goes away).
	/// </summary>
	public class BodyShimmer : MonoBehaviour
	{
		private static Texture2D _texture;
		private readonly List<GameObject> _copies = new List<GameObject>();
		private Material _material;
		private float _until, _born;

		/// <summary>Starts (or extends) the shimmer on a character for this many seconds.</summary>
		public static void Play(Character c, Color color, float seconds)
		{
			if (c == null) return;
			var s = c.GetComponent<BodyShimmer>();
			if (s == null)
			{
				s = c.gameObject.AddComponent<BodyShimmer>();
				s.Build(color);
			}
			s._until = Time.time + seconds;
		}

		public static void Stop(Character c)
		{
			var s = c != null ? c.GetComponent<BodyShimmer>() : null;
			if (s != null) Destroy(s);
		}

		private void Build(Color color)
		{
			_born = Time.time;
			Shader shader = Shader.Find("Legacy Shaders/Particles/Additive") ?? Shader.Find("Sprites/Default");
			_material = new Material(shader) { mainTexture = Texture(), name = "LLA_Shimmer" };
			_material.SetColor("_TintColor", new Color(color.r * 0.5f, color.g * 0.5f, color.b * 0.5f, 0.5f));
			_material.mainTextureScale = new Vector2(3f, 2f);
			foreach (SkinnedMeshRenderer src in GetComponentsInChildren<SkinnedMeshRenderer>())
			{
				if (src == null || src.sharedMesh == null || !src.enabled) continue;
				var go = new GameObject("LLA_ShimmerCopy");
				go.transform.SetParent(src.transform.parent, false);
				go.transform.localPosition = src.transform.localPosition;
				go.transform.localRotation = src.transform.localRotation;
				go.transform.localScale = src.transform.localScale;
				var copy = go.AddComponent<SkinnedMeshRenderer>();
				copy.sharedMesh = src.sharedMesh;
				copy.bones = src.bones;
				copy.rootBone = src.rootBone;
				copy.updateWhenOffscreen = true;
				var mats = new Material[src.sharedMaterials.Length];
				for (int i = 0; i < mats.Length; i++) mats[i] = _material;
				copy.sharedMaterials = mats;
				copy.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
				copy.receiveShadows = false;
				_copies.Add(go);
			}
		}

		private void Update()
		{
			if (Time.time >= _until) { Destroy(this); return; }
			// The streaks drift upward and sideways; it fades in at the start and out over the last half second.
			float age = Time.time - _born, left = _until - Time.time;
			_material.mainTextureOffset = new Vector2(Time.time * 0.13f, -Time.time * 0.45f);
			float fade = Mathf.Clamp01(age / 0.3f) * Mathf.Clamp01(left / 0.5f);
			float pulse = 0.8f + 0.2f * Mathf.Sin(Time.time * 5f);
			Color tint = _material.GetColor("_TintColor");
			tint.a = 0.5f * fade * pulse;
			_material.SetColor("_TintColor", tint);
		}

		private void OnDestroy()
		{
			foreach (GameObject go in _copies) if (go != null) Destroy(go);
			_copies.Clear();
			if (_material != null) Destroy(_material);
		}

		/// <summary>Soft streaks of light (stretched noise) with gaps between them, tiling both ways.</summary>
		private static Texture2D Texture()
		{
			if (_texture != null) return _texture;
			const int W = 128, H = 128;
			_texture = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
			var px = new Color32[W * H];
			for (int x = 0; x < W; x++)
			{
				float ax = x / (float)W * Mathf.PI * 2f;
				for (int y = 0; y < H; y++)
				{
					float ay = y / (float)H * Mathf.PI * 2f;
					// Tiling noise: sample on a torus. Streaks run up (low frequency vertically, high across).
					float n = Mathf.PerlinNoise(5f + Mathf.Cos(ax) * 3f, 9f + Mathf.Sin(ax) * 3f + Mathf.Cos(ay) * 0.8f);
					float m = Mathf.PerlinNoise(2f + Mathf.Cos(ay) * 1.5f + Mathf.Sin(ax), 4f + Mathf.Sin(ay) * 1.5f);
					float v = Mathf.Clamp01((n - 0.42f) * 3f) * Mathf.Lerp(0.5f, 1f, m);
					byte b = (byte)(Mathf.Clamp01(0.25f + v * 0.75f) * 255f);
					px[y * W + x] = new Color32(b, b, b, 255);
				}
			}
			_texture.SetPixels32(px);
			_texture.Apply();
			return _texture;
		}
	}
}
