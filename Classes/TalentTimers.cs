using System.Collections.Generic;
using LegendaryLoot.Data;
using LegendaryLoot.Effects;
using UnityEngine;
using UnityEngine.UI;

namespace LegendaryLoot.Classes
{
	/// <summary>
	/// Cooldown icons for talents with a cooldown, in a row just above the class resource bar (left edge):
	///  - ready: the talent's icon in medium warm grey;
	///  - used: it drops to dark warm grey and fills back up from the bottom as the cooldown runs;
	///  - while its effect lasts (Rally's 8 s...), it blinks, faster as the effect nears its end.
	/// Only talents you've learned show. The talents themselves ask IsReady and call Use (they own their numbers).
	/// </summary>
	public static class TalentTimers
	{
		private class Timer
		{
			public string Id, Stat;
			public float ReadyAt, Cooldown = 1f, ActiveUntil, Active = 1f;
		}

		/// <summary>The talents with a cooldown: node id (for the icon) and the stat that says it's learned.</summary>
		private static readonly List<Timer> Timers = new List<Timer>
		{
			new Timer { Id = "H-AM4", Stat = "RainOfArrows" },
			new Timer { Id = "W-AM3", Stat = "BattleCry" },
			new Timer { Id = "W-BM3", Stat = "Rally" },
			new Timer { Id = "W-BM4", Stat = "LastStand" },
			new Timer { Id = "M-AM3", Stat = "Overload" },
			new Timer { Id = "R-AM2", Stat = "Shadowstep" },
			new Timer { Id = "R-AM3", Stat = "DeathMark" },
			new Timer { Id = "R-A4a", Stat = "Vanish" },
		};

		private static Timer Find(string id) => Timers.Find(t => t.Id == id);

		/// <summary>Talents that store something (Reckoning's blocks): their icon shows the count above it.</summary>
		private class Stack
		{
			public string Id, Stat;
			public System.Func<int> Count;
			public System.Func<bool> Usable;
			public int Max;
			public System.Func<bool> Ready;     // builds up to something (Arcane Surge): fills as the count grows, bright when ready
			public System.Func<int> Needed;
		}

		private static readonly List<Stack> Stacks = new List<Stack>
		{
			new Stack { Id = "W-B3b", Stat = "Reckoning", Count = () => WarriorEffects.ReckoningStacks, Max = WarriorEffects.ReckoningMax,
				Usable = () => WarriorEffects.HasShield(Player.m_localPlayer) },
			new Stack { Id = "M-AM1", Stat = "ArcaneSurge", Count = () => MageEffects.SurgeCount,
				Ready = () => MageEffects.SurgeReady, Needed = () => MageEffects.SurgeNeeded },
		};

		public static bool IsReady(string id)
		{
			Timer t = Find(id);
			return t == null || Time.time >= t.ReadyAt;
		}

		/// <summary>The talent went off: its cooldown starts, and its effect lasts activeSeconds (0: none to show).</summary>
		public static void Use(string id, float cooldown, float activeSeconds = 0f)
		{
			Timer t = Find(id);
			if (t == null) return;
			t.Cooldown = Mathf.Max(0.1f, cooldown);
			t.ReadyAt = Time.time + cooldown;
			t.Active = Mathf.Max(0.1f, activeSeconds);
			t.ActiveUntil = activeSeconds > 0f ? Time.time + activeSeconds : 0f;
		}

		// ---------- the row ----------

		private static readonly Color Dark = new Color(0.27f, 0.25f, 0.23f, 0.95f);   // used / cooling down
		private static readonly Color Lit = new Color(0.68f, 0.65f, 0.60f, 1f);        // ready (and the part that's refilled)

		private class Slot
		{
			public GameObject Go;
			public Image Back, Fill;
			public CanvasGroup Group;
			public string Id;
			public float Phase;
			public TMPro.TextMeshProUGUI Count;
		}

		private static RectTransform _row;
		private static readonly List<Slot> Slots = new List<Slot>();

		/// <summary>Called by the XP bar each frame: builds the row under it the first time, then updates it.</summary>
		public static void Refresh(Transform barRoot, float k, float bottom)
		{
			if (_row == null || _row.parent != barRoot)
			{
				_row = new GameObject("LLA_TalentTimers", typeof(RectTransform)).GetComponent<RectTransform>();
				_row.SetParent(barRoot, false);
				_row.anchorMin = _row.anchorMax = new Vector2(0f, 1f);
				_row.pivot = new Vector2(0f, 0f);
				Slots.Clear();
			}
			float size = 40f * k, gap = 8f * k;
			_row.anchoredPosition = new Vector2(0f, bottom);
			_row.sizeDelta = new Vector2(400f, size);

			Player p = Player.m_localPlayer;
			TalentTree tree = ClassSystem.Tree;
			int n = 0;
			if (p != null && tree != null && ClassSystem.Enabled)
				foreach (Timer t in Timers)
				{
					if (PlayerStats.Get(p, t.Stat) <= 0f) continue; // not learned
					TalentNode node = tree.Nodes.Find(x => x.Id == t.Id);
					if (node == null) continue;
					Slot s = SlotAt(n++, size, gap);
					if (s.Id != t.Id)
					{
						s.Id = t.Id;
						Sprite icon = TalentScreen.IconFor(node);
						s.Back.sprite = icon;
						s.Fill.sprite = icon;
					}
					Draw(s, t);
				}
			if (p != null && tree != null && ClassSystem.Enabled)
				foreach (Stack st in Stacks)
				{
					if (PlayerStats.Get(p, st.Stat) <= 0f) continue;
					TalentNode node = tree.Nodes.Find(x => x.Id == st.Id);
					if (node == null) continue;
					Slot s = SlotAt(n++, size, gap);
					if (s.Id != st.Id)
					{
						s.Id = st.Id;
						Sprite icon = TalentScreen.IconFor(node);
						s.Back.sprite = icon;
						s.Fill.sprite = icon;
					}
					int count = st.Count();
					if (st.Ready != null)
					{
						// Fills from the bottom as the count grows; fully bright (no number) when ready.
						bool ready = st.Ready();
						s.Fill.fillAmount = ready ? 1f : Mathf.Clamp01(count / (float)Mathf.Max(1, st.Needed()));
						s.Group.alpha = 1f;
						s.Phase = 0f;
						Label(s, size).text = !ready && count > 0 ? count.ToString() : "";
						continue;
					}
					s.Fill.fillAmount = count > 0 ? 1f : 0f;       // lit while something is stored
					s.Group.alpha = st.Usable == null || st.Usable() ? 1f : 0.4f; // faded when it can't be used (Reckoning: no shield)
					s.Phase = 0f;
					Label(s, size).text = count > 0 ? count.ToString() : "";
				}
			for (int i = n; i < Slots.Count; i++)
				if (Slots[i].Go.activeSelf) Slots[i].Go.SetActive(false);
		}

		private static Slot SlotAt(int i, float size, float gap)
		{
			while (Slots.Count <= i)
			{
				var go = new GameObject("Timer", typeof(RectTransform));
				go.transform.SetParent(_row, false);
				var s = new Slot { Go = go, Group = go.AddComponent<CanvasGroup>() };
				s.Back = Layer(go.transform, Dark);
				s.Fill = Layer(go.transform, Lit);
				s.Fill.type = Image.Type.Filled;
				s.Fill.fillMethod = Image.FillMethod.Vertical;
				s.Fill.fillOrigin = (int)Image.OriginVertical.Bottom;
				Slots.Add(s);
			}
			Slot slot = Slots[i];
			var rt = (RectTransform)slot.Go.transform;
			rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
			rt.pivot = new Vector2(0f, 0f);
			rt.sizeDelta = new Vector2(size, size);
			rt.anchoredPosition = new Vector2(i * (size + gap), 0f);
			if (!slot.Go.activeSelf) slot.Go.SetActive(true);
			return slot;
		}

		private static Image Layer(Transform parent, Color color)
		{
			var go = new GameObject("Icon", typeof(RectTransform));
			go.transform.SetParent(parent, false);
			var r = (RectTransform)go.transform;
			r.anchorMin = Vector2.zero;
			r.anchorMax = Vector2.one;
			r.offsetMin = r.offsetMax = Vector2.zero;
			var img = go.AddComponent<Image>();
			img.preserveAspect = true;
			img.color = color;
			img.raycastTarget = false;
			return img;
		}

		/// <summary>The small count above a stack icon (built the first time it's needed).</summary>
		private static TMPro.TextMeshProUGUI Label(Slot s, float size)
		{
			if (s.Count == null)
			{
				var go = new GameObject("Count", typeof(RectTransform));
				go.transform.SetParent(s.Go.transform, false);
				var r = (RectTransform)go.transform;
				r.anchorMin = new Vector2(0f, 1f);
				r.anchorMax = new Vector2(1f, 1f);
				r.pivot = new Vector2(0.5f, 0f);
				TMPro.TMP_FontAsset font = TooltipFonts.Get(FontRole.Value);
				s.Count = UiText.Add(go, font);
				s.Count.alignment = TMPro.TextAlignmentOptions.Bottom;
				s.Count.color = new Color(1f, 0.92f, 0.75f);
				s.Count.raycastTarget = false;
				s.Count.enableWordWrapping = false;
			}
			var rt = (RectTransform)s.Count.transform;
			rt.sizeDelta = new Vector2(0f, size * 0.6f);
			rt.anchoredPosition = new Vector2(0f, 1f);
			s.Count.fontSize = size * 0.5f;
			return s.Count;
		}

		private static void Draw(Slot s, Timer t)
		{
			if (s.Count != null) s.Count.text = "";
			float now = Time.time;
			s.Fill.fillAmount = now >= t.ReadyAt ? 1f : Mathf.Clamp01(1f - (t.ReadyAt - now) / t.Cooldown);

			// While the effect lasts it blinks, from about 2 blinks a second to 8 as it runs out.
			if (now < t.ActiveUntil)
			{
				float left = Mathf.Clamp01((t.ActiveUntil - now) / t.Active);
				float speed = Mathf.Lerp(8f, 2f, left);
				s.Phase += Time.deltaTime * speed * Mathf.PI * 2f;
				s.Group.alpha = 0.3f + 0.7f * (0.5f + 0.5f * Mathf.Cos(s.Phase));
			}
			else
			{
				s.Phase = 0f;
				s.Group.alpha = 1f;
			}
		}
	}
}
