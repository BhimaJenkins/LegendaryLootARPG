using UnityEngine;

namespace LegendaryLoot
{
	/// <summary>
	/// Unbroken's guard: small glowing shields that circle a character at chest height while it lasts. The picture is
	/// built into the mod (soft-edged, drawn additively so it glows); a textures/unbrokenshield.png replaces it.
	/// </summary>
	public class OrbitShields : MonoBehaviour
	{
		private const string TextureFile = "unbrokenshield.png";
		private const int Count = 3;
		private const float Radius = 0.85f, Height = 1.15f, Size = 0.42f, DegreesPerSecond = 110f, Bob = 0.08f, FadeIn = 0.35f, FadeOut = 0.6f;

		private static Material _material;
		private static bool _triedTexture;
		private readonly Transform[] _shields = new Transform[Count];
		private float _start, _until, _angle;

		public static void Play(Character c, Color tint, float seconds)
		{
			if (c == null) return;
			Material m = MaterialFor();
			if (m == null) return;
			OrbitShields o = c.GetComponent<OrbitShields>();
			if (o == null)
			{
				o = c.gameObject.AddComponent<OrbitShields>();
				o.Build(m, tint);
				o._start = Time.time;
			}
			o._until = Time.time + seconds + FadeOut;   // they fade out just after it ends, as the shield slam hits
		}

		public static void Stop(Character c)
		{
			OrbitShields o = c != null ? c.GetComponent<OrbitShields>() : null;
			if (o != null) Destroy(o);
		}

		private static Material MaterialFor()
		{
			if (_material != null) return _material;
			if (_triedTexture) return null;
			_triedTexture = true;
			Sprite s = Weathering.LoadOverrideOrBuiltIn(TextureFile);   // the textures folder's copy, else the built-in one
			if (s == null) { Plugin.Log.LogWarning($"Unbroken shields: no {TextureFile}."); return null; }
			Shader shader = Shader.Find("Legacy Shaders/Particles/Additive") ?? Shader.Find("Particles/Additive") ?? Shader.Find("Sprites/Default");
			if (shader == null) return null;
			s.texture.wrapMode = TextureWrapMode.Clamp;
			_material = new Material(shader) { mainTexture = s.texture, renderQueue = 3100 };
			return _material;
		}

		private void Build(Material m, Color tint)
		{
			Mesh quad = Quad();
			for (int i = 0; i < Count; i++)
			{
				GameObject go = new GameObject("LLA_UnbrokenShield");
				go.transform.SetParent(transform, false);
				go.AddComponent<MeshFilter>().sharedMesh = quad;
				MeshRenderer r = go.AddComponent<MeshRenderer>();
				r.sharedMaterial = m;
				r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
				r.receiveShadows = false;
				go.transform.localScale = Vector3.one * Size;
				_shields[i] = go.transform;
			}
			_tint = tint;
		}

		private Color _tint;
		private MaterialPropertyBlock _block;

		private static Mesh Quad()
		{
			Mesh mesh = new Mesh { name = "LLA_ShieldQuad" };
			mesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(-0.5f, 0.5f, 0), new Vector3(0.5f, 0.5f, 0) };
			mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
			mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
			mesh.RecalculateBounds();
			return mesh;
		}

		private void LateUpdate()
		{
			float now = Time.time;
			if (now >= _until) { Destroy(this); return; }
			float fadeIn = Mathf.Clamp01((now - _start) / FadeIn), fadeOut = Mathf.Clamp01((_until - now) / FadeOut);
			float alpha = fadeIn * fadeOut;
			float scale = Size * (0.6f + 0.4f * fadeIn) * (0.5f + 0.5f * fadeOut);   // grow in, shrink away
			if (_block == null) _block = new MaterialPropertyBlock();
			// Both: the additive particle shader fades by _TintColor, the sprite shader (its fallback) by _Color.
			_block.SetColor("_TintColor", new Color(_tint.r * 0.5f * alpha, _tint.g * 0.5f * alpha, _tint.b * 0.5f * alpha, 0.5f * alpha));
			_block.SetColor("_Color", new Color(_tint.r, _tint.g, _tint.b, alpha));
			float spin = DegreesPerSecond * (1f + 1.5f * (1f - fadeOut));   // they speed up as they go
			_angle = (_angle + spin * Time.deltaTime) % 360f;
			Camera cam = Utils.GetMainCamera();
			for (int i = 0; i < Count; i++)
			{
				Transform t = _shields[i];
				if (t == null) continue;
				float a = (_angle + i * 360f / Count) * Mathf.Deg2Rad;
				float y = Height + Mathf.Sin(now * 2.2f + i * 2.1f) * Bob;
				t.position = transform.position + new Vector3(Mathf.Cos(a) * Radius, y, Mathf.Sin(a) * Radius);
				if (cam != null) t.rotation = Quaternion.LookRotation(t.position - cam.transform.position, Vector3.up);
				t.localScale = Vector3.one * scale;
				t.GetComponent<MeshRenderer>().SetPropertyBlock(_block);
			}
		}

		private void OnDestroy()
		{
			foreach (Transform t in _shields) if (t != null) Destroy(t.gameObject);
		}
	}
}
