using System.Collections.Generic;
using UnityEngine;

namespace LegendaryLoot
{
	/// <summary>
	/// A shockwave rolling out in a cone (Warlord): a few curved curtains of churned air that rise from the ground and
	/// sweep from the player to the cone's edge, thinning and fading as they go. Drawn by the mod (the game has no
	/// cone-shaped wave). Each curtain is drawn twice: a soft dusty layer, and (if the game has one to borrow) a
	/// heat-haze layer that bends what's seen through it, like the air over a fire.
	/// </summary>
	public class ConeWave : MonoBehaviour
	{
		private const int Segments = 32;
		private static Material _dust, _haze;
		private static bool _hazeSearched;

		private class Band
		{
			public Mesh Mesh;
			public MeshRenderer Dust, Haze;
			public Vector3[] Verts;
		}

		private Band[] _bands;
		private Vector3 _origin, _forward;
		private float _born, _range, _halfAngle, _life;
		private Color _color;

		/// <param name="origin">Where it starts (the player's feet).</param>
		/// <param name="forward">The direction it rolls (flattened).</param>
		/// <param name="range">How far it reaches, metres.</param>
		/// <param name="angle">The cone's full width, degrees.</param>
		public static void Play(Vector3 origin, Vector3 forward, float range, float angle, Color color, float life = 0.5f)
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
			Material haze = Haze();
			w._bands = new Band[3]; // ripples, one behind the other
			for (int i = 0; i < w._bands.Length; i++)
			{
				var b = new Band { Mesh = new Mesh(), Verts = new Vector3[(Segments + 1) * 2] };
				var uv = new Vector2[b.Verts.Length];
				var tris = new int[Segments * 6];
				for (int k = 0; k <= Segments; k++)
				{
					float u = k / (float)Segments * 3f; // the texture repeats 3 times across the arc
					uv[k * 2] = new Vector2(u, 0f);     // bottom
					uv[k * 2 + 1] = new Vector2(u, 1f); // top
					if (k < Segments)
					{
						int v = k * 2, t = k * 6;
						tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2;
						tris[t + 3] = v + 1; tris[t + 4] = v + 3; tris[t + 5] = v + 2;
					}
				}
				b.Mesh.vertices = b.Verts;
				b.Mesh.uv = uv;
				b.Mesh.triangles = tris;
				b.Dust = Layer(go.transform, b.Mesh, Dust(), "Dust" + i);
				if (haze != null) b.Haze = Layer(go.transform, b.Mesh, haze, "Haze" + i);
				w._bands[i] = b;
			}
			w.Update();
		}

		private static MeshRenderer Layer(Transform parent, Mesh mesh, Material mat, string name)
		{
			var child = new GameObject(name);
			child.transform.SetParent(parent, false);
			child.AddComponent<MeshFilter>().sharedMesh = mesh;
			var r = child.AddComponent<MeshRenderer>();
			r.sharedMaterial = mat;
			r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			r.receiveShadows = false;
			return r;
		}

		private void Update()
		{
			float t = (Time.time - _born) / _life;
			if (t >= 1f)
			{
				foreach (Band b in _bands) Destroy(b.Mesh);
				Destroy(gameObject);
				return;
			}
			for (int i = 0; i < _bands.Length; i++)
			{
				Band b = _bands[i];
				// Each band starts a little later and lags behind the one in front.
				float bt = Mathf.Clamp01((t - i * 0.12f) / (1f - i * 0.12f));
				bool on = bt > 0f;
				b.Dust.enabled = on;
				if (b.Haze != null) b.Haze.enabled = on;
				if (!on) continue;
				float ease = 1f - (1f - bt) * (1f - bt);       // fast out, slowing at the edge
				float dist = Mathf.Lerp(0.6f, _range, ease);
				float height = Mathf.Lerp(1.2f, 0.6f, ease) * (1f - i * 0.2f);
				float lean = Mathf.Lerp(0.9f, 0.5f, ease); // how far the crest runs ahead of the foot
				for (int k = 0; k <= Segments; k++)
				{
					float f = k / (float)Segments;
					float a = Mathf.Lerp(-_halfAngle, _halfAngle, f);
					Vector3 dir = Quaternion.Euler(0f, a, 0f) * _forward;
					Vector3 p = _origin + dir * (dist - lean);
					p.y = ZoneSystem.instance != null && ZoneSystem.instance.GetGroundHeight(p, out float h) ? h : _origin.y;
					// The crest undulates like a sound wave: ripples running along it, a little up and down and in and out.
					float ripple = Mathf.Sin(f * 14f - Time.time * 22f + i * 1.7f);
					float ends = Mathf.Sin(f * Mathf.PI);                   // lower and thinner toward the cone's sides
					b.Verts[k * 2] = p;
					b.Verts[k * 2 + 1] = p + dir * (lean + ripple * 0.12f) + Vector3.up * (height * (0.55f + 0.45f * ends) + ripple * 0.08f);
				}
				b.Mesh.vertices = b.Verts;
				b.Mesh.RecalculateBounds();
				float alpha = _color.a * (1f - bt * bt * bt) * (1f - i * 0.3f); // stays strong as it rolls out, fading only at the end
				var block = new MaterialPropertyBlock();
				block.SetColor("_TintColor", new Color(_color.r * 0.5f, _color.g * 0.5f, _color.b * 0.5f, Mathf.Min(1f, alpha * 0.75f)));
				block.SetColor("_Color", new Color(_color.r, _color.g, _color.b, alpha));
				b.Dust.SetPropertyBlock(block);
			}
		}

		/// <summary>
		/// The wave: wispy and see-through at its foot, building to a bright crest along its leading (top) edge, in
		/// fiery orange (deep red-orange low, hot yellow-orange at the crest), with fine streaks running up it.
		/// </summary>
		private static Material Dust()
		{
			if (_dust != null) return _dust;
			const int W = 256, H = 64;
			var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
			tex.wrapModeV = TextureWrapMode.Clamp;
			var px = new Color32[W * H];
			var low = new Color(0.85f, 0.25f, 0.04f);
			var crest = new Color(1f, 0.68f, 0.18f);
			for (int x = 0; x < W; x++)
			{
				float ang = x / (float)W * Mathf.PI * 2f;
				float cx = Mathf.Cos(ang), sy = Mathf.Sin(ang);
				for (int y = 0; y < H; y++)
				{
					float v = (y + 0.5f) / H;                                         // 0 foot .. 1 crest
					float body = Mathf.Pow(v, 2.4f) * 0.45f;                          // faint below, building up
					float peak = Mathf.Exp(-Mathf.Pow((v - 0.88f) / 0.07f, 2f));      // the bright crest line
					float top = Mathf.Clamp01((1f - v) / 0.05f);                      // soft cut at the very edge
					// Streaks running up the wave (fast across, slow up), and broader blotches.
					float streak = Mathf.PerlinNoise(cx * 22f + 40f, sy * 22f + v * 1.5f);
					float blotch = Mathf.PerlinNoise(3f + cx * 2.5f, 7f + sy * 2.5f + v * 1.2f);
					float a = (body + peak) * top * Mathf.Lerp(0.45f, 1.1f, streak) * Mathf.Lerp(0.6f, 1.1f, blotch);
					Color c = Color.Lerp(low, crest, Mathf.Clamp01(v * 0.6f + peak * 0.6f));
					px[y * W + x] = new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), (byte)(Mathf.Clamp01(a) * 255f));
				}
			}
			tex.SetPixels32(px);
			tex.Apply();
			Shader shader = Shader.Find("Legacy Shaders/Particles/Alpha Blended") ?? Shader.Find("Sprites/Default");
			_dust = new Material(shader) { mainTexture = tex };
			return _dust;
		}

		/// <summary>
		/// The heat-haze look: borrowed from one of the game's own effects whose material bends what's behind it
		/// (the shader names say "distort", "refract" or "heat"). Looked for once; null if the game has none to borrow.
		/// </summary>
		private static Material Haze()
		{
			if (_hazeSearched) return _haze;
			_hazeSearched = true;
			if (ZNetScene.instance == null) return null;
			var seen = new HashSet<string>();
			foreach (GameObject prefab in ZNetScene.instance.m_prefabs)
			{
				if (prefab == null) continue;
				foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
					foreach (Material m in r.sharedMaterials)
					{
						if (m == null || m.shader == null) continue;
						string s = m.shader.name.ToLowerInvariant();
						if (!(s.Contains("distort") || s.Contains("refract") || s.Contains("heat"))) continue;
						if (seen.Add(m.shader.name)) Plugin.Log.LogInfo($"[ConeWave] haze shader '{m.shader.name}' on {prefab.name} ({m.name})");
						if (_haze == null) _haze = new Material(m) { name = "LLA_WarlordHaze" };
					}
			}
			if (_haze == null) Plugin.Log.LogInfo("[ConeWave] no heat-haze material in the game to borrow: dust only");
			return _haze;
		}
	}
}
