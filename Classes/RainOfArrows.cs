using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// Rain of Arrows (Hunter major): where the shot lands, arrows fall for 3 s on a 6 m circle. Enemies inside take
	/// the talent's % of the shot's damage, spread over 6 ticks (half a second apart). The falling arrows are local
	/// visuals made from the arrow you shot; the damage is dealt in ticks so it can't miss or set off on-hit powers.
	/// </summary>
	public static class RainOfArrows
	{
		private const float Radius = 6f, Duration = 3f, Tick = 0.5f, Height = 18f, FallSpeed = 45f;
		private const int ArrowsPerTick = 7;
		public const string Sound = "rainofarrows.ogg"; // from the audio folder, played once for everyone nearby

		public static void Start(Player owner, Vector3 point, HitData.DamageTypes shot, Skills.SkillType skill, float percent, GameObject arrow)
		{
			GameObject prefab = arrow != null && ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(Utils.GetPrefabName(arrow)) : null;
			Powers.RavenSound.Broadcast(Sound, point);
			Plugin.Instance.StartCoroutine(Run(owner, point, shot, skill, percent, prefab));
		}

		private static IEnumerator Run(Player owner, Vector3 point, HitData.DamageTypes shot, Skills.SkillType skill, float percent, GameObject prefab)
		{
			int ticks = Mathf.RoundToInt(Duration / Tick);
			HitData.DamageTypes perTick = shot;
			perTick.Modify(percent / 100f / ticks);
			for (int i = 0; i < ticks; i++)
			{
				if (owner == null || owner.IsDead()) yield break;
				for (int a = 0; a < ArrowsPerTick; a++) Falling(prefab, point);
				yield return new WaitForSeconds(Tick * 0.4f); // the arrows land, then the hit
				Damage(owner, point, perTick, skill);
				yield return new WaitForSeconds(Tick * 0.6f);
			}
		}

		private static void Damage(Player owner, Vector3 point, HitData.DamageTypes damage, Skills.SkillType skill)
		{
			var done = new HashSet<Character>();
			foreach (Collider col in Physics.OverlapSphere(point, Radius))
			{
				Character c = col.GetComponentInParent<Character>();
				if (c == null || c == owner || c.IsDead() || !done.Add(c)) continue;
				if (c.IsPlayer() || !BaseAI.IsEnemy(owner, c)) continue;
				var hit = new HitData
				{
					m_damage = damage,
					m_point = c.GetCenterPoint(),
					m_dir = Vector3.down,
					m_skill = skill,
					m_hitType = HitData.HitType.Undefined, // can't set off on-hit powers
				};
				hit.SetAttacker(owner);
				c.Damage(hit);
			}
		}

		/// <summary>One arrow falling from the sky to a random spot in the circle (a local visual with no collider).</summary>
		private static void Falling(GameObject prefab, Vector3 center)
		{
			if (prefab == null) return;
			Vector2 r = Random.insideUnitCircle * Radius;
			Vector3 land = center + new Vector3(r.x, 0f, r.y);
			bool inside = Player.m_localPlayer != null && Player.m_localPlayer.InInterior();   // dungeons sit far above the terrain
			if (!inside && ZoneSystem.instance != null && ZoneSystem.instance.GetGroundHeight(land, out float h)) land.y = h;
			Vector3 from = land + new Vector3(Random.Range(-2f, 2f), Height, Random.Range(-2f, 2f));

			// Made switched off, stripped of everything but its looks, then switched on.
			bool was = prefab.activeSelf;
			ZNetView.m_forceDisableInit = true;
			prefab.SetActive(false);
			GameObject go;
			try { go = Object.Instantiate(prefab, from, Quaternion.LookRotation(land - from)); }
			finally { prefab.SetActive(was); ZNetView.m_forceDisableInit = false; }
			foreach (Projectile p in go.GetComponentsInChildren<Projectile>(true)) Object.DestroyImmediate(p);
			foreach (ZSyncTransform z in go.GetComponentsInChildren<ZSyncTransform>(true)) Object.DestroyImmediate(z);
			foreach (ZNetView z in go.GetComponentsInChildren<ZNetView>(true)) Object.DestroyImmediate(z);
			foreach (Rigidbody rb in go.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(rb);
			foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
			go.AddComponent<Faller>().Set(land, FallSpeed);
			go.SetActive(true);
		}

		/// <summary>Moves the arrow straight to where it lands, leaves it stuck there a moment, then removes it.</summary>
		private class Faller : MonoBehaviour
		{
			private Vector3 _to;
			private float _speed, _landedAt = -1f;

			public void Set(Vector3 to, float speed) { _to = to; _speed = speed; }

			private void Update()
			{
				if (_landedAt >= 0f)
				{
					if (Time.time - _landedAt > 1.5f) Destroy(gameObject);
					return;
				}
				transform.position = Vector3.MoveTowards(transform.position, _to, _speed * Time.deltaTime);
				if ((transform.position - _to).sqrMagnitude < 0.01f) _landedAt = Time.time;
			}
		}
	}
}
