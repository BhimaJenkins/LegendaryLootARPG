using System.Collections.Generic;
using UnityEngine;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// Plays one of the game's particle effects backward (a burst becomes things gathering in). Particle systems can't
	/// run in reverse, so each frame the effect is re-simulated from the start to an earlier moment, with a fixed
	/// random seed so every frame shows the same particles. Its own sounds are removed. Local only (your game).
	/// </summary>
	public class ReverseVfx : MonoBehaviour
	{
		private readonly List<ParticleSystem> _roots = new List<ParticleSystem>();
		private float _length, _start, _speed = 1f, _stop;

		/// <param name="speed">1 = the effect's own pace; 1.5 = 50% faster.</param>
		/// <param name="skip">Seconds (as you'd see them, at that speed) cut from the start of the reversed effect:
		/// most bursts end with a stretch of nothing, which would play first.</param>
		/// <param name="last">If above 0: play only the effect's last this-many seconds (backward: from its end, less skip,
		/// to that many seconds before it). The whole effect is used, however long, and looping effects are made to end.</param>
		/// <param name="grey">Turn its colors to greyscale (keeping brightness and transparency).</param>
		/// <param name="tint">With grey: the grey is colored this way (orange, say), keeping its brightness.</param>
		/// <param name="scale">Its size: 0.5 = half.</param>
		/// <param name="opacity">0 to 1: how see-through the whole effect is (1 = as the game made it).</param>
		/// <returns>The playing effect (gone when it ends), or null.</returns>
		public static ReverseVfx Play(string prefabName, Vector3 pos, Transform follow = null, float speed = 1f, float skip = 0f,
			float last = 0f, bool grey = false, float opacity = 1f, Color? tint = null, float scale = 1f)
		{
			GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefabName) : null;
			if (prefab == null) { Plugin.Debug($"[Vfx] {prefabName} not found"); return null; }
			Spawned.Add(prefab.name);

			bool was = prefab.activeSelf;
			prefab.SetActive(false);
			GameObject go;
			try { go = Object.Instantiate(prefab, pos, Quaternion.identity); }
			finally { prefab.SetActive(was); }
			if (follow != null) go.transform.SetParent(follow, true);
			foreach (ZSFX z in go.GetComponentsInChildren<ZSFX>(true)) Object.DestroyImmediate(z);
			foreach (AudioSource a in go.GetComponentsInChildren<AudioSource>(true)) Object.DestroyImmediate(a);
			foreach (TimedDestruction t in go.GetComponentsInChildren<TimedDestruction>(true)) Object.DestroyImmediate(t);

			var r = go.AddComponent<ReverseVfx>();
			foreach (ParticleSystem ps in go.GetComponentsInChildren<ParticleSystem>(true))
			{
				ParticleSystem.MainModule main = ps.main;
				main.playOnAwake = false;
				if (last > 0f) main.loop = false; // so the effect has an end to start from
				if (follow != null)
				{
					// It rides along with whoever it follows. Re-simulating from the start every frame while they move makes
					// world-space particles take in a huge "emitter speed" and fling or stretch across the screen, so the
					// particles live in the follower's space and take no speed from the movement.
					main.simulationSpace = ParticleSystemSimulationSpace.Local;
					main.emitterVelocityMode = ParticleSystemEmitterVelocityMode.Custom;
					main.emitterVelocity = Vector3.zero;
					ParticleSystem.InheritVelocityModule inherit = ps.inheritVelocity;
					inherit.enabled = false;
				}
				ps.useAutoRandomSeed = false;
				ps.randomSeed = 12345;
				float life = main.startLifetime.mode == ParticleSystemCurveMode.Constant ? main.startLifetime.constant : main.startLifetime.constantMax;
				r._length = Mathf.Max(r._length, main.duration + life);
				// Only systems that aren't a child of another system get simulated (children come along).
				if (ps.transform.parent == null || ps.transform.parent.GetComponentInParent<ParticleSystem>() == null) r._roots.Add(ps);
			}
			r._speed = Mathf.Max(0.1f, speed);
			if (last > 0f)
			{
				// Its very end is often empty (the last particles already gone), so skip starts that many seconds earlier.
				r._length = Mathf.Max(0.2f, Mathf.Clamp(r._length, 0.2f, 30f) - skip);
				r._stop = Mathf.Max(0f, r._length - last);
				Plugin.Debug($"[Vfx] {prefabName}: {r._length:0.0} s long, playing {r._length:0.0} -> {r._stop:0.0} backward");
			}
			else
			{
				r._length = Mathf.Clamp(r._length, 0.2f, 6f);
				r._length = Mathf.Max(0.5f, r._length - skip * r._speed); // keep at least half a second of effect
			}
			r._start = Time.time;
			if (grey || opacity < 1f) Recolor(go, grey, Mathf.Clamp01(opacity), tint);
			if (!Mathf.Approximately(scale, 1f))
			{
				// Particles follow the object's size only in Hierarchy scaling mode.
				foreach (ParticleSystem ps in go.GetComponentsInChildren<ParticleSystem>(true))
				{
					ParticleSystem.MainModule m = ps.main;
					m.scalingMode = ParticleSystemScalingMode.Hierarchy;
				}
				go.transform.localScale *= scale;
			}
			ActivateLocal(go);
			r.Step();
			return r;
		}

		/// <summary>
		/// Plays an effect forward, riding along with a character (its particles move with them), optionally recolored:
		/// tint turns it into that color (keeping its brightness), scale sizes it. Removes itself after maxSeconds if the effect doesn't.
		/// </summary>
		public static GameObject PlayAttached(string prefabName, Transform follow, Color? tint = null, float maxSeconds = 12f, float scale = 1f)
		{
			GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefabName) : null;
			if (prefab == null || follow == null) { Plugin.Debug($"[Vfx] {prefabName} not found"); return null; }
			Spawned.Add(prefab.name);
			bool was = prefab.activeSelf;
			prefab.SetActive(false);
			GameObject go;
			try { go = Instantiate(prefab, follow.position, follow.rotation, follow); }
			finally { prefab.SetActive(was); }
			foreach (ParticleSystem ps in go.GetComponentsInChildren<ParticleSystem>(true))
			{
				ParticleSystem.MainModule main = ps.main;
				main.simulationSpace = ParticleSystemSimulationSpace.Local;
				main.emitterVelocityMode = ParticleSystemEmitterVelocityMode.Custom;
				main.emitterVelocity = Vector3.zero;
				ParticleSystem.InheritVelocityModule inherit = ps.inheritVelocity;
				inherit.enabled = false;
				if (!Mathf.Approximately(scale, 1f)) main.scalingMode = ParticleSystemScalingMode.Hierarchy; // so the size below applies
			}
			if (!Mathf.Approximately(scale, 1f)) go.transform.localScale *= scale;
			if (tint != null) Recolor(go, true, 1f, tint);
			ActivateLocal(go);
			Destroy(go, maxSeconds);
			return go;
		}

		/// <summary>Prefab names of game effects we've shown. A stray world record of one of these is ours and safe to remove.</summary>
		public static readonly HashSet<string> Spawned = new HashSet<string> { "vfx_ColdBall_Hit" };

		/// <summary>
		/// Switches on an effect copy as a local-only object. Some game effects are networked (they carry a ZNetView), and
		/// switching one on normally gives it a saved world record. Removing the copy with a timer leaves that record behind,
		/// and the loading screen then waits for it forever (the dungeon black screen). Local-only copies get no record.
		/// </summary>
		public static void ActivateLocal(GameObject go)
		{
			bool was = ZNetView.m_forceDisableInit;
			ZNetView.m_forceDisableInit = true;
			try { go.SetActive(true); }
			finally { ZNetView.m_forceDisableInit = was; }
		}

		/// <summary>
		/// A game effect played once as a local-only copy (only this player's game shows it), at a spot or following
		/// <paramref name="follow"/>, removed once it has played (its own timer, or 10 s).
		/// </summary>
		public static GameObject SpawnLocal(string prefabName, Vector3 pos, float scale = 1f, Quaternion? rot = null, Transform follow = null) =>
			SpawnLocal(ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefabName) : null, pos, scale, rot, follow);

		public static GameObject SpawnLocal(GameObject prefab, Vector3 pos, float scale = 1f, Quaternion? rot = null, Transform follow = null)
		{
			if (prefab == null) return null;
			Spawned.Add(prefab.name);
			bool was = prefab.activeSelf;
			prefab.SetActive(false);
			GameObject go;
			try { go = Object.Instantiate(prefab, pos, rot ?? Quaternion.identity); }
			finally { prefab.SetActive(was); }
			if (follow != null) go.transform.SetParent(follow, true);
			if (!Mathf.Approximately(scale, 1f)) go.transform.localScale *= scale;
			// Its own timer needs a world record to work, so it's ours to remove: after the game's timeout, or 10 s.
			float seconds = 10f;
			foreach (TimedDestruction t in go.GetComponentsInChildren<TimedDestruction>(true)) seconds = Mathf.Max(seconds, t.m_timeout + 1f);
			ActivateLocal(go);
			Destroy(go, seconds);
			return go;
		}

		// ---------- greyscale ----------

		private static readonly string[] ColorProps = { "_Color", "_TintColor", "_EmissionColor", "_MainColor", "_BaseColor" };

		private static bool _grey;
		private static Color? _tint;
		private static float _alpha = 1f;

		/// <summary>Every color of an effect (particles, trails, materials, lights) turned grey and/or more see-through.</summary>
		public static void Recolor(GameObject go, bool grey, float opacity, Color? tint = null)
		{
			_tint = grey ? tint : null;
			_grey = grey;
			_alpha = opacity;
			foreach (ParticleSystem ps in go.GetComponentsInChildren<ParticleSystem>(true))
			{
				ParticleSystem.MainModule main = ps.main;
				main.startColor = Grey(main.startColor);
				ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
				if (col.enabled) col.color = Grey(col.color);
				ParticleSystem.ColorBySpeedModule speed = ps.colorBySpeed;
				if (speed.enabled) speed.color = Grey(speed.color);
				ParticleSystem.TrailModule trails = ps.trails;
				if (trails.enabled)
				{
					trails.colorOverLifetime = Grey(trails.colorOverLifetime);
					trails.colorOverTrail = Grey(trails.colorOverTrail);
				}
			}
			foreach (Renderer rd in go.GetComponentsInChildren<Renderer>(true))
				foreach (Material m in rd.materials) // instances: the game's own materials stay as they are
				{
					if (m == null) continue;
					foreach (string prop in ColorProps)
						if (m.HasProperty(prop)) m.SetColor(prop, Grey(m.GetColor(prop)));
				}
			foreach (Light l in go.GetComponentsInChildren<Light>(true))
			{
				l.color = Grey(l.color);
				l.intensity *= _alpha;
			}
			_grey = false;
			_alpha = 1f;
			_tint = null;
		}

		private static Color Grey(Color c)
		{
			if (!_grey) return new Color(c.r, c.g, c.b, c.a * _alpha);
			// Brightness-preserving grey (a little lifted, since purple reads dark once its color is gone).
			float v = Mathf.Clamp(Mathf.Max(c.r, c.g, c.b) * 0.6f + (0.299f * c.r + 0.587f * c.g + 0.114f * c.b) * 0.4f, 0f, 16f);
			if (_tint is Color t) return new Color(v * t.r, v * t.g, v * t.b, c.a * _alpha);
			return new Color(v, v, v, c.a * _alpha);
		}

		private static Gradient Grey(Gradient g)
		{
			if (g == null) return null;
			var keys = g.colorKeys;
			for (int i = 0; i < keys.Length; i++) keys[i].color = Grey(keys[i].color);
			var alphas = g.alphaKeys;
			for (int i = 0; i < alphas.Length; i++) alphas[i].alpha *= _alpha;
			var copy = new Gradient { mode = g.mode };
			copy.SetKeys(keys, alphas);
			return copy;
		}

		private static ParticleSystem.MinMaxGradient Grey(ParticleSystem.MinMaxGradient m)
		{
			switch (m.mode)
			{
				case ParticleSystemGradientMode.Color: return new ParticleSystem.MinMaxGradient(Grey(m.color));
				case ParticleSystemGradientMode.TwoColors: return new ParticleSystem.MinMaxGradient(Grey(m.colorMin), Grey(m.colorMax));
				case ParticleSystemGradientMode.Gradient:
				{
					var r = new ParticleSystem.MinMaxGradient(Grey(m.gradient));
					return r;
				}
				case ParticleSystemGradientMode.TwoGradients: return new ParticleSystem.MinMaxGradient(Grey(m.gradientMin), Grey(m.gradientMax));
				case ParticleSystemGradientMode.RandomColor:
				{
					var r = new ParticleSystem.MinMaxGradient(Grey(m.gradient)) { mode = ParticleSystemGradientMode.RandomColor };
					return r;
				}
				default: return m;
			}
		}

		private void Update() => Step();

		private void Step()
		{
			float t = _length - (Time.time - _start) * _speed; // the effect's own clock, running backward
			if (t <= _stop) { Destroy(gameObject); return; }
			foreach (ParticleSystem ps in _roots)
			{
				if (ps == null) continue;
				ps.Simulate(t, true, true, true);
				ps.Pause(true);
			}
		}
	}
}
