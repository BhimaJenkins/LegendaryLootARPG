using System;
using System.Collections.Generic;
using HarmonyLib;
using LegendaryLoot.Core;
using LegendaryLoot.Data;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// The talent tree screen: the root on the left, your class's two sides as rows to its right (side A on top). Each
	/// side is one chain running left to right: class bonus (its two minors above and below it), class bonus, major,
	/// four times. Opens anywhere with the Talent tree key (K), or the controller button while your inventory grid has
	/// focus (not crafting, not at a vendor), or from your trainer. Respec is only at the trainer.
	/// Controller: left stick / D-pad move, A spends a point, B closes. Mouse: click a node to spend a point.
	/// </summary>
	public static class TalentScreen
	{
		private static GameObject _canvas;
		private static RectTransform _panel;
		private static TextMeshProUGUI _title, _info, _sideA, _sideB;
		private static TMP_FontAsset _font;
		private static readonly Dictionary<string, NodeView> Views = new Dictionary<string, NodeView>(StringComparer.OrdinalIgnoreCase);
		private static readonly List<GameObject> Lines = new List<GameObject>();
		private static string _treeFor;
		private static string _selected;
		private static string _message;

		/// <summary>Points added on this screen but not confirmed yet (talent id: points). Closing throws them away.</summary>
		private static readonly Dictionary<string, int> Pending = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		private static bool _closeArmed; // B pressed once with unconfirmed points: the next press discards them
		private static GameObject _confirm;
		private static TextMeshProUGUI _confirmText;
		private static GameObject _classPage;       // the Class page: starting bonuses, passive, resource, abilities
		private static bool PageOpen => _classPage != null && _classPage.activeSelf;

		/// <summary>Learned points plus the pending ones.</summary>
		private static Dictionary<string, int> Plan()
		{
			Dictionary<string, int> plan = ClassSystem.Talents();
			foreach (KeyValuePair<string, int> kv in Pending)
			{
				plan.TryGetValue(kv.Key, out int r);
				plan[kv.Key] = r + kv.Value;
			}
			return plan;
		}

		private static int PendingTotal()
		{
			int sum = 0;
			foreach (int v in Pending.Values) sum += v;
			return sum;
		}
		private static float _openedAt;

		public static bool IsOpen => _canvas != null && _canvas.activeSelf;

		private class NodeView
		{
			public TalentNode Node;
			public RectTransform Rect;
			public Image Ring, Fill, Frame, Glyph;
			public TextMeshProUGUI Count;
			public int Col, Row; // grid for the controller: Col = chain step (root -1), Row 0-2 side A, 3-5 side B
		}

		// ---------- opening ----------

		public static void Open()
		{
			if (ClassSystem.Current == null || ClassSystem.Tree == null)
			{
				Player.m_localPlayer?.Message(MessageHud.MessageType.Center,
					ClassSystem.Enabled ? "Choose a class at a class trainer first." : "The class system is off.");
				return;
			}
			if (InventoryGui.IsVisible()) InventoryGui.instance.Hide();
			if (StoreGui.IsVisible()) StoreGui.instance.Hide();
			Build();
			_canvas.SetActive(true);
			_openedAt = Time.unscaledTime;
			_message = null;
			Pending.Clear();
			_closeArmed = false;
			if (_classPage != null) _classPage.SetActive(false);
			if (_selected == null || !Views.ContainsKey(_selected)) _selected = ClassSystem.Current.Id[0] + "-R";
			if (!Views.ContainsKey(_selected)) foreach (string k in Views.Keys) { _selected = k; break; }
			Refresh();
		}

		public static void Close()
		{
			if (_canvas != null) _canvas.SetActive(false);
			Pending.Clear();
			_closeArmed = false;
		}

		/// <summary>Keys: the Talent tree key anywhere; the controller button with the inventory open.</summary>
		[HarmonyPatch(typeof(Player), nameof(Player.Update))]
		private static class Patch_Keys
		{
			private static void Postfix(Player __instance)
			{
				if (__instance != Player.m_localPlayer || !ClassSystem.Enabled) return;
				try
				{
					if (IsOpen) { Tick(); return; }
					bool typing = Chat.instance != null && Chat.instance.HasFocus() || Console.IsVisible() || TextInput.IsVisible() || Menu.IsVisible();
					if (typing) return;
					if (Plugin.TalentKey.Value.IsDown() && !InventoryGui.IsVisible() && !StoreGui.IsVisible()) Open();
					else if (PadCanOpen() && ZInput.GetButtonDown(Plugin.TalentPadButton.Value)) Open();
				}
				catch (Exception e) { Plugin.Debug($"[Talents] {e}"); }
			}
		}

		/// <summary>
		/// The controller button opens the tree only while your own inventory grid has focus: the same button crafts x5 in
		/// the crafting list, sells at a vendor and takes all from a chest or grave, so those keep it. (Inventory groups: 0 container, 1 your inventory,
		/// 3 the recipe list.)
		/// </summary>
		private static bool PadCanOpen()
		{
			if (!ZInput.IsGamepadActive() || string.IsNullOrEmpty(Plugin.TalentPadButton.Value)) return false;
			if (!InventoryGui.IsVisible() || StoreGui.IsVisible() || InventoryGui.instance == null) return false;
			if (LegendaryLoot.Vendors.SellBox.IsOpen) return false; // at a vendor the button always sells
			if (InventoryGui.instance.m_currentContainer != null) return false; // a chest, cart or grave: the button takes/stacks there
			return InventoryGui.instance.m_activeGroup == 1;
		}

		/// <summary>
		/// The inventory can't open over the tree: on a controller Y is both the game's inventory button and the tree's
		/// Confirm.
		/// </summary>
		[HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.Show))]
		private static class Patch_NoInventory
		{
			private static bool Prefix() => !IsOpen;
		}

		/// <summary>
		/// The inventory's own update also clears the Y press after seeing it (its open toggle), before the tree reads
		/// it as Confirm. It has nothing to do while the tree is open, so it waits.
		/// </summary>
		[HarmonyPatch(typeof(InventoryGui), "Update")]
		private static class Patch_InventoryWaits
		{
			private static bool Prefix() => !IsOpen;
		}

		/// <summary>The hotbar (D-pad: use, hide and switch items) stays still while the tree is open.</summary>
		[HarmonyPatch(typeof(HotkeyBar), "Update")]
		private static class Patch_Hotbar
		{
			private static bool Prefix() => !IsOpen;
		}

		/// <summary>While the tree is open the player doesn't move or attack, and the mouse is free.</summary>
		[HarmonyPatch(typeof(Player), nameof(Player.TakeInput))]
		private static class Patch_TakeInput
		{
			private static void Postfix(ref bool __result)
			{
				if (IsOpen) __result = false;
			}
		}

		/// <summary>
		/// Movement is read in PlayerController.FixedUpdate, which zeroes the controls when its own TakeInput says no:
		/// so while the tree is open the stick and D-pad only move the selection.
		/// </summary>
		[HarmonyPatch(typeof(PlayerController), "TakeInput")]
		private static class Patch_ControllerInput
		{
			private static void Postfix(ref bool __result)
			{
				if (IsOpen) __result = false;
			}
		}

		/// <summary>The camera and the rest of the controls stop too.</summary>
		[HarmonyPatch(typeof(PlayerController), "InInventoryEtc")]
		private static class Patch_Controller
		{
			private static void Postfix(ref bool __result)
			{
				if (IsOpen) __result = true;
			}
		}

		[HarmonyPatch(typeof(GameCamera), "UpdateMouseCapture")]
		private static class Patch_Mouse
		{
			private static void Postfix()
			{
				if (!IsOpen) return;
				Cursor.lockState = CursorLockMode.None;
				Cursor.visible = !ZInput.IsGamepadActive();
			}
		}

		/// <summary>Escape closes the tree instead of opening the game menu.</summary>
		[HarmonyPatch(typeof(Menu), "Update")]
		private static class Patch_Menu
		{
			private static bool Prefix() => !IsOpen;
		}

		// ---------- input while open ----------

		private static void Tick()
		{
			if (Player.m_localPlayer == null || Player.m_localPlayer.IsDead() || ClassSystem.Tree == null) { Close(); return; }
			if (Time.unscaledTime - _openedAt < 0.15f) return; // the key that opened it
			bool pageKey = Input.GetKeyDown(KeyCode.Tab) || ZInput.GetButtonDown("JoyTabLeft") || ZInput.GetButtonDown("JoyLBumper");
			if (PageOpen)
			{
				// The Class page sits over the tree: Tab / LB, B or Esc go back to the tree; the talent key closes it all.
				if (Plugin.TalentKey.Value.IsDown()) { Close(); return; }
				if (pageKey || Input.GetKeyDown(KeyCode.Escape) || ZInput.GetButtonDown("JoyButtonB")) ShowClassPage(false);
				return;
			}
			if (pageKey) { ShowClassPage(true); return; }
			if (Input.GetKeyDown(KeyCode.Escape) || ZInput.GetButtonDown("JoyButtonB") || Plugin.TalentKey.Value.IsDown())
			{
				// Unconfirmed points: the first press warns, the second throws them away and closes.
				if (Pending.Count > 0 && !_closeArmed)
				{
					_closeArmed = true;
					_message = "You have unconfirmed points. Confirm them (Y / F), or press B / Esc again to discard them.";
					Refresh();
					return;
				}
				Close();
				return;
			}
			if (ZInput.GetButtonDown("JoyButtonA") || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space))
			{
				AddSelected();
				return;
			}
			if (ZInput.GetButtonDown("JoyButtonX") || Input.GetKeyDown(KeyCode.Backspace) || Input.GetKeyDown(KeyCode.Delete))
			{
				RemoveSelected();
				return;
			}
			// Y is the game's inventory button: some controller setups report it only under that name.
			if (ZInput.GetButtonDown("JoyButtonY") || ZInput.GetButtonDown("JoyInventory") || Input.GetKeyDown(KeyCode.F))
			{
				Confirm();
				return;
			}
			Vector2 dir = Vector2.zero;
			if (ZInput.GetButtonDown("JoyLStickUp") || ZInput.GetButtonDown("JoyDPadUp") || Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) dir = Vector2.up;
			else if (ZInput.GetButtonDown("JoyLStickDown") || ZInput.GetButtonDown("JoyDPadDown") || Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) dir = Vector2.down;
			else if (ZInput.GetButtonDown("JoyLStickLeft") || ZInput.GetButtonDown("JoyDPadLeft") || Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) dir = Vector2.left;
			else if (ZInput.GetButtonDown("JoyLStickRight") || ZInput.GetButtonDown("JoyDPadRight") || Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) dir = Vector2.right;
			if (dir != Vector2.zero) Move(dir);
		}

		/// <summary>
		/// Controller / arrow moves on the grid: left and right walk along a row (the chain, or a row of minors), up and
		/// down walk a column (minor, class bonus, minor, then the other side). Left from a side's first node goes to the
		/// root; from the root, right or up goes to side A, down to side B.
		/// </summary>
		private static void Move(Vector2 dir)
		{
			if (!Views.TryGetValue(_selected ?? "", out NodeView from)) return;
			NodeView best = null;
			if (from.Node.Kind == TalentKind.Root)
				best = Find(0, dir.y < 0f ? 4 : 1);
			else if (dir.x != 0f)
			{
				int step = dir.x > 0f ? 1 : -1;
				foreach (NodeView v in Views.Values)
					if (v.Row == from.Row && v.Node.Kind != TalentKind.Root && (v.Col - from.Col) * step > 0
					    && (best == null || Mathf.Abs(v.Col - from.Col) < Mathf.Abs(best.Col - from.Col))) best = v;
				if (best == null && step < 0 && (from.Row == 1 || from.Row == 4)) best = RootView();
			}
			else
			{
				int step = dir.y > 0f ? -1 : 1; // up is a lower row number
				foreach (NodeView v in Views.Values)
					if (v.Col == from.Col && v.Node.Kind != TalentKind.Root && (v.Row - from.Row) * step > 0
					    && (best == null || Mathf.Abs(v.Row - from.Row) < Mathf.Abs(best.Row - from.Row))) best = v;
			}
			if (best == null) return;
			_selected = best.Node.Id;
			_message = null;
			Refresh();
		}

		private static NodeView Find(int col, int row)
		{
			foreach (NodeView v in Views.Values) if (v.Col == col && v.Row == row && v.Node.Kind != TalentKind.Root) return v;
			return null;
		}

		private static NodeView RootView()
		{
			foreach (NodeView v in Views.Values) if (v.Node.Kind == TalentKind.Root) return v;
			return null;
		}

		/// <summary>Adds a point to the selected talent (not learned until Confirm).</summary>
		private static void AddSelected()
		{
			if (_selected == null) return;
			_closeArmed = false;
			if (ClassSystem.CanAdd(Plan(), _selected, out string why))
			{
				Pending.TryGetValue(_selected, out int r);
				Pending[_selected] = r + 1;
				_message = null;
			}
			else _message = why;
			Refresh();
		}

		/// <summary>Takes back one unconfirmed point from the selected talent, if nothing else added needs it.</summary>
		private static void RemoveSelected()
		{
			if (_selected == null) return;
			_closeArmed = false;
			if (!Pending.TryGetValue(_selected, out int r) || r <= 0)
			{
				_message = ClassSystem.Rank(_selected) > 0
					? "Learned points can only be taken back with a reset at your trainer."
					: "No unconfirmed points here.";
				Refresh();
				return;
			}
			var test = new Dictionary<string, int>(Pending, StringComparer.OrdinalIgnoreCase);
			if (r <= 1) test.Remove(_selected); else test[_selected] = r - 1;
			if (!ClassSystem.TryPlan(test, out _, out string why))
			{
				_message = "Other points you added need this one. " + why;
				Refresh();
				return;
			}
			Pending.Clear();
			foreach (KeyValuePair<string, int> kv in test) Pending[kv.Key] = kv.Value;
			_message = null;
			Refresh();
		}

		/// <summary>Learns every unconfirmed point.</summary>
		private static void Confirm()
		{
			_closeArmed = false;
			if (Pending.Count == 0) { _message = "Add some points first (A / click), then confirm them."; Refresh(); return; }
			if (ClassSystem.Commit(Pending, out string why))
			{
				Pending.Clear();
				_message = null;
				Player.m_localPlayer?.m_skillLevelupEffects?.Create(Player.m_localPlayer.transform.position, Quaternion.identity);
			}
			else _message = why;
			Refresh();
		}

		// ---------- building ----------

		private static readonly Color Bg = new Color(0.06f, 0.05f, 0.04f, 0.94f);
		// Not yet learned: greys (darker when it can't be learned yet).
		private static readonly Color LockedRing = new Color(0.24f, 0.23f, 0.22f), LockedFill = new Color(0.10f, 0.10f, 0.095f), LockedGlyph = new Color(0.31f, 0.3f, 0.29f);
		private static readonly Color OpenRing = new Color(0.47f, 0.455f, 0.43f), OpenFill = new Color(0.135f, 0.125f, 0.12f), OpenGlyph = new Color(0.59f, 0.57f, 0.55f);
		private static readonly Color LineOff = new Color(0.3f, 0.28f, 0.25f, 0.8f);

		/// <summary>Each class's colors once learned: dark (fill), mid (ring, lines, minors), light (icon).</summary>
		internal struct Palette { public Color Dark, Mid, Light; }

		internal static Palette PaletteFor(string classId)
		{
			switch ((classId ?? "").ToLowerInvariant())
			{
				case "warrior": return new Palette { Dark = Rgb(40, 20, 6), Mid = Rgb(225, 120, 35), Light = Rgb(250, 225, 195) };
				case "mage": return new Palette { Dark = Rgb(10, 20, 42), Mid = Rgb(70, 140, 230), Light = Rgb(205, 225, 250) };
				case "rogue": return new Palette { Dark = Rgb(40, 8, 10), Mid = Rgb(205, 50, 50), Light = Rgb(250, 205, 205) };
				default: return new Palette { Dark = Rgb(14, 32, 18), Mid = Rgb(70, 170, 90), Light = Rgb(205, 240, 205) }; // Hunter
			}
		}

		private static Color Rgb(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);

		// ---------- shapes and icons ----------

		private static Sprite _circle, _diamond;
		private static readonly Dictionary<string, Sprite> Icons = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

		/// <summary>A smooth white disc or diamond, drawn once (no image files needed).</summary>
		internal static Sprite Shape(bool diamond)
		{
			if (diamond ? _diamond != null : _circle != null) return diamond ? _diamond : _circle;
			const int n = 128;
			var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
			float c = (n - 1) / 2f;
			for (int y = 0; y < n; y++)
			for (int x = 0; x < n; x++)
			{
				// Distance outside the edge in pixels (negative inside), for a one-pixel soft edge.
				float d = diamond ? (Mathf.Abs(x - c) + Mathf.Abs(y - c) - c) / 1.414f : Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) - c;
				float shade = Worn(x, y, n, diamond ? 71.3f : 13.7f);
				tex.SetPixel(x, y, new Color(shade, shade, shade, Mathf.Clamp01(0.5f - d)));
			}
			tex.Apply();
			Sprite sp = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
			if (diamond) _diamond = sp; else _circle = sp;
			return sp;
		}

		/// <summary>
		/// Weathered look (0.45 .. 1, multiplied into a white image that the state color then tints): lit from the top
		/// left, mottled like old painted metal or stone, with a few worn pits. seed varies the pattern per image.
		/// </summary>
		internal static float Worn(int x, int y, int size, float seed)
		{
			float u = x / (float)size, v = y / (float)size; // v = 0 at the bottom (texture rows go up)
			float light = Mathf.Lerp(0.72f, 1f, Mathf.Clamp01((1f - u) * 0.45f + v * 0.75f));
			float fbm = 0f, amp = 0.5f, f = 3f;
			for (int o = 0; o < 4; o++) { fbm += amp * Mathf.PerlinNoise(seed + u * f, seed * 1.7f + v * f); amp *= 0.5f; f *= 2.1f; }
			fbm /= 0.9375f;
			float mottle = Mathf.Lerp(0.74f, 1.04f, fbm);
			float pit = Mathf.PerlinNoise(seed * 3.1f + u * 22f, seed + v * 22f);
			if (pit > 0.72f) mottle *= Mathf.Lerp(1f, 0.62f, Mathf.Clamp01((pit - 0.72f) / 0.08f));
			return Mathf.Clamp(light * mottle, 0.45f, 1f);
		}

		/// <summary>A weathered copy of an icon: the same mottling and light, and a few chipped spots in its edges.</summary>
		internal static Sprite Weather(Sprite src, string key)
		{
			if (src == null) return null;
			try
			{
				Texture2D t = src.texture;
				int w = t.width, h = t.height;
				var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
				Color[] px = t.GetPixels();
				float seed = 5f + (key.GetHashCode() & 0xFF) * 0.37f;
				for (int y = 0; y < h; y++)
				for (int x = 0; x < w; x++)
				{
					int i = y * w + x;
					Color c = px[i];
					float shade = Worn(x, y, Mathf.Max(w, h), seed);
					float chip = Mathf.PerlinNoise(seed * 2.3f + x * 0.11f, seed + y * 0.11f);
					float a = chip > 0.78f ? c.a * 0.35f : c.a;
					px[i] = new Color(c.r * shade, c.g * shade, c.b * shade, a);
				}
				tex.SetPixels(px);
				tex.Apply();
				return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
			}
			catch (Exception e)
			{
				Plugin.Debug($"[Talents] couldn't weather {key}: {e.Message}");
				return src; // not readable: use it as it is
			}
		}

		/// <summary>
		/// A class ability's own icon: textures/talents/W-B-ability.png for the Warrior's side B ability (Unbroken),
		/// H-A-ability.png for Hawkeye, and so on. Null if there's no such file (the side's icon is used instead).
		/// </summary>
		internal static Sprite AbilityIconFor(string prefix, int side)
		{
			if (string.IsNullOrEmpty(prefix)) return null;
			string key = $"{prefix}-{(side == 1 ? 'B' : 'A')}-ability";
			if (!Icons.TryGetValue(key, out Sprite sp))
			{
				sp = Weather(LegendaryLoot.Weathering.LoadOverride(System.IO.Path.Combine("talents", key + ".png"), 0, quiet: true), key);
				Icons[key] = sp;
			}
			return sp;
		}

		/// <summary>
		/// A node's icon from the mod's textures/talents folder: H-R.png for the root, H-A.png / H-B.png for a side's
		/// class bonuses, H-AM1.png for a major. White on transparent; tinted by state. Missing file: no icon.
		/// </summary>
		internal static Sprite IconFor(TalentNode n)
		{
			if (n.Id == "H-LW")   // Lone Wolf: its own icon, else the Hunter's crest
			{
				if (!Icons.TryGetValue(n.Id, out Sprite lw))
				{
					lw = Weather(LegendaryLoot.Weathering.LoadOverride(System.IO.Path.Combine("talents", n.Id + ".png"), 0, quiet: true), n.Id);
					Icons[n.Id] = lw;
				}
				if (lw != null) return lw;
			}
			string key = n.Kind == TalentKind.Root ? n.Prefix + "-R"
				: n.Kind == TalentKind.ClassBonus ? $"{n.Prefix}-{(n.Side == 1 ? 'B' : 'A')}"
				: n.Kind == TalentKind.Major ? n.Id : null;
			if (key == null) return null;
			if (!Icons.TryGetValue(key, out Sprite sp))
			{
				sp = Weather(LegendaryLoot.Weathering.LoadOverride(System.IO.Path.Combine("talents", key + ".png"), 0, quiet: true), key);
				Icons[key] = sp;
			}
			return sp;
		}

		// Layout (reference 1920x1080). The root on the left between the two sides; each side a row of 12 chain steps
		// (class a, class b, major per segment) with each class bonus's minors straight above and below it.
		private const float RootX = -785f, RootY = 60f, ChainX = -660f, Step = 121f, SegGap = 20f,
			SideAY = 250f, SideBY = -130f, MinorY = 62f;

		private static int ColOf(TalentNode n) => n.Kind == TalentKind.Root ? -1
			: n.Kind == TalentKind.Major ? 3 * (n.Segment - 1) + 2 : 3 * (n.Segment - 1) + n.Pair;

		private static int RowOf(TalentNode n)
		{
			if (n.Kind == TalentKind.Root) return -1;
			int mid = n.Side == 1 ? 4 : 1;
			return n.Kind == TalentKind.Minor ? mid + (n.Slot == 1 ? -1 : 1) : mid;
		}

		private static Vector2 PosOf(TalentNode n)
		{
			if (n.Kind == TalentKind.Root) return new Vector2(RootX, RootY);
			float x = ChainX + ColOf(n) * Step + (n.Segment - 1) * SegGap;
			float y = n.Side == 1 ? SideBY : SideAY;
			if (n.Kind == TalentKind.Minor) y += n.Slot == 1 ? MinorY : -MinorY;
			return new Vector2(x, y);
		}

		private static void Build()
		{
			string want = ClassSystem.Current.Id + "|" + DataStore.Talents.GetHashCode();
			if (_canvas != null && _treeFor == want) return;
			if (_canvas != null) UnityEngine.Object.Destroy(_canvas);
			Views.Clear();
			Lines.Clear();
			_treeFor = want;
			TalentTree tree = ClassSystem.Tree;

			_canvas = new GameObject("LLA_TalentTree", typeof(RectTransform));
			UnityEngine.Object.DontDestroyOnLoad(_canvas);
			var canvas = _canvas.AddComponent<Canvas>();
			canvas.renderMode = RenderMode.ScreenSpaceOverlay;
			canvas.sortingOrder = 500;
			var scaler = _canvas.AddComponent<CanvasScaler>();
			scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
			scaler.referenceResolution = new Vector2(1920f, 1080f);
			scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // the whole 1920x1080 layout fits on 16:10 screens too
			_canvas.AddComponent<GraphicRaycaster>();
			if (_font == null && Hud.instance != null)
				_font = Hud.instance.m_rootObject.GetComponentInChildren<TMP_Text>(true)?.font;

			_panel = NewRect("Panel", _canvas.transform, new Vector2(1840f, 1010f), Vector2.zero);
			_panel.gameObject.AddComponent<Image>().color = Bg;
			// The Unique item tooltip's look: the rock wash and inner glow in Unique gold behind everything...
			Color gold = Tiers.GetColor(Tier.Unique);
			var wash = Layer("Wash", 3f);
			wash.sprite = Weathering.TooltipWash();
			wash.color = new Color(gold.r * 0.32f, gold.g * 0.32f, gold.b * 0.32f, 1f);
			var glow = Layer("Glow", 0f);
			glow.sprite = Weathering.InnerGlow();
			glow.type = Image.Type.Sliced;
			glow.pixelsPerUnitMultiplier = 0.6f;
			glow.color = new Color(gold.r, gold.g, gold.b, 0.8f);

			_title = Text("Title", _panel, new Vector2(1400f, 40f), new Vector2(0f, 425f), 30f, TextAlignmentOptions.Center, FontRole.Title);
			_info = Text("Info", _panel, new Vector2(1500f, 180f), new Vector2(0f, -330f), 22f, TextAlignmentOptions.Top);
			_info.enableWordWrapping = true;
			var hint = Text("Hint", _panel, new Vector2(1500f, 24f), new Vector2(0f, -440f), 14f, TextAlignmentOptions.Center);
			hint.color = new Color(0.6f, 0.58f, 0.55f);
			hint.text = "Left stick / arrows: move     A / Enter / click: add a point     X / Backspace / right-click: remove     Y / F: confirm     LB / Tab: class info     B / Esc / K: close";

			// The Class info button, top left: opens the Class page.
			RectTransform ib = NewRect("ClassInfo", _panel, new Vector2(230f, 42f), new Vector2(-770f, 425f));
			var iimg = ib.gameObject.AddComponent<Image>();
			iimg.sprite = UniqueStyle.Frame();
			iimg.type = Image.Type.Sliced;
			iimg.pixelsPerUnitMultiplier = 2.2f;
			iimg.color = new Color(1f, 0.9f, 0.6f, 1f);
			var ifill = NewRect("Fill", ib, new Vector2(216f, 28f), Vector2.zero).gameObject.AddComponent<Image>();
			ifill.color = new Color(0.12f, 0.1f, 0.07f, 0.95f);
			ifill.raycastTarget = false;
			var ilabel = Text("Label", ib, new Vector2(220f, 36f), Vector2.zero, 17f, TextAlignmentOptions.Center, FontRole.Heading);
			ilabel.text = "Class info  <size=75%><color=#C8C0B0>(LB / Tab)</color></size>";
			var itrig = ib.gameObject.AddComponent<EventTrigger>();
			var iclick = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
			iclick.callback.AddListener(_ => ShowClassPage(!PageOpen));
			itrig.triggers.Add(iclick);

			// The Confirm button, bottom right: shows while there are unconfirmed points.
			RectTransform cr = NewRect("Confirm", _panel, new Vector2(210f, 46f), new Vector2(775f, -432f));
			_confirm = cr.gameObject;
			var cimg = _confirm.AddComponent<Image>();
			cimg.sprite = UniqueStyle.Frame();
			cimg.type = Image.Type.Sliced;
			cimg.pixelsPerUnitMultiplier = 2.2f;
			cimg.color = new Color(1f, 0.9f, 0.6f, 1f);
			var cfill = NewRect("Fill", cr, new Vector2(196f, 32f), Vector2.zero).gameObject.AddComponent<Image>();
			cfill.color = new Color(0.12f, 0.1f, 0.07f, 0.95f);
			cfill.raycastTarget = false;
			_confirmText = Text("Label", cr, new Vector2(200f, 40f), Vector2.zero, 18f, TextAlignmentOptions.Center, FontRole.Heading);
			_confirmText.raycastTarget = false;
			var ctrig = _confirm.AddComponent<EventTrigger>();
			var cclick = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
			cclick.callback.AddListener(_ => Confirm());
			ctrig.triggers.Add(cclick);
			_confirm.SetActive(false);

			// Lines first so the nodes draw over them.
			foreach (TalentNode n in tree.Nodes)
				foreach (string parent in Parents(n))
				{
					TalentNode p = tree.Get(parent);
					if (p != null) Lines.Add(Line(PosOf(p), PosOf(n), n.Id));
				}
			// Side names over their columns, drawn over the root's lines.
			_sideA = Text("SideA", _panel, new Vector2(600f, 30f), new Vector2(ChainX - 30f + 300f, SideAY + MinorY + 42f), 21f, TextAlignmentOptions.Left, FontRole.Heading);
			_sideB = Text("SideB", _panel, new Vector2(600f, 30f), new Vector2(ChainX - 30f + 300f, SideBY + MinorY + 42f), 21f, TextAlignmentOptions.Left, FontRole.Heading);
			foreach (TalentNode n in tree.Nodes) Views[n.Id] = NodeFor(n);

			// ...and the ornate gold frame with its crests on top, a little outside the panel.
			var frame = Layer("Frame", -4f);
			frame.sprite = UniqueStyle.Frame();
			frame.type = Image.Type.Sliced;
			frame.pixelsPerUnitMultiplier = 1.6f; // a slim band: the tooltip frame drawn at about 60% of its thickness
			UniqueStyle.SetCrests(frame, true);
			foreach (Transform crest in frame.transform) crest.localScale = new Vector3(1.15f, 1.15f, 1f);
		}

		/// <summary>
		/// The Class page, drawn over the tree like a game's class screen: the class portrait on the left
		/// (textures/classes/&lt;Class&gt;.png, a framed placeholder until there is one), and on the right the starting
		/// bonuses, the class passive, the resource with its bar, and the two abilities as cards (yours lit up).
		/// Rebuilt each time it opens, so it's always current.
		/// </summary>
		private static void ShowClassPage(bool show)
		{
			if (_panel == null) return;
			if (_classPage != null) UnityEngine.Object.Destroy(_classPage);
			_classPage = null;
			if (!show || ClassSystem.Current == null) return;
			try { BuildClassPage(ClassSystem.Current); }
			catch (Exception e) { Plugin.Debug($"[Talents] class page: {e}"); }
		}

		private static readonly Dictionary<string, Sprite> Portraits = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

		private static Sprite PortraitFor(string classId)
		{
			if (!Portraits.TryGetValue(classId, out Sprite sp))
			{
				sp = LegendaryLoot.Weathering.LoadOverride(System.IO.Path.Combine("classes", classId + ".png"), 0, quiet: true);
				Portraits[classId] = sp;
			}
			return sp;
		}

		private const string PageGold = "#FFD040", PageMuted = "#A8A8A8", PageHead = "#FFB21E";

		private static void BuildClassPage(ClassDef c)
		{
			Palette pal = PaletteFor(c.Id);
			Color gold = Tiers.GetColor(Tier.Unique);
			TalentTree tree = ClassSystem.Tree;
			ClassSystem.Progress pr = ClassSystem.Mine;

			RectTransform page = NewRect("ClassPage", _panel, new Vector2(1600f, 800f), new Vector2(0f, 10f));
			_classPage = page.gameObject;
			var bg = _classPage.AddComponent<Image>();
			bg.color = new Color(0.045f, 0.04f, 0.03f, 0.98f);
			bg.raycastTarget = true; // clicks don't reach the nodes underneath
			var wash = NewRect("Wash", page, new Vector2(1600f, 800f), Vector2.zero).gameObject.AddComponent<Image>();
			wash.sprite = LegendaryLoot.Weathering.TooltipWash();
			wash.color = new Color(pal.Dark.r * 0.6f, pal.Dark.g * 0.6f, pal.Dark.b * 0.6f, 0.9f);
			wash.raycastTarget = false;
			Frame(page, new Vector2(1600f, 800f), Vector2.zero, 2.4f, new Color(1f, 0.9f, 0.6f, 0.8f));

			// ---- left: the portrait, the name, the tagline ----
			var portraitPos = new Vector2(-545f, 50f);
			var portraitSize = new Vector2(450f, 600f);
			RectTransform pbox = NewRect("Portrait", page, portraitSize, portraitPos);
			var pfill = pbox.gameObject.AddComponent<Image>();
			pfill.raycastTarget = false;
			Sprite art = PortraitFor(c.Id);
			if (art != null)
			{
				pfill.color = Color.black;
				var img = NewRect("Art", pbox, portraitSize, Vector2.zero).gameObject.AddComponent<Image>();
				img.sprite = art;
				img.preserveAspect = true;
				img.raycastTarget = false;
			}
			else
			{
				// Placeholder: the class colors, its crest and a note.
				pfill.color = Color.Lerp(pal.Dark, Color.black, 0.35f);
				var crest = NewRect("Crest", pbox, new Vector2(200f, 200f), new Vector2(0f, 40f)).gameObject.AddComponent<Image>();
				TalentNode crestNode = ClassInfo.Root(c);
				crest.sprite = crestNode != null ? IconFor(crestNode) : null;
				crest.preserveAspect = true;
				crest.color = new Color(pal.Light.r, pal.Light.g, pal.Light.b, crest.sprite != null ? 0.55f : 0f);
				crest.raycastTarget = false;
				var note = Text("Note", pbox, new Vector2(400f, 60f), new Vector2(0f, -120f), 16f, TextAlignmentOptions.Center, FontRole.Description);
				note.text = $"<color={PageMuted}>Class art goes here\n<size=80%>textures/classes/{c.Id}.png (3:4)</size></color>";
			}
			// A dark vignette so any picture fades into the page, then the gold frame.
			var vig = NewRect("Vignette", pbox, portraitSize, Vector2.zero).gameObject.AddComponent<Image>();
			vig.sprite = LegendaryLoot.Weathering.InnerGlow();
			vig.type = Image.Type.Sliced;
			vig.pixelsPerUnitMultiplier = 0.35f;
			vig.color = new Color(0f, 0f, 0f, 0.85f);
			vig.raycastTarget = false;
			Frame(pbox, portraitSize + new Vector2(14f, 14f), Vector2.zero, 1.8f, new Color(gold.r, gold.g, gold.b, 1f));

			var name = Text("Name", page, new Vector2(470f, 50f), new Vector2(-545f, -285f), 40f, TextAlignmentOptions.Center, FontRole.Title);
			name.text = $"<color={PageHead}>{c.Name}</color>";
			var tag = Text("Tagline", page, new Vector2(470f, 60f), new Vector2(-545f, -330f), 17f, TextAlignmentOptions.Top, FontRole.Description);
			tag.enableWordWrapping = true;
			tag.text = $"<color=#D8D0C0><i>{c.Description}</i></color>";

			// ---- right: level and specialization ----
			const float RX = 255f, RW = 1010f;
			var head = Text("Head", page, new Vector2(RW, 32f), new Vector2(RX, 352f), 20f, TextAlignmentOptions.Left, FontRole.Heading);
			head.text = $"Level <color={PageGold}>{pr?.Level ?? 1}</color>     Specialization: <color={PageGold}>{ClassInfo.Specialization(c)}</color>";

			// Starting bonuses.
			RectTransform b1 = Box(page, new Vector2(RW, 92f), new Vector2(RX, 283f));
			BoxTitle(b1, RW, 92f, "Starting bonuses", $"always on while you're a {c.Name}");
			var bon = Text("Body", b1, new Vector2(RW - 40f, 40f), new Vector2(0f, -14f), 18f, TextAlignmentOptions.Left, FontRole.Description);
			bon.text = TrainerShop.Bonuses(c).Replace("\n", $"   <color={PageMuted}>|</color>   ");

			// The class passive (the tree's root), with its crest.
			TalentNode root = ClassInfo.Root(c);
			RectTransform b2 = Box(page, new Vector2(RW, 112f), new Vector2(RX, 170f));
			var rootIcon = NewRect("Icon", b2, new Vector2(78f, 78f), new Vector2(-RW / 2f + 56f, -4f)).gameObject.AddComponent<Image>();
			rootIcon.sprite = root != null ? IconFor(root) : null;
			rootIcon.preserveAspect = true;
			rootIcon.color = rootIcon.sprite != null ? pal.Light : Color.clear;
			rootIcon.raycastTarget = false;
			var rt = Text("Title", b2, new Vector2(RW - 150f, 28f), new Vector2(55f, 34f), 20f, TextAlignmentOptions.Left, FontRole.Heading);
			rt.text = $"<color={PageHead}>Class passive:</color> {(root != null ? root.Title : "-")}";
			var rtext = Text("Body", b2, new Vector2(RW - 150f, 60f), new Vector2(55f, -16f), 17f, TextAlignmentOptions.TopLeft, FontRole.Description);
			rtext.enableWordWrapping = true;
			rtext.text = root != null ? root.Text(1) : "";

			// The resource: its bar (your current value) and how it fills.
			ResourceDef res = c.Resource;
			RectTransform b3 = Box(page, new Vector2(RW, 132f), new Vector2(RX, 39f));
			if (res != null && !string.IsNullOrEmpty(res.Name))
			{
				string key = ZInput.IsGamepadActive() ? "RT" : (Plugin.ClassAbilityKey != null ? Plugin.ClassAbilityKey.Value.MainKey.ToString() : "Z");
				bool combo = c.Id == "Rogue";
				BoxTitle(b3, RW, 132f, res.Name, combo ? $"class resource, up to {ClassAbility.ComboMax}: with at least one, {key} spends them on your ability"
					: $"class resource, 0 to 100: when it's full, {key} uses your ability");
				bool mine = ClassAbility.ResourceName == res.Name;
				float frac = mine ? Mathf.Clamp01(ClassAbility.Value / ClassAbility.Max) : 0f;
				RectTransform barBg = NewRect("Bar", b3, new Vector2(300f, 14f), new Vector2(RW / 2f - 175f, 43f));
				barBg.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.7f);
				RectTransform barFill = NewRect("Fill", barBg, Vector2.zero, Vector2.zero);
				barFill.anchorMin = Vector2.zero;
				barFill.anchorMax = new Vector2(frac, 1f);
				barFill.offsetMin = barFill.offsetMax = Vector2.zero;
				barFill.gameObject.AddComponent<Image>().color = pal.Mid;
				var barText = Text("Value", barBg, new Vector2(300f, 20f), new Vector2(0f, -18f), 13f, TextAlignmentOptions.Center, FontRole.Value);
				barText.text = mine ? $"{ClassAbility.Value:0} / {ClassAbility.Max:0}" : "";
				var fills = Text("Body", b3, new Vector2(RW - 40f, 80f), new Vector2(0f, -20f), 17f, TextAlignmentOptions.TopLeft, FontRole.Description);
				fills.enableWordWrapping = true;
				fills.text = $"<color={PageGold}>Fills from</color> {Lower(res.Fills)}\n<color={PageGold}>Empties:</color> {Lower(res.Empties)}";
			}

			// The two abilities, as cards side by side: yours lit up, the other dimmed.
			int yours = ClassInfo.SpecSide(c);
			float cw = (RW - 20f) / 2f, ch = 262f;
			if (c.Abilities != null)
				foreach (AbilityDef a in c.Abilities)
				{
					float x = RX + (a.Side == 0 ? -1f : 1f) * (cw / 2f + 10f);
					bool lit = yours == a.Side;
					bool dim = yours >= 0 && !lit;
					RectTransform card = Box(page, new Vector2(cw, ch), new Vector2(x, -170f), lit ? pal.Light : (Color?)null);
					if (lit)
					{
						var glow = NewRect("Glow", card, new Vector2(cw, ch), Vector2.zero).gameObject.AddComponent<Image>();
						glow.sprite = LegendaryLoot.Weathering.InnerGlow();
						glow.type = Image.Type.Sliced;
						glow.pixelsPerUnitMultiplier = 0.6f;
						glow.color = new Color(pal.Light.r, pal.Light.g, pal.Light.b, 0.6f);
						glow.raycastTarget = false;
					}
					string sideName = tree != null ? tree.SideName(a.Side) : "";
					TalentNode sideNode = null;
					if (tree != null)
						foreach (TalentNode n in tree.Nodes)
							if (n.Kind == TalentKind.ClassBonus && n.Side == a.Side) { sideNode = n; break; }
					var icon = NewRect("Icon", card, new Vector2(70f, 70f), new Vector2(-cw / 2f + 55f, ch / 2f - 55f)).gameObject.AddComponent<Image>();
					icon.sprite = sideNode != null ? (AbilityIconFor(sideNode.Prefix, a.Side) ?? IconFor(sideNode)) : null;
					icon.preserveAspect = true;
					icon.color = icon.sprite == null ? Color.clear : lit ? pal.Light : new Color(0.75f, 0.72f, 0.68f);
					icon.raycastTarget = false;
					var an = Text("Name", card, new Vector2(cw - 130f, 32f), new Vector2(45f, ch / 2f - 40f), 24f, TextAlignmentOptions.Left, FontRole.Title);
					an.text = $"<color={PageHead}>{a.Name}</color>";
					var asd = Text("Side", card, new Vector2(cw - 130f, 24f), new Vector2(45f, ch / 2f - 70f), 15f, TextAlignmentOptions.Left, FontRole.Heading);
					asd.text = $"<color={PageMuted}>{sideName} ability</color>" +
					           (lit ? $"   <color={PageGold}>Yours</color>" : "") +
					           (!a.Built ? "   <color=#808080>Coming in a later build</color>" : "");
					var at = Text("Body", card, new Vector2(cw - 40f, ch - 120f), new Vector2(0f, -45f), 17f, TextAlignmentOptions.TopLeft, FontRole.Description);
					at.enableWordWrapping = true;
					at.text = a.Text;
					if (dim) card.gameObject.AddComponent<CanvasGroup>().alpha = 0.55f;
				}

			var rule = Text("Rule", page, new Vector2(RW, 40f), new Vector2(RX, -325f), 14f, TextAlignmentOptions.Top, FontRole.Description);
			rule.enableWordWrapping = true;
			rule.text = $"<color={PageMuted}>You get the ability of the side whose first major talent you take. With both, the side you've spent more points on" +
			            $" (a tie goes to {(tree != null ? tree.SideName(0) : "side A")}).</color>";
			var back = Text("Back", page, new Vector2(1500f, 24f), new Vector2(0f, -378f), 14f, TextAlignmentOptions.Center);
			back.color = new Color(0.6f, 0.58f, 0.55f);
			back.text = "LB / Tab / B / Esc / click: back to the talents";

			var trig = _classPage.AddComponent<EventTrigger>();
			var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
			click.callback.AddListener(_ => ShowClassPage(false));
			trig.triggers.Add(click);
			_classPage.transform.SetAsLastSibling();
		}

		private static string Lower(string s) => string.IsNullOrEmpty(s) ? "" : char.ToLowerInvariant(s[0]) + s.Substring(1);

		/// <summary>A thin gold frame (the Unique frame, sliced) around a rect.</summary>
		private static void Frame(RectTransform parent, Vector2 size, Vector2 pos, float thinness, Color color)
		{
			var f = NewRect("Frame", parent, size, pos).gameObject.AddComponent<Image>();
			f.sprite = UniqueStyle.Frame();
			f.type = Image.Type.Sliced;
			f.pixelsPerUnitMultiplier = thinness;
			f.color = color;
			f.raycastTarget = false;
		}

		/// <summary>A dark box with a thin frame (gold, or the given color).</summary>
		private static RectTransform Box(RectTransform parent, Vector2 size, Vector2 pos, Color? edge = null)
		{
			RectTransform r = NewRect("Box", parent, size, pos);
			var fill = r.gameObject.AddComponent<Image>();
			fill.color = new Color(0.08f, 0.07f, 0.055f, 0.92f);
			fill.raycastTarget = false;
			Color e = edge ?? new Color(1f, 0.85f, 0.5f, 0.45f);
			Frame(r, size, Vector2.zero, 3.2f, e);
			return r;
		}

		private static void BoxTitle(RectTransform box, float w, float h, string title, string note)
		{
			var t = Text("Title", box, new Vector2(w - 40f, 28f), new Vector2(0f, h / 2f - 22f), 20f, TextAlignmentOptions.Left, FontRole.Heading);
			t.text = $"<color={PageHead}>{title}</color>" + (string.IsNullOrEmpty(note) ? "" : $"   <size=75%><color={PageMuted}>{note}</color></size>");
		}

		/// <summary>A full-panel image layer (inset from the edge; negative grows past it).</summary>
		private static Image Layer(string name, float inset)
		{
			var go = new GameObject(name, typeof(RectTransform));
			go.transform.SetParent(_panel, false);
			var rt = (RectTransform)go.transform;
			rt.anchorMin = Vector2.zero;
			rt.anchorMax = Vector2.one;
			rt.offsetMin = new Vector2(inset, inset);
			rt.offsetMax = new Vector2(-inset, -inset);
			var img = go.AddComponent<Image>();
			img.raycastTarget = false;
			return img;
		}

		private static IEnumerable<string> Parents(TalentNode n)
		{
			// The chain: root -> class a -> class b -> major -> next class a ...; minors hang from their class bonus.
			if (n.Kind == TalentKind.Root) yield break;
			yield return ClassSystem.ChainParent(n) ?? n.Prefix + "-R";
		}

		private static NodeView NodeFor(TalentNode n)
		{
			// Minors: small circles. Class bonuses: diamonds with their side's icon. Root and majors: circles with icons.
			float size = n.Kind == TalentKind.Major ? 58f : n.Kind == TalentKind.Root ? 70f : n.Kind == TalentKind.ClassBonus ? 50f : 22f;
			bool diamond = n.Kind == TalentKind.ClassBonus;
			Sprite shape = Shape(diamond);
			RectTransform frame = NewRect("Node_" + n.Id, _panel, new Vector2(size + 12f, size + 12f), PosOf(n));
			var frameImg = frame.gameObject.AddComponent<Image>();
			frameImg.sprite = shape;
			frameImg.color = new Color(0f, 0f, 0f, 0f);
			var ring = NewRect("Ring", frame, new Vector2(size, size), Vector2.zero).gameObject.AddComponent<Image>();
			ring.sprite = shape;
			ring.raycastTarget = false;
			float border = n.Kind == TalentKind.Minor ? 3f : diamond ? 6f : 4f;
			var fill = NewRect("Fill", frame, new Vector2(size - 2f * border, size - 2f * border), Vector2.zero).gameObject.AddComponent<Image>();
			fill.sprite = shape;
			fill.raycastTarget = false;
			Image glyph = null;
			Sprite icon = IconFor(n);
			if (icon != null)
			{
				float g = size * (diamond ? 0.6f : 0.62f);
				glyph = NewRect("Icon", frame, new Vector2(g, g), Vector2.zero).gameObject.AddComponent<Image>();
				glyph.sprite = icon;
				glyph.preserveAspect = true;
				glyph.raycastTarget = false;
			}
			// Points (minors only): above a top minor, below a bottom one, away from the chain.
			bool top = n.Kind == TalentKind.Minor && n.Slot == 1;
			var count = Text("Count", frame, new Vector2(60f, 20f), new Vector2(0f, top ? size / 2f + 12f : -size / 2f - 12f), 14f,
				TextAlignmentOptions.Center, FontRole.Value);

			var trigger = frame.gameObject.AddComponent<EventTrigger>();
			string id = n.Id;
			var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
			enter.callback.AddListener(_ => { _selected = id; _message = null; Refresh(); });
			trigger.triggers.Add(enter);
			var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
			click.callback.AddListener(e =>
			{
				_selected = id;
				if (e is PointerEventData pe && pe.button == PointerEventData.InputButton.Right) RemoveSelected();
				else AddSelected();
			});
			trigger.triggers.Add(click);
			return new NodeView { Node = n, Rect = frame, Ring = ring, Fill = fill, Glyph = glyph, Frame = frameImg, Count = count, Col = ColOf(n), Row = RowOf(n) };
		}

		private static GameObject Line(Vector2 a, Vector2 b, string childId)
		{
			Vector2 d = b - a;
			RectTransform r = NewRect("Line_" + childId, _panel, new Vector2(d.magnitude, 3f), (a + b) / 2f);
			r.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
			var img = r.gameObject.AddComponent<Image>();
			img.raycastTarget = false;
			img.color = LineOff;
			return r.gameObject;
		}

		private static RectTransform NewRect(string name, Transform parent, Vector2 size, Vector2 pos)
		{
			var go = new GameObject(name, typeof(RectTransform));
			go.transform.SetParent(parent, false);
			var r = (RectTransform)go.transform;
			r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
			r.pivot = new Vector2(0.5f, 0.5f);
			r.sizeDelta = size;
			r.anchoredPosition = pos;
			return r;
		}

		/// <summary>Text in the mod's tooltip fonts (Spectral SC in small caps; Faculty Glyphic for numbers).</summary>
		private static TextMeshProUGUI Text(string name, Transform parent, Vector2 size, Vector2 pos, float fontSize, TextAlignmentOptions align,
			FontRole role = FontRole.Label)
		{
			RectTransform r = NewRect(name, parent, size, pos);
			TMP_FontAsset font = TooltipFonts.Get(role);
			var t = UiText.Add(r.gameObject, font ?? _font);
			if (font != null)
			{
				t.font = font;
				if (role != FontRole.Value && role != FontRole.Description) t.fontStyle |= FontStyles.SmallCaps;
			}
			else if (_font != null) t.font = _font;
			t.fontSize = fontSize;
			t.alignment = align;
			t.color = new Color(0.93f, 0.88f, 0.8f);
			t.raycastTarget = false;
			t.enableWordWrapping = false;
			t.richText = true;
			return t;
		}

		// ---------- showing ----------

		private static void Refresh()
		{
			if (!IsOpen) return;
			ClassDef c = ClassSystem.Current;
			TalentTree tree = ClassSystem.Tree;
			ClassSystem.Progress pr = ClassSystem.Mine;
			if (c == null || tree == null || pr == null) { Close(); return; }

			Palette pal = PaletteFor(c.Id);
			Dictionary<string, int> plan = Plan();
			int pending = PendingTotal();
			int left = Mathf.Max(0, ClassSystem.TalentPoints(pr.Level) - ClassSystem.SpentPoints() - pending);
			_title.text = $"{c.Name} talents   <size=80%>Level {pr.Level}   <color=#FFD040>{left} points to spend</color>"
			              + (pending > 0 ? $"   <color=#FFFFFF>{pending} to confirm</color>" : "") + "</size>";
			_sideA.text = $"{tree.SideName(0)}  <color=#A8A8A8>({ClassSystem.SideIn(plan, 0)})</color>";
			_sideB.text = $"{tree.SideName(1)}  <color=#A8A8A8>({ClassSystem.SideIn(plan, 1)})</color>";
			if (_confirm != null)
			{
				if (_confirm.activeSelf != pending > 0) _confirm.SetActive(pending > 0);
				_confirmText.text = $"Confirm {pending}  <size=75%><color=#C8C0B0>(Y / F)</color></size>";
			}

			foreach (NodeView v in Views.Values)
			{
				int learned = ClassSystem.Rank(v.Node.Id);
				int rank = ClassSystem.RankIn(plan, v.Node.Id);
				bool can = ClassSystem.CanAdd(plan, v.Node.Id, out _);
				if (rank > learned)
				{
					// Added but not confirmed: bright ring and icon over the dark fill.
					v.Ring.color = Color.Lerp(pal.Light, Color.white, 0.4f);
					v.Fill.color = v.Node.Kind == TalentKind.Minor && learned > 0 ? pal.Mid : pal.Dark;
					if (v.Glyph != null) v.Glyph.color = Color.white;
				}
				else if (rank > 0)
				{
					// Learned: the class's colors. A minor with some points has the class ring; a full one is filled.
					bool full = rank >= v.Node.MaxRank;
					v.Ring.color = pal.Mid;
					v.Fill.color = v.Node.Kind == TalentKind.Minor && full ? pal.Mid : pal.Dark;
					if (v.Glyph != null) v.Glyph.color = pal.Light;
				}
				else
				{
					v.Ring.color = can ? OpenRing : LockedRing;
					v.Fill.color = can ? OpenFill : LockedFill;
					if (v.Glyph != null) v.Glyph.color = can ? OpenGlyph : LockedGlyph;
				}
				v.Count.text = v.Node.MaxRank <= 1 ? "" : rank > learned ? $"<color=#FFD040>{rank}</color>/{v.Node.MaxRank}" : $"{rank}/{v.Node.MaxRank}";
				bool sel = string.Equals(v.Node.Id, _selected, StringComparison.OrdinalIgnoreCase);
				v.Frame.color = sel ? new Color(1f, 1f, 1f, 0.9f) : new Color(0f, 0f, 0f, 0f);
			}
			foreach (GameObject line in Lines)
			{
				string id = line.name.Substring("Line_".Length);
				line.GetComponent<Image>().color = ClassSystem.RankIn(plan, id) > 0 ? pal.Mid : LineOff;
			}

			TalentNode n = tree.Get(_selected);
			if (n == null) { _info.text = ""; return; }
			int r = ClassSystem.RankIn(plan, n.Id);
			int had = ClassSystem.Rank(n.Id);
			string kind = n.Kind == TalentKind.Major ? "Major passive" : n.Kind == TalentKind.ClassBonus ? "Class bonus" : n.Kind == TalentKind.Root ? "Class passive" : "Minor bonus";
			string where = n.Side >= 0 ? $" ({tree.SideName(n.Side)})" : "";
			string text = $"<size=125%>{TooltipFonts.Wrap(FontRole.Heading, n.Title)}</size>   <color=#A8A8A8>{kind}{where}{(n.MaxRank > 1 ? $", {r}/{n.MaxRank} points" : "")}</color>\n";
			if (n.MaxRank > 1)
			{
				if (r > 0) text += $"Now: {n.Text(r)}\n";
				if (r < n.MaxRank) text += $"{(r > 0 ? "Next" : "1 point")}: {n.Text(r + 1)}\n";
			}
			else text += n.Text(1) + "\n";
			if (r < n.MaxRank && n.Kind != TalentKind.Root)
			{
				if (_message != null) text += $"<color=#E06060>{_message}</color>";
				else if (!ClassSystem.CanAdd(plan, n.Id, out string why)) text += $"<color=#C08060>{why}</color>";
				else text += "<color=#80C080>A / click: add a point.</color>";
			}
			else if (_message != null) text += $"<color=#E06060>{_message}</color>";
			if (r > had) text += $"\n<color=#FFD040>{r - had} unconfirmed here.</color> <color=#A8A8A8>X / right-click: remove one.   Y / F: confirm all.</color>";
			if (!n.Active)
				text += "\n<size=85%><color=#808080>Not active yet: this talent's effect arrives in a later build.</color></size>";
			if (n.Kind == TalentKind.Root)
				text += "\n<color=#C8C0B0>LB / Tab: your class's starting bonuses, its resource and its abilities.</color>";
			_info.text = text;
		}

		/// <summary>The XP bar and anything else that changes talents keeps an open screen current.</summary>
		public static void Changed() { if (IsOpen) Refresh(); }
	}
}
