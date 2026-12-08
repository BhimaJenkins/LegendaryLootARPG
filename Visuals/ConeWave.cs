using UnityEngine;

namespace LegendaryLoot
{
	/// <summary>
	/// A shockwave rolling out in a cone along the ground (Warlord): a few curved bands of churned air and dust that
	/// sweep from the player to the cone's edge, widening and fading as they go. Drawn by the mod (the game has no
	/// cone-shaped wave), with a soft mottled texture so it reads as force, not a neon line.
	/// </summary>
	public class ConeWave : MonoBehaviour
	{
		private const int Points = 40;
		private static Material _material;

		private LineRenderer[] _bands;
		private Vector3 _origin, _forward;
		private float _born, _range, _halfAngle, _life;
		private Color _color;

		/// <param name="origin">Where it starts (the player's feet).</param>
		/// <param name="forward">The direction it rolls (flattened).</param>
		/// <param name="range">How far it reaches, metres.</param>
		/// <param name="angle">The cone's full width, degrees.</param>
		public static void Play(Vector3 origin, Vector3 forward, float range, float angle, Color color, float life = 0.45f)
		{
			forward.y = 0f;
			if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
			var go = new GameObject("LLA_ConeWave");
			var w = go.AddComponent<ConeWave>();
			w._origin = origin;
			w._forward = forward.normalized;
			w._range = range;
			w._halfAngle = angle * 0.5f;
			w._life = life;
			w._color = color;
			w._born = Time.time;
			// Three bands, one behind the other, like ripples.
			w._bands = new LineRenderer[3];
			for (int i = 0; i < w._bands.Length; i++)
			{
				var child = new GameObject("Band" + i);
				child.transform.SetParent(go.transform, false);
				child.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // flat on the ground
				var line = child.AddComponent<LineRenderer>();
				line.alignment = LineAlignment.TransformZ;
				line.positionCount = Points;
				line.useWorldSpace = true;
				line.textureMode = LineTextureMode.Stretch;
				line.sharedMaterial = Material();
				line.numCapVertices = 4;
				w._bands[i] = line;
			}
			w.Update();
		}

		private void Update()
		{
			float t = (Time.time - _born) / _life;
			if (t >= 1f) { Destroy(gameObject); return; }
			for (int i = 0; i < _bands.Length; i++)
			{
				// Each band starts a little later and lags behind the one in front.
				float bt = Mathf.Clamp01((t - i * 0.12f) / (1f - i * 0.12f));
				LineRenderer line = _bands[i];
				if (bt <= 0f) { line.enabled = false; continue; }
				line.enabled = true;
				float ease = 1f - (1f - bt) * (1f - bt);        // fast out, slowing at the edge
				float dist = Mathf.Lerp(0.6f, _range, ease);
				for (int k = 0; k < Points; k++)
				{
					float a = Mathf.Lerp(-_halfAngle, _halfAngle, k / (float)(Points - 1));
					Vector3 dir = Quaternion.Euler(0f, a, 0f) * _forward;
					Vector3 p = _origin + dir * dist;
					p.y = ZoneSystem.instance != null && ZoneSystem.instance.GetGroundHeight(p, out float h) ? h + 0.15f : _origin.y + 0.15f;
					line.SetPosition(k, p);
				}
				// Thick and bright at first, thinning and fading as it spreads; the back bands are fainter.
				float width = Mathf.Lerp(0.9f, 0.35f, ease) * (1f - i * 0.25f);
				line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(0.15f, 1f), new Keyframe(0.85f, 1f), new Keyframe(1f, 0.2f));
				line.widthMultiplier = width;
				float alpha = _color.a * (1f - bt) * (1f - i * 0.3f);
				Color c = new Color(_color.r, _color.g, _color.b, alpha);
				line.startColor = line.endColor = c;
			}
		}

		/// <summary>A soft, mottled band (bright core, ragged edges) that tiles along the arc.</summary>
		private static Material Material()
		{
			if (_material != null) return _material;
			const int W = 128, H = 32;
			var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
			var px = new Color32[W * H];
			for (int x = 0; x < W; x++)
			{
				float ang = x / (float)W * Mathf.PI * 2f;
				float cx = Mathf.Cos(ang), sy = Mathf.Sin(ang);
				for (int y = 0; y < H; y++)
				{
					float v = (y + 0.5f) / H * 2f - 1f;
					float across = Mathf.Clamp01(1f - Mathf.Abs(v));
					across = across * across * (3f - 2f * across);
					float n = Mathf.PerlinNoise(3f + cx * 2.5f + v * 0.8f, 7f + sy * 2.5f);
					float fine = Mathf.PerlinNoise(11f + cx * 8f, 5f + sy * 8f + v);
					float a = Mathf.Clamp01(across * Mathf.Lerp(0.45f, 1f, n) * Mathf.Lerp(0.7f, 1f, fine));
					px[y * W + x] = new Color32(255, 255, 255, (byte)(a * 255f));
				}
			}
			tex.SetPixels32(px);
			tex.Apply();
			Shader shader = Shader.Find("Legacy Shaders/Particles/Alpha Blended") ?? Shader.Find("Sprites/Default");
			_material = new Material(shader) { mainTexture = tex };
			return _material;
		}
	}
}
