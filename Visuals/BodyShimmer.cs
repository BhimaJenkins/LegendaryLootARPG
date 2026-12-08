using System.Collections.Generic;
using UnityEngine;

namespace LegendaryLoot
{
	/// <summary>
	/// A shimmering aura over a character's body and gear (Unbroken): tiny soft sparks of light rise off every part of
	/// them, all over their surface, and fade as they drift, so their whole shape glows and flickers in that color and
	/// follows every animation. (A true outline needs a shader the game doesn't have; drawing the body a second time
	/// flickered against the real one, so this uses sparks shed from the body's surface instead.)
	/// </summary>
	public class BodyShimmer : MonoBehaviour
	{
		private static Material _material;
		private readonly List<ParticleSystem> _systems = new List<ParticleSystem>();
		private float _until;
		private bool _stopping;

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
			s._stopping = false;
		}

		public static void Stop(Character c)
		{
			var s = c != null ? c.GetComponent<BodyShimmer>() : null;
			if (s != null) Destroy(s);
		}

		private void Build(Color color)
		{
			foreach (SkinnedMeshRenderer src in GetComponentsInChildren<SkinnedMeshRenderer>())
			{
				if (src == null || src.sharedMesh == null || !src.enabled) continue;
				var go = new GameObject("LLA_Shimmer");
				go.transform.SetParent(src.transform, false);
				var ps = go.AddComponent<ParticleSystem>();
				ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

				var main = ps.main;
				main.loop = true;
				main.duration = 1f;
				main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.8f);
				main.startSpeed = 0f;
				main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.11f);
				main.startColor = new ParticleSystem.MinMaxGradient(color, Color.Lerp(color, Color.white, 0.6f));
				main.simulationSpace = ParticleSystemSimulationSpace.World; // a faint trail as you move
				main.maxParticles = 400;
				main.gravityModifier = -0.04f;                              // drift gently upward

				// More sparks from bigger pieces (the body, a cape) than from small ones.
				float size = src.sharedMesh.bounds.size.magnitude;
				var emission = ps.emission;
				emission.rateOverTime = Mathf.Clamp(size * 90f, 15f, 160f);

				var shape = ps.shape;
				shape.shapeType = ParticleSystemShapeType.SkinnedMeshRenderer;
				shape.skinnedMeshRenderer = src;
				shape.meshShapeType = ParticleSystemMeshShapeType.Triangle;
				shape.normalOffset = 0.02f;

				var col = ps.colorOverLifetime;
				col.enabled = true;
				var fade = new Gradient();
				fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
					new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.25f), new GradientAlphaKey(0f, 1f) });
				col.color = fade;

				var noise = ps.noise;                                       // the shimmer: a little wander
				noise.enabled = true;
				noise.strength = 0.15f;
				noise.frequency = 2f;
				noise.scrollSpeed = 1.5f;

				var r = go.GetComponent<ParticleSystemRenderer>();
				r.sharedMaterial = Material();
				r.renderMode = ParticleSystemRenderMode.Billboard;
				r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
				r.receiveShadows = false;

				ps.Play();
				_systems.Add(ps);
			}
		}

		private void Update()
		{
			if (_stopping || Time.time < _until) return;
			// Stop making sparks; the last ones fade out on their own, then it all goes away.
			_stopping = true;
			foreach (ParticleSystem ps in _systems) if (ps != null) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
			Destroy(this, 1f);
		}

		private void OnDestroy()
		{
			foreach (ParticleSystem ps in _systems) if (ps != null) Destroy(ps.gameObject);
			_systems.Clear();
		}

		/// <summary>A soft round glow, additive if the game has an additive particle shader loaded.</summary>
		private static Material Material()
		{
			if (_material != null) return _material;
			Shader shader = FindShader("Legacy Shaders/Particles/Additive", "Particles/Additive", "Legacy Shaders/Particles/Alpha Blended",
				"Particles/Alpha Blended", "Sprites/Default");
			const int N = 32;
			var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
			var px = new Color32[N * N];
			for (int y = 0; y < N; y++)
				for (int x = 0; x < N; x++)
				{
					float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
					float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
					a = a * a;
					px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255f));
				}
			tex.SetPixels32(px);
			tex.Apply();
			_material = new Material(shader) { mainTexture = tex, name = "LLA_ShimmerSpark" };
			Plugin.Debug($"[Shimmer] using shader '{shader?.name}'");
			return _material;
		}

		/// <summary>The first shader of these names that's loaded (searching what the game has loaded, not just built-ins).</summary>
		private static Shader FindShader(params string[] names)
		{
			var loaded = new Dictionary<string, Shader>();
			foreach (Shader s in Resources.FindObjectsOfTypeAll<Shader>())
				if (s != null && !loaded.ContainsKey(s.name)) loaded[s.name] = s;
			foreach (string n in names)
			{
				if (loaded.TryGetValue(n, out Shader s) && s.isSupported) return s;
				Shader f = Shader.Find(n);
				if (f != null && f.isSupported) return f;
			}
			return Shader.Find("Sprites/Default");
		}
	}
}
