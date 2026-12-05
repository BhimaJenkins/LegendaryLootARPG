using System;
using System.Collections.Generic;
using HarmonyLib;
using LegendaryLoot.Data;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// The talent tree screen: the root at the top, your class's two sides side by side below it. Each side is one
	/// chain running down: class bonus, its two minors on a bar below it, class bonus, its minors, major, four times. Opens anywhere with the Talent tree key (K), or the
	/// controller button with the inventory open, or from your trainer. Respec is only at the trainer.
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
		private static float _openedAt;

		public static bool IsOpen => _canvas != null && _canvas.activeSelf;

		private class NodeView
		{
			public TalentNode Node;
			public RectTransform Rect;
			public Image Fill, Frame;
			public TextMeshProUGUI Count;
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
			if (_selected == null || !Views.ContainsKey(_selected)) _selected = ClassSystem.Current.Id[0] + "-R";
			if (!Views.ContainsKey(_selected)) foreach (string k in Views.Keys) { _selected = k; break; }
			Refresh();
		}

		public static void Close()
		{
			if (_canvas != null) _canvas.SetActive(false);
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
					else if (InventoryGui.IsVisible() && ZInput.IsGamepadActive() && !string.IsNullOrEmpty(Plugin.TalentPadButton.Value)
					         && ZInput.GetButtonDown(Plugin.TalentPadButton.Value)) Open();
				}
				catch (Exception e) { Plugin.Debug($"[Talents] {e}"); }
			}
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

		/// <summary>The movement and camera controls (read here, not through Player.TakeInput) stop too.</summary>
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
			if (Input.GetKeyDown(KeyCode.Escape) || ZInput.GetButtonDown("JoyButtonB") || Plugin.TalentKey.Value.IsDown()) { Close(); return; }
			if (ZInput.GetButtonDown("JoyButtonA") || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space))
			{
				SpendSelected();
				return;
			}
			Vector2 dir = Vector2.zero;
			if (ZInput.GetButtonDown("JoyLStickUp") || ZInput.GetButtonDown("JoyDPadUp") || Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) dir = Vector2.up;
			else if (ZInput.GetButtonDown("JoyLStickDown") || ZInput.GetButtonDown("JoyDPadDown") || Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) dir = Vector2.down;
			else if (ZInput.GetButtonDown("JoyLStickLeft") || ZInput.GetButtonDown("JoyDPadLeft") || Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) dir = Vector2.left;
			else if (ZInput.GetButtonDown("JoyLStickRight") || ZInput.GetButtonDown("JoyDPadRight") || Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) dir = Vector2.right;
			if (dir != Vector2.zero) Move(dir);
		}

		/// <summary>Moves to the nearest node in that direction (within a 60-degree cone, closest first).</summary>
		private static void Move(Vector2 dir)
		{
			if (!Views.TryGetValue(_selected ?? "", out NodeView from)) return;
			Vector2 at = from.Rect.anchoredPosition;
			NodeView best = null;
			float bestScore = float.MaxValue;
			foreach (NodeView v in Views.Values)
			{
				if (v == from) continue;
				Vector2 d = v.Rect.anchoredPosition - at;
				if (d.sqrMagnitude < 1f) continue;
				float along = Vector2.Dot(d, dir);
				if (along <= 0f) continue;
				float across = Mathf.Abs(Vector2.Dot(d, new Vector2(-dir.y, dir.x)));
				if (across > along * 1.8f) continue;
				float score = along + across * 2.5f;
				if (score < bestScore) { bestScore = score; best = v; }
			}
			if (best == null) return;
			_selected = best.Node.Id;
			_message = null;
			Refresh();
		}

		private static void SpendSelected()
		{
			if (_selected == null) return;
			if (ClassSystem.Spend(_selected))
			{
				_message = null;
				Player.m_localPlayer?.m_skillLevelupEffects?.Create(Player.m_localPlayer.transform.position, Quaternion.identity);
			}
			else
			{
				ClassSystem.CanSpend(_selected, out string why);
				_message = why;
			}
			Refresh();
		}

		// ---------- building ----------

		private static readonly Color Bg = new Color(0.06f, 0.05f, 0.04f, 0.94f);
		private static readonly Color Locked = new Color(0.22f, 0.21f, 0.2f, 1f);
		private static readonly Color Open_ = new Color(0.55f, 0.52f, 0.45f, 1f);
		private static readonly Color Taken = new Color(0.95f, 0.72f, 0.25f, 1f);
		private static readonly Color Partial = new Color(0.78f, 0.6f, 0.3f, 1f);
		private static readonly Color LineOff = new Color(0.3f, 0.28f, 0.25f, 0.8f);
		private static readonly Color LineOn = new Color(0.85f, 0.65f, 0.25f, 0.9f);

		// Layout (reference 1920x1080). Each side's column, top to bottom per segment: class a, its minors, class b,
		// its minors, major (5 rows), then a small gap before the next segment.
		private const float SideX = 240f, MinorX = 55f, RootY = 455f, TopY = 370f, Row = 35f, SegGap = 16f;

		private static Vector2 PosOf(TalentNode n)
		{
			if (n.Kind == TalentKind.Root) return new Vector2(0f, RootY);
			float x = n.Side == 0 ? -SideX : SideX;
			float segTop = TopY - (n.Segment - 1) * (5f * Row + SegGap);
			switch (n.Kind)
			{
				case TalentKind.ClassBonus: return new Vector2(x, segTop - 2f * n.Pair * Row);
				case TalentKind.Minor: return new Vector2(x + (n.Slot == 1 ? -MinorX : MinorX), segTop - (2f * n.Pair + 1f) * Row);
				default: return new Vector2(x, segTop - 4f * Row);
			}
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
			scaler.matchWidthOrHeight = 1f;
			_canvas.AddComponent<GraphicRaycaster>();
			if (_font == null && Hud.instance != null)
				_font = Hud.instance.m_rootObject.GetComponentInChildren<TMP_Text>(true)?.font;

			_panel = NewRect("Panel", _canvas.transform, new Vector2(1000f, 1050f), Vector2.zero);
			_panel.gameObject.AddComponent<Image>().color = Bg;

			_title = Text("Title", _panel, new Vector2(960f, 40f), new Vector2(0f, 500f), 26f, TextAlignmentOptions.Center);
			_info = Text("Info", _panel, new Vector2(920f, 100f), new Vector2(0f, -440f), 17f, TextAlignmentOptions.Top);
			_info.enableWordWrapping = true;
			var hint = Text("Hint", _panel, new Vector2(920f, 24f), new Vector2(0f, -507f), 14f, TextAlignmentOptions.Center);
			hint.color = new Color(0.6f, 0.58f, 0.55f);
			hint.text = "Left stick / arrows: move     A / Enter / click: spend a point     B / Esc / K: close     Reset at your trainer";

			// Lines first so the nodes draw over them.
			foreach (TalentNode n in tree.Nodes)
				foreach (string parent in Parents(n))
				{
					TalentNode p = tree.Get(parent);
					if (p != null) Lines.Add(Line(PosOf(p), PosOf(n), n.Id));
				}
			// Side names over their columns, drawn over the root's lines.
			_sideA = Text("SideA", _panel, new Vector2(300f, 30f), new Vector2(-SideX - 60f, 408f), 19f, TextAlignmentOptions.Center);
			_sideB = Text("SideB", _panel, new Vector2(300f, 30f), new Vector2(SideX + 60f, 408f), 19f, TextAlignmentOptions.Center);
			foreach (TalentNode n in tree.Nodes) Views[n.Id] = NodeFor(n);
		}

		private static IEnumerable<string> Parents(TalentNode n)
		{
			// The chain: root -> class a -> class b -> major -> next class a ...; minors hang from their class bonus.
			if (n.Kind == TalentKind.Root) yield break;
			yield return ClassSystem.ChainParent(n) ?? n.Prefix + "-R";
		}

		private static NodeView NodeFor(TalentNode n)
		{
			float size = n.Kind == TalentKind.Major ? 40f : n.Kind == TalentKind.Root ? 46f : n.Kind == TalentKind.ClassBonus ? 30f : 22f;
			RectTransform frame = NewRect("Node_" + n.Id, _panel, new Vector2(size + 6f, size + 6f), PosOf(n));
			var frameImg = frame.gameObject.AddComponent<Image>();
			frameImg.color = new Color(0f, 0f, 0f, 0f);
			RectTransform inner = NewRect("Fill", frame, new Vector2(size, size), Vector2.zero);
			var fill = inner.gameObject.AddComponent<Image>();
			fill.raycastTarget = false;
			if (n.Kind == TalentKind.ClassBonus) inner.localRotation = Quaternion.Euler(0f, 0f, 45f); // diamonds: class bonuses
			// Points (minors only): beside the node, on the outer side so it stays clear of the chain line.
			bool left = n.Kind == TalentKind.Minor && n.Slot == 1;
			var count = Text("Count", frame, new Vector2(40f, 20f), new Vector2(left ? -size / 2f - 20f : size / 2f + 20f, 0f), 13f,
				left ? TextAlignmentOptions.Right : TextAlignmentOptions.Left);

			var trigger = frame.gameObject.AddComponent<EventTrigger>();
			string id = n.Id;
			var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
			enter.callback.AddListener(_ => { _selected = id; _message = null; Refresh(); });
			trigger.triggers.Add(enter);
			var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
			click.callback.AddListener(_ => { _selected = id; SpendSelected(); });
			trigger.triggers.Add(click);
			return new NodeView { Node = n, Rect = frame, Fill = fill, Frame = frameImg, Count = count };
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

		private static TextMeshProUGUI Text(string name, Transform parent, Vector2 size, Vector2 pos, float fontSize, TextAlignmentOptions align)
		{
			RectTransform r = NewRect(name, parent, size, pos);
			var t = r.gameObject.AddComponent<TextMeshProUGUI>();
			if (_font != null) t.font = _font;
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

			_title.text = $"{c.Name} talents   <size=80%>Level {pr.Level}   <color=#FFD040>{ClassSystem.PointsLeft} points to spend</color></size>";
			_sideA.text = $"{tree.SideName(0)}  <color=#A8A8A8>({ClassSystem.SpentOnSide(0)})</color>";
			_sideB.text = $"{tree.SideName(1)}  <color=#A8A8A8>({ClassSystem.SpentOnSide(1)})</color>";

			foreach (NodeView v in Views.Values)
			{
				int rank = ClassSystem.Rank(v.Node.Id);
				bool can = ClassSystem.CanSpend(v.Node.Id, out _);
				v.Fill.color = rank >= v.Node.MaxRank ? Taken : rank > 0 ? Partial : can ? Open_ : Locked;
				v.Count.text = v.Node.MaxRank > 1 ? $"{rank}/{v.Node.MaxRank}" : "";
				bool sel = string.Equals(v.Node.Id, _selected, StringComparison.OrdinalIgnoreCase);
				v.Frame.color = sel ? new Color(1f, 1f, 1f, 0.95f) : new Color(0f, 0f, 0f, 0f);
			}
			foreach (GameObject line in Lines)
			{
				string id = line.name.Substring("Line_".Length);
				line.GetComponent<Image>().color = ClassSystem.Rank(id) > 0 ? LineOn : LineOff;
			}

			TalentNode n = tree.Get(_selected);
			if (n == null) { _info.text = ""; return; }
			int r = ClassSystem.Rank(n.Id);
			string kind = n.Kind == TalentKind.Major ? "Major passive" : n.Kind == TalentKind.ClassBonus ? "Class bonus" : n.Kind == TalentKind.Root ? "Class passive" : "Minor bonus";
			string where = n.Side >= 0 ? $" ({tree.SideName(n.Side)})" : "";
			string text = $"<b>{n.Title}</b>   <color=#A8A8A8>{kind}{where}{(n.MaxRank > 1 ? $", {r}/{n.MaxRank} points" : "")}</color>\n";
			if (n.MaxRank > 1)
			{
				if (r > 0) text += $"Now: {n.Text(r)}\n";
				if (r < n.MaxRank) text += $"{(r > 0 ? "Next" : "1 point")}: {n.Text(r + 1)}\n";
			}
			else text += n.Text(1) + "\n";
			if (r < n.MaxRank && n.Kind != TalentKind.Root)
			{
				if (_message != null) text += $"<color=#E06060>{_message}</color>";
				else if (!ClassSystem.CanSpend(n.Id, out string why)) text += $"<color=#C08060>{why}</color>";
				else text += "<color=#80C080>Press A / click to learn.</color>";
			}
			text += "\n<size=85%><color=#808080>(Talent effects arrive in a later build: for now this tracks your choices.)</color></size>";
			_info.text = text;
		}

		/// <summary>The XP bar and anything else that changes talents keeps an open screen current.</summary>
		public static void Changed() { if (IsOpen) Refresh(); }
	}
}
