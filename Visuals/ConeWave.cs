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
				float height = Mathf.Lerp(1.5f, 0.7f, ease) * (1f - i * 0.2f);
				for (int k = 0; k <= Segments; k++)
				{
					float a = Mathf.Lerp(-_halfAngle, _halfAngle, k / (float)Segments);
					Vector3 dir = Quaternion.Euler(0f, a, 0f) * _forward;
					Vector3 p = _origin + dir * dist;
					p.y = ZoneSystem.instance != null && ZoneSystem.instance.GetGroundHeight(p, out float h) ? h : _origin.y;
					// The curtain leans outward a little, like a wave front.
					b.Verts[k * 2] = p - dir * 0.1f;
					b.Verts[k * 2 + 1] = p + dir * 0.35f + Vector3.up * height;
				}
				b.Mesh.vertices = b.Verts;
				b.Mesh.RecalculateBounds();
				float alpha = _color.a * (1f - bt) * (1f - i * 0.3f);
				var block = new MaterialPropertyBlock();
				block.SetColor("_TintColor", new Color(_color.r * 0.5f, _color.g * 0.5f, _color.b * 0.5f, alpha * 0.5f));
				block.SetColor("_Color", new Color(_color.r, _color.g, _color.b, alpha));
				b.Dust.SetPropertyBlock(block);
			}
		}

		/// <summary>A soft, mottled curtain: densest near the ground, wisping away toward the top, ragged at the ends.</summary>
		private static Material Dust()
		{
			if (_dust != null) return _dust;
			const int W = 128, H = 64;
			var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
			tex.wrapModeV = TextureWrapMode.Clamp;
			var px = new Color32[W * H];
			for (int x = 0; x < W; x++)
			{
				float ang = x / (float)W * Mathf.PI * 2f;
				float cx = Mathf.Cos(ang), sy = Mathf.Sin(ang);
				for (int y = 0; y < H; y++)
				{
					float v = (y + 0.5f) / H;                                       // 0 ground .. 1 top
					float rise = Mathf.Clamp01(v / 0.08f) * Mathf.Pow(1f - v, 1.6f); // soft at the ground line, fading up
					float n = Mathf.PerlinNoise(3f + cx * 2.5f, 7f + sy * 2.5f + v * 2.2f);
					float fine = Mathf.PerlinNoise(11f + cx * 8f, 5f + sy * 8f + v * 5f);
					float a = Mathf.Clamp01(rise * Mathf.Lerp(0.35f, 1.15f, n) * Mathf.Lerp(0.65f, 1f, fine));
					px[y * W + x] = new Color32(255, 255, 255, (byte)(a * 255f));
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
