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
		private float _length, _start, _speed = 1f;

		/// <param name="speed">1 = the effect's own pace; 1.5 = 50% faster.</param>
		/// <param name="skip">Seconds (as you'd see them, at that speed) cut from the start of the reversed effect:
		/// most bursts end with a stretch of nothing, which would play first.</param>
		public static void Play(string prefabName, Vector3 pos, Transform follow = null, float speed = 1f, float skip = 0f)
		{
			GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefabName) : null;
			if (prefab == null) { Plugin.Debug($"[Vfx] {prefabName} not found"); return; }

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
				ps.useAutoRandomSeed = false;
				ps.randomSeed = 12345;
				float life = main.startLifetime.mode == ParticleSystemCurveMode.Constant ? main.startLifetime.constant : main.startLifetime.constantMax;
				r._length = Mathf.Max(r._length, main.duration + life);
				// Only systems that aren't a child of another system get simulated (children come along).
				if (ps.transform.parent == null || ps.transform.parent.GetComponentInParent<ParticleSystem>() == null) r._roots.Add(ps);
			}
			r._length = Mathf.Clamp(r._length, 0.2f, 6f);
			r._speed = Mathf.Max(0.1f, speed);
			r._length = Mathf.Max(0.5f, r._length - skip * r._speed); // keep at least half a second of effect
			r._start = Time.time;
			go.SetActive(true);
			r.Step();
		}

		private void Update() => Step();

		private void Step()
		{
			float t = _length - (Time.time - _start) * _speed; // the effect's own clock, running backward
			if (t <= 0f) { Destroy(gameObject); return; }
			foreach (ParticleSystem ps in _roots)
			{
				if (ps == null) continue;
				ps.Simulate(t, true, true, true);
				ps.Pause(true);
			}
		}
	}
}
