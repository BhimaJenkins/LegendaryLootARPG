using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using LegendaryLoot.Data;
using UnityEngine;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace LegendaryLoot.Visuals
{
	/// <summary>
	/// Body auras (Shadow Dance's shadow smoke...). Particles are emitted straight off the character's own skinned meshes
	/// (body and worn armor), the way the game's burning and frost effects stick to models, so the aura follows every
	/// animation. Meshes the game doesn't let us read fall back to emitters on the main bones. Materials are borrowed from
	/// the game's own effects. Every look comes from auras.yml in the config folder and can be tuned live: save the file
	/// and run lla-aura to see it. lla-aura materials &lt;text&gt; lists the game's materials to borrow.
	/// </summary>
	public static class Auras
	{
		public class Layer
		{
			/// <summary>An effect prefab to borrow the material from, or part of a material's name ("smoke").</summary>
			public string Material { get; set; } = "smoke";
			/// <summary>Colors over each particle's life (hex, #RRGGBB or #RRGGBBAA); random between the first two at birth if Random is on.</summary>
			public List<string> Colors { get; set; } = new List<string> { "#1A0F24", "#0A0510" };
			public float Alpha { get; set; } = 0.7f;
			/// <summary>Particles per second for the whole body.</summary>
			public float Rate { get; set; } = 60f;
			public float Lifetime { get; set; } = 0.9f;
			public float SizeMin { get; set; } = 0.25f;
			public float SizeMax { get; set; } = 0.5f;
			/// <summary>How much a particle grows over its life (2 = twice as big when it fades).</summary>
			public float Grow { get; set; } = 1.8f;
			/// <summary>Drift upward, in m/s.</summary>
			public float Rise { get; set; } = 0.4f;
			public float Speed { get; set; } = 0.05f;
			/// <summary>Swirl: how far particles wander, and how fast the swirl changes.</summary>
			public float Noise { get; set; } = 0.5f;
			public float NoiseFrequency { get; set; } = 1.2f;
		}

		public class Aura
		{
			public List<Layer> Layers { get; set; } = new List<Layer>();
			/// <summary>Seconds over which the aura stops emitting at its end (particles already out finish their life).</summary>
			public float FadeOut { get; set; } = 0.4f;
			/// <summary>Turns the character into a flat, unlit silhouette of this color while the aura lasts (#000000 = pure black). Empty: off.</summary>
			public string Silhouette { get; set; } = "";
			/// <summary>Makes the character see-through: its own textures at this opacity (0.7 = 70%) while the aura lasts. 0: off.</summary>
			public float Ghost { get; set; } = 0f;
		}

		public class AuraFile
		{
			public Dictionary<string, Aura> Auras { get; set; } = new Dictionary<string, Aura>();
		}

		private const string FileName = "auras.yml";
		private static readonly string FilePath = Path.Combine(DataStore.Folder, FileName);
		private static Dictionary<string, Aura> _auras, _defaults;
		private static DateTime _stamp;
		private static readonly Dictionary<string, Source> MaterialCache = new Dictionary<string, Source>(StringComparer.OrdinalIgnoreCase);

		/// <summary>A borrowed look: the material, and the effect it came from (for its sprite-sheet settings).</summary>
		private sealed class Source
		{
			public Material Material;
			public ParticleSystem From;
		}

		private static readonly IDeserializer Yaml = new DeserializerBuilder()
			.WithNamingConvention(CamelCaseNamingConvention.Instance)
			.IgnoreUnmatchedProperties()
			.Build();

		/// <summary>The current auras: the built-in ones, overridden by the file (re-read when it changed).</summary>
		public static Dictionary<string, Aura> All
		{
			get
			{
				if (_defaults == null)
				{
					_defaults = Read(DataStore.ReadDefault(FileName));
					try { Directory.CreateDirectory(DataStore.Folder); DataStore.UpdateFromDefault(FileName, FilePath); }
					catch (Exception ex) { Plugin.Debug($"auras.yml: {ex.Message}"); }
				}
				try
				{
					DateTime stamp = File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue;
					if (_auras == null || stamp != _stamp)
					{
						_stamp = stamp;
						var merged = new Dictionary<string, Aura>(_defaults, StringComparer.OrdinalIgnoreCase);
						if (File.Exists(FilePath))
							foreach (KeyValuePair<string, Aura> kv in Read(File.ReadAllText(FilePath))) merged[kv.Key] = kv.Value;
						_auras = merged;
						MaterialCache.Clear();
					}
				}
				catch (Exception ex)
				{
					Plugin.Log.LogWarning($"Could not read {FileName}: {ex.Message}. Keeping the previous look.");
					if (_auras == null) _auras = new Dictionary<string, Aura>(_defaults, StringComparer.OrdinalIgnoreCase);
				}
				return _auras;
			}
		}

		private static Dictionary<string, Aura> Read(string text)
		{
			var d = new Dictionary<string, Aura>(StringComparer.OrdinalIgnoreCase);
			if (string.IsNullOrWhiteSpace(text)) return d;
			AuraFile f = Yaml.Deserialize<AuraFile>(text);
			if (f?.Auras != null)
				foreach (KeyValuePair<string, Aura> kv in f.Auras)
					if (kv.Value != null) d[kv.Key] = kv.Value;
			return d;
		}

		// ---------- playing ----------

		/// <summary>Wraps a character in an aura (by its name in auras.yml) for <paramref name="seconds"/>.</summary>
		public static GameObject Play(Character c, string name, float seconds)
		{
			if (c == null) return null;
			if (!All.TryGetValue(name, out Aura aura)
			    || ((aura.Layers == null || aura.Layers.Count == 0) && string.IsNullOrWhiteSpace(aura.Silhouette) && aura.Ghost <= 0f))
			{
				Plugin.Debug($"auras.yml has no '{name}'.");
				return null;
			}
			Stop(c, name);   // one of each aura at a time

			var root = new GameObject("LLA_Aura_" + name);
			root.transform.SetParent(c.transform, false);
			var runner = root.AddComponent<Runner>();

			// Where to emit from: every readable skinned mesh (body, armor, hair...), or the main bones of the body.
			var meshes = c.GetComponentsInChildren<SkinnedMeshRenderer>()
				.Where(r => r != null && r.enabled && r.gameObject.activeInHierarchy && r.sharedMesh != null && r.sharedMesh.isReadable)
				.Take(10).ToList();
			var bones = meshes.Count == 0 ? MainBones(c) : new List<Transform>();
			int sources = Mathf.Max(1, meshes.Count + bones.Count);

			foreach (Layer layer in aura.Layers ?? new List<Layer>())
			{
				Source src = FindMaterial(layer.Material);
				if (src?.Material == null) { Plugin.Debug($"[Aura] {name}: no material '{layer.Material}' (try lla-aura materials <text>)."); continue; }
				Plugin.Debug($"[Aura] {name}: layer '{layer.Material}' uses material {src.Material.name} ({src.Material.shader?.name}).");
				foreach (SkinnedMeshRenderer smr in meshes) runner.Systems.Add(Emitter(root.transform, smr.transform, layer, src, sources, smr));
				foreach (Transform bone in bones) runner.Systems.Add(Emitter(root.transform, bone, layer, src, sources, null));
			}
			// Only one look-changing aura at a time: a silhouette wins over a ghost.
			if (!string.IsNullOrWhiteSpace(aura.Silhouette))
			{
				foreach (Runner other in c.GetComponentsInChildren<Runner>()) if (other != runner && other.Changes) other.Restore();
				Silhouette(c, runner, aura.Silhouette);
			}
			else if (aura.Ghost > 0f && !c.GetComponentsInChildren<Runner>().Any(o => o != runner && o.Changes && o.Silhouette != null))
			{
				foreach (Runner other in c.GetComponentsInChildren<Runner>()) if (other != runner && other.Changes) other.Restore();
				Ghost(c, runner, aura.Ghost);
			}
			runner.StopAt = Time.time + seconds;
			runner.FadeOut = aura.FadeOut;
			runner.MaxLife = (aura.Layers != null && aura.Layers.Count > 0 ? aura.Layers.Max(l => l.Lifetime) : 0f) + 0.2f;
			Plugin.Debug($"[Aura] {name} on {c.m_name}: {runner.Systems.Count} emitters ({meshes.Count} meshes, {bones.Count} bones).");
			return root;
		}

		/// <summary>Ends an aura early (it fades out).</summary>
		public static void Stop(Character c, string name)
		{
			if (c == null) return;
			Transform t = c.transform.Find("LLA_Aura_" + name);
			if (t != null && t.TryGetComponent(out Runner r)) { r.StopAt = Mathf.Min(r.StopAt, Time.time); r.Restore(); }
		}

		private static ParticleSystem Emitter(Transform root, Transform at, Layer l, Source src, int sources, SkinnedMeshRenderer mesh)
		{
			var go = new GameObject("Emitter");
			go.transform.SetParent(mesh != null ? root : at, false);
			var ps = go.AddComponent<ParticleSystem>();
			ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

			ParticleSystem.MainModule main = ps.main;
			main.playOnAwake = false;
			main.loop = true;
			main.duration = 1f;
			main.startLifetime = new ParticleSystem.MinMaxCurve(l.Lifetime * 0.7f, l.Lifetime);
			main.startSize = new ParticleSystem.MinMaxCurve(l.SizeMin, l.SizeMax);
			main.startSpeed = l.Speed;
			main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
			main.simulationSpace = ParticleSystemSimulationSpace.World;   // trails behind you as you move
			main.maxParticles = 600;
			Color[] cols = Colors(l);
			main.startColor = cols.Length > 1 ? new ParticleSystem.MinMaxGradient(cols[0], cols[1]) : new ParticleSystem.MinMaxGradient(cols[0]);

			ParticleSystem.EmissionModule em = ps.emission;
			em.rateOverTime = l.Rate / sources;

			ParticleSystem.ShapeModule shape = ps.shape;
			if (mesh != null)
			{
				shape.shapeType = ParticleSystemShapeType.SkinnedMeshRenderer;
				shape.skinnedMeshRenderer = mesh;
				shape.meshShapeType = ParticleSystemMeshShapeType.Triangle;
			}
			else
			{
				shape.shapeType = ParticleSystemShapeType.Sphere;
				shape.radius = 0.12f;
			}

			// Fade in quickly, hold, fade out; the colors in between.
			ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
			col.enabled = true;
			var g = new Gradient();
			var ck = new GradientColorKey[Mathf.Clamp(cols.Length, 1, 8)];
			for (int i = 0; i < ck.Length; i++) ck[i] = new GradientColorKey(new Color(1f, 1f, 1f), ck.Length == 1 ? 0f : i / (float)(ck.Length - 1));
			g.SetKeys(ck, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(Mathf.Clamp01(l.Alpha), 0.15f),
				new GradientAlphaKey(Mathf.Clamp01(l.Alpha) * 0.6f, 0.6f), new GradientAlphaKey(0f, 1f) });
			col.color = new ParticleSystem.MinMaxGradient(g);

			ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
			size.enabled = true;
			size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, Mathf.Max(0.05f, l.Grow)));

			ParticleSystem.VelocityOverLifetimeModule vel = ps.velocityOverLifetime;
			vel.enabled = true;
			vel.space = ParticleSystemSimulationSpace.World;
			vel.x = new ParticleSystem.MinMaxCurve(0f);
			vel.y = new ParticleSystem.MinMaxCurve(l.Rise);
			vel.z = new ParticleSystem.MinMaxCurve(0f);

			if (l.Noise > 0f)
			{
				ParticleSystem.NoiseModule noise = ps.noise;
				noise.enabled = true;
				noise.strength = l.Noise;
				noise.frequency = l.NoiseFrequency;
				noise.scrollSpeed = 0.6f;
				noise.quality = ParticleSystemNoiseQuality.Medium;
			}

			// A sprite-sheet texture (several frames in one image) needs the source effect's sheet settings, or each
			// particle shows the whole sheet (or a square).
			if (src.From != null && src.From.textureSheetAnimation.enabled)
			{
				ParticleSystem.TextureSheetAnimationModule from = src.From.textureSheetAnimation, to = ps.textureSheetAnimation;
				to.enabled = true;
				to.mode = from.mode;
				to.numTilesX = from.numTilesX;
				to.numTilesY = from.numTilesY;
				to.animation = from.animation;
				to.rowMode = from.rowMode;
				to.frameOverTime = from.frameOverTime;
				to.startFrame = from.startFrame;
				to.cycleCount = from.cycleCount;
			}

			var pr = go.GetComponent<ParticleSystemRenderer>();
			pr.sharedMaterial = src.Material;
			pr.renderMode = ParticleSystemRenderMode.Billboard;
			pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			pr.receiveShadows = false;

			ps.Play();
			return ps;
		}

		private static Material _unlit;

		/// <summary>
		/// Every mesh on the character (body, armor, hair, what's in hand) shows a flat unlit color until the aura ends:
		/// no light, no shine, a pure silhouette. Re-applied every frame (the game refreshes the character's look, and
		/// gear can change mid-aura); the original materials go back when it ends.
		/// </summary>
		private static void Silhouette(Character c, Runner runner, string hex)
		{
			if (!ColorUtility.TryParseHtmlString(hex.Trim().StartsWith("#") ? hex.Trim() : "#" + hex.Trim(), out Color color)) color = Color.black;
			if (_unlit == null)
			{
				Shader sh = Shader.Find("Unlit/Color")
				            ?? Resources.FindObjectsOfTypeAll<Shader>().FirstOrDefault(x => x != null && x.name == "Unlit/Color")
				            ?? Shader.Find("Unlit/Texture");
				if (sh == null) { Plugin.Log.LogWarning("Aura silhouette: the game has no unlit shader to use, so it's off."); return; }
				_unlit = new Material(sh) { name = "LLA_Silhouette" };
			}
			runner.Silhouette = new Material(_unlit) { color = color };
			if (runner.Silhouette.HasProperty("_MainTex")) runner.Silhouette.mainTexture = Texture2D.whiteTexture;
			runner.Target = c;
			runner.Blackout();
			Plugin.Debug($"[Aura] silhouette {hex} on {runner.Swapped.Count} meshes ({runner.Silhouette.shader.name}).");
		}

		private static Shader _ghostShader;

		/// <summary>
		/// The character's own textures at the given opacity, through a see-through shader the game has (lit if it has
		/// one). Valheim's character shader can only draw solid, so this is a copy of each material.
		/// </summary>
		private static void Ghost(Character c, Runner runner, float alpha)
		{
			if (_ghostShader == null)
			{
				foreach (string n in new[] { "Legacy Shaders/Transparent/Diffuse", "Transparent/Diffuse", "Unlit/Transparent", "Sprites/Default" })
				{
					_ghostShader = Shader.Find(n) ?? Resources.FindObjectsOfTypeAll<Shader>().FirstOrDefault(x => x != null && x.name == n);
					if (_ghostShader != null) break;
				}
				if (_ghostShader == null) { Plugin.Log.LogWarning("Aura ghost: the game has no see-through shader to use, so it's off."); return; }
			}
			runner.GhostAlpha = Mathf.Clamp01(alpha);
			runner.GhostShader = _ghostShader;
			runner.Target = c;
			runner.Blackout();
			Plugin.Debug($"[Aura] ghost {alpha:0.##} on {runner.Swapped.Count} meshes ({_ghostShader.name}).");
		}

		/// <summary>The body's main bones (hips, spine, head, arms, legs), for meshes the game won't let us read.</summary>
		private static List<Transform> MainBones(Character c)
		{
			string[] keys = { "Hips", "Spine1", "Spine2", "Head", "LeftArm", "LeftForeArm", "LeftHand", "RightArm", "RightForeArm",
				"RightHand", "LeftUpLeg", "LeftLeg", "LeftFoot", "RightUpLeg", "RightLeg", "RightFoot" };
			var found = new List<Transform>();
			Transform[] all = c.GetComponentsInChildren<Transform>();
			foreach (string k in keys)
			{
				Transform t = all.FirstOrDefault(x => x.name.EndsWith(k, StringComparison.OrdinalIgnoreCase)
				                                      && !x.name.EndsWith("_end", StringComparison.OrdinalIgnoreCase));
				if (t != null && !found.Contains(t)) found.Add(t);
			}
			if (found.Count == 0) found.Add(c.transform);
			return found;
		}

		private static Color[] Colors(Layer l)
		{
			var list = new List<Color>();
			if (l.Colors != null)
				foreach (string hex in l.Colors)
					if (!string.IsNullOrWhiteSpace(hex) && ColorUtility.TryParseHtmlString(hex.Trim().StartsWith("#") ? hex.Trim() : "#" + hex.Trim(), out Color c))
						list.Add(c);
			if (list.Count == 0) list.Add(new Color(0.1f, 0.06f, 0.14f));
			return list.ToArray();
		}

		/// <summary>
		/// An effect prefab's best particle material (textured, billboard, soft glows first), or the first particle
		/// material whose name contains the text.
		/// </summary>
		private static Source FindMaterial(string key)
		{
			if (string.IsNullOrWhiteSpace(key)) key = "smoke";
			if (MaterialCache.TryGetValue(key, out Source cached) && cached?.Material != null) return cached;
			Source found = null;
			GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(key) : null;
			if (prefab != null)
			{
				string[] soft = { "glow", "flare", "spark", "soft", "orb", "light", "flash", "wisp" };
				ParticleSystemRenderer best = prefab.GetComponentsInChildren<ParticleSystemRenderer>(true)
					.Where(r => HasTexture(r.sharedMaterial)
					            && (r.renderMode == ParticleSystemRenderMode.Billboard || r.renderMode == ParticleSystemRenderMode.Stretch))
					.OrderByDescending(r => soft.Any(w => r.sharedMaterial.name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0
					                                      || r.sharedMaterial.mainTexture.name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0))
					.FirstOrDefault();
				if (best != null) found = new Source { Material = best.sharedMaterial, From = best.GetComponent<ParticleSystem>() };
			}
			if (found == null)
			{
				Material m = Resources.FindObjectsOfTypeAll<Material>()
					.Where(x => HasTexture(x) && x.name.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0)
					.OrderByDescending(x => x.shader.name.IndexOf("article", StringComparison.OrdinalIgnoreCase) >= 0)
					.FirstOrDefault();
				if (m != null) found = new Source { Material = m };
			}
			MaterialCache[key] = found;
			return found;
		}

		/// <summary>
		/// True when the material has a main texture. Asks the shader first: reading mainTexture on a shader without one
		/// (water, the sky, other mods' skin shaders) makes Unity log an error.
		/// </summary>
		private static bool HasTexture(Material m) =>
			m != null && m.shader != null && m.HasProperty("_MainTex") && m.mainTexture != null;

		/// <summary>Stops emitting at the end, then removes itself once the last particles have faded.</summary>
		private class Runner : MonoBehaviour
		{
			public readonly List<ParticleSystem> Systems = new List<ParticleSystem>();
			public readonly List<KeyValuePair<Renderer, Material[]>> Swapped = new List<KeyValuePair<Renderer, Material[]>>();
			private readonly Dictionary<Renderer, int> _index = new Dictionary<Renderer, int>();
			public Material Silhouette;
			public Shader GhostShader;
			public float GhostAlpha;
			public Character Target;
			private readonly Dictionary<Material, Material> _ghosts = new Dictionary<Material, Material>();

			/// <summary>True while this aura is changing the character's look.</summary>
			public bool Changes => Target != null && (Silhouette != null || GhostShader != null);

			/// <summary>What a mesh shows instead of one of its materials.</summary>
			private Material Swap(Material original)
			{
				if (Silhouette != null) return Silhouette;
				if (original == null) return null;
				if (_ghosts.TryGetValue(original, out Material g) && g != null) return g;
				g = new Material(GhostShader) { name = "LLA_Ghost" };
				Texture tex = original.HasProperty("_MainTex") ? original.mainTexture : null;
				if (g.HasProperty("_MainTex")) g.mainTexture = tex != null ? tex : Texture2D.whiteTexture;
				Color tint = original.HasProperty("_Color") ? original.color : Color.white;
				tint.a = GhostAlpha;
				if (g.HasProperty("_Color")) g.color = tint;
				_ghosts[original] = g;
				return g;
			}

			/// <summary>Puts the silhouette on every mesh of the character that doesn't have it (remembering its own materials).</summary>
			public void Blackout()
			{
				if (!Changes) return;
				foreach (Renderer r in Target.GetComponentsInChildren<Renderer>())
				{
					if (r == null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
					if (r.transform.IsChildOf(transform)) continue;
					// Weapon swing trails are left alone (other mods, like GooCosmetics, manage their materials).
					if (r.GetComponentInParent<MeleeWeaponTrail>() != null || r.name.IndexOf("trail", StringComparison.OrdinalIgnoreCase) >= 0) continue;
					Material[] now = r.sharedMaterials;
					if (now == null || now.Length == 0) continue;
					if (now.All(IsOurs)) continue;
					// The game makes its own copy of a material to recolor it (skin, hair): a copy of ours is still ours,
					// never something to put back. Remember only the game's real materials: the first time we see the
					// mesh, or when the game has swapped in all-new ones (gear changed).
					bool fresh = !now.Any(IsOurs);
					if (_index.TryGetValue(r, out int i)) { if (fresh) Swapped[i] = new KeyValuePair<Renderer, Material[]>(r, now); }
					else if (fresh) { _index[r] = Swapped.Count; Swapped.Add(new KeyValuePair<Renderer, Material[]>(r, now)); }
					Material[] originals = _index.TryGetValue(r, out int j) ? Swapped[j].Value : now;
					var swapped = new Material[now.Length];
					for (int k = 0; k < swapped.Length; k++) swapped[k] = Swap(k < originals.Length && !IsOurs(originals[k]) ? originals[k] : now[k]);
					r.sharedMaterials = swapped;
				}
			}

			private static bool IsOurs(Material m) => m != null && (m.name.StartsWith("LLA_Silhouette", StringComparison.Ordinal)
			                                                        || m.name.StartsWith("LLA_Ghost", StringComparison.Ordinal));

			private void LateUpdate()
			{
				if (!_stopping && Time.time < StopAt) Blackout();
			}
			public float StopAt, FadeOut, MaxLife;
			private bool _stopping;

			/// <summary>Puts the character's own materials back (also if the aura object goes away early).</summary>
			public void Restore()
			{
				foreach (KeyValuePair<Renderer, Material[]> kv in Swapped)
					if (kv.Key != null) kv.Key.sharedMaterials = kv.Value;
				Swapped.Clear();
				_index.Clear();
				Target = null;
				if (Silhouette != null) { Destroy(Silhouette); Silhouette = null; }
				foreach (Material g in _ghosts.Values) if (g != null) Destroy(g);
				_ghosts.Clear();
				GhostShader = null;
			}

			private void OnDestroy() => Restore();

			private void Update()
			{
				if (Time.time < StopAt) return;
				if (!_stopping)
				{
					_stopping = true;
					Restore();
					foreach (ParticleSystem ps in Systems)
						if (ps != null) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
					Destroy(gameObject, FadeOut + MaxLife);
				}
			}
		}

		// ---------- tuning ----------

		[HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
		private static class Patch_Command
		{
			private static void Postfix()
			{
				new Terminal.ConsoleCommand("lla-aura", "[aura] [seconds] | materials <text> - Legendary Loot: show an aura on yourself (tune it in auras.yml), or list materials to borrow", args =>
				{
					if (args.Length >= 2 && args[1].Equals("materials", StringComparison.OrdinalIgnoreCase))
					{
						string text = args.Length >= 3 ? args[2] : "";
						var mats = Resources.FindObjectsOfTypeAll<Material>()
							.Where(x => x != null && x.shader != null && x.name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
							            && x.shader.name.IndexOf("article", StringComparison.OrdinalIgnoreCase) >= 0)
							.Select(x => $"{x.name}  (texture {(HasTexture(x) ? x.mainTexture.name : "none: shows as squares")}, {x.shader.name})")
							.Distinct().OrderBy(x => x).Take(60).ToList();
						args.Context.AddString(mats.Count == 0 ? "No particle materials match." : $"{mats.Count} particle materials (use the name, or part of it, as material:):");
						foreach (string s in mats) args.Context.AddString("  " + s);
						return;
					}
					Player p = Player.m_localPlayer;
					if (p == null) { args.Context.AddString("Load into a world first."); return; }
					string name = args.Length >= 2 ? args[1] : "ShadowDance";
					float secs = args.Length >= 3 && float.TryParse(args[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f) ? f : 6f;
					if (!All.ContainsKey(name)) { args.Context.AddString($"No '{name}' in auras.yml. Auras: {string.Join(", ", All.Keys)}"); return; }
					Play(p, name, secs);
					args.Context.AddString($"{name} for {secs:0.#} s.");
				});
			}
		}
	}
}
