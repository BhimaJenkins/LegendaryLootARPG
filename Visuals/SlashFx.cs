using UnityEngine;

namespace LegendaryLoot
{
	/// <summary>
	/// A bright sword-slash streak (Blitz): a crescent of light that sweeps around in front of the player along the swing,
	/// with a hot leading edge and a fading tail, then fades out. Tilted differently each swing so a flurry reads as many
	/// cuts from many angles. Drawn by the mod.
	/// </summary>
	public class SlashFx : MonoBehaviour
	{
		private const int Segments = 28;
		private static Material _material;

		private Mesh _mesh;
		private Color[] _colors;
		private float _born, _sweep, _life;
		private Color _color;

		/// <param name="at">The swing's centre (the player's chest).</param>
		/// <param name="forward">Where the player faces.</param>
		/// <param name="roll">The slash's tilt, degrees (0 flat, 90 an upward cut).</param>
		/// <param name="mirror">Swing right-to-left instead of left-to-right.</param>
		/// <param name="size">1 normal; bigger for the finishing blow.</param>
		public static void Play(Vector3 at, Vector3 forward, float roll, bool mirror, Color color, float size = 1f, float life = 0.32f)
		{
			forward.y = 0f;
			if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
			var go = new GameObject("LLA_Slash");
			go.transform.position = at;
			go.transform.rotation = Quaternion.LookRotation(forward.normalized) * Quaternion.Euler(0f, 0f, roll);
			var s = go.AddComponent<SlashFx>();
			s._born = Time.time;
			s._sweep = life * 0.4f;
			s._life = life;
			s._color = color;

			// A crescent in the local XZ plane: 150 degrees around the front, thick in the middle, thin at the ends.
			const float arc = 150f;
			float radius = 1.7f * size, thick = 0.45f * size;
			var verts = new Vector3[(Segments + 1) * 2];
			var uv = new Vector2[verts.Length];
			var tris = new int[Segments * 6];
			for (int k = 0; k <= Segments; k++)
			{
				float f = k / (float)Segments;
				if (mirror) f = 1f - f;
				float a = Mathf.Deg2Rad * Mathf.Lerp(-arc * 0.5f, arc * 0.5f, f);
				var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
				float t = Mathf.Sin(f * Mathf.PI);                       // thickest mid-swing
				verts[k * 2] = dir * (radius - thick * t);
				verts[k * 2 + 1] = dir * radius;
				uv[k * 2] = new Vector2(f, 0f);
				uv[k * 2 + 1] = new Vector2(f, 1f);
				if (k < Segments)
				{
					int v = k * 2, i = k * 6;
					tris[i] = v; tris[i + 1] = v + 1; tris[i + 2] = v + 2;
					tris[i + 3] = v + 1; tris[i + 4] = v + 3; tris[i + 5] = v + 2;
				}
			}
			s._mesh = new Mesh { vertices = verts, uv = uv, triangles = tris };
			s._colors = new Color[verts.Length];
			s._mesh.colors = s._colors;
			go.AddComponent<MeshFilter>().sharedMesh = s._mesh;
			var r = go.AddComponent<MeshRenderer>();
			r.sharedMaterial = Material();
			r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			r.receiveShadows = false;
			s.Update();
		}

		private void Update()
		{
			float age = Time.time - _born;
			if (age >= _life) { Destroy(_mesh); Destroy(gameObject); return; }
			float head = Mathf.Clamp01(age / _sweep);                         // where the blade is along the arc
			float fade = age < _sweep ? 1f : 1f - (age - _sweep) / (_life - _sweep);
			for (int k = 0; k <= Segments; k++)
			{
				float f = k / (float)Segments;
				// Only the part the blade has passed shows: brightest at the blade, a tail fading behind it.
				float behind = head - f;
				float a = behind < 0f ? 0f : Mathf.Clamp01(1f - behind / 0.7f);
				a = a * a * fade;
				Color hot = Color.Lerp(_color, Color.white, Mathf.Clamp01(1f - behind * 4f) * 0.6f);
				_colors[k * 2] = new Color(hot.r, hot.g, hot.b, a * 0.25f);  // soft inner edge
				_colors[k * 2 + 1] = new Color(hot.r, hot.g, hot.b, a);      // bright outer (cutting) edge
			}
			_mesh.colors = _colors;
		}

		private static Material Material()
		{
			if (_material != null) return _material;
			Shader shader = Shader.Find("Legacy Shaders/Particles/Additive") ?? Shader.Find("Sprites/Default");
			_material = new Material(shader) { mainTexture = Texture2D.whiteTexture };
			return _material;
		}
	}
}
