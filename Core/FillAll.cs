using HarmonyLib;
using UnityEngine;

namespace LegendaryLoot.Core
{
	/// <summary>
	/// "Add all" for kilns, smelters, furnaces, windmills, spinning wheels and the like: hold the modifier (LS on a
	/// controller, Left Shift on a keyboard) while you press Use to fill the station as far as your bag allows. The
	/// charcoal kiln only takes plain Wood this way (fine, core and other woods still go in one at a time).
	/// </summary>
	public static class FillAll
	{
		private const string KilnWood = "Wood";

		public static bool Held()
		{
			if (Plugin.FillAllEnabled != null && !Plugin.FillAllEnabled.Value) return false;
			if (ZInput.IsGamepadActive()) return ZInput.GetButton(Plugin.FillAllPadButton?.Value ?? "JoyLStick");
			return Input.GetKey(Plugin.FillAllKey?.Value ?? KeyCode.LeftShift);
		}

		/// <summary>The hover line, in the game's own button style: "$KEY_LStick" becomes the stick's glyph on a controller.</summary>
		private static string Hint()
		{
			string mod;
			if (ZInput.IsGamepadActive())
			{
				string b = Plugin.FillAllPadButton?.Value ?? "JoyLStick";
				mod = "$KEY_" + (b.StartsWith("Joy") ? b.Substring(3) : b);
			}
			else mod = (Plugin.FillAllKey?.Value ?? KeyCode.LeftShift).ToString().Replace("Left", "").Replace("Right", "");
			return Localization.instance.Localize($"\n[<color=yellow><b>{mod} + $KEY_Use</b></color>] Add all");
		}

		private static bool IsKiln(Smelter s)
		{
			if (s.m_conversion == null) return false;
			foreach (Smelter.ItemConversion c in s.m_conversion)
				if (c?.m_from != null && c.m_from.name == KilnWood) return true;
			return false;
		}

		private static ItemDrop.ItemData NextOre(Smelter s, Inventory inv, bool kiln)
		{
			if (!kiln) return s.FindCookableItem(inv);
			foreach (ItemDrop.ItemData i in inv.GetAllItems())
				if (i.m_dropPrefab != null && i.m_dropPrefab.name == KilnWood) return i;
			return null;
		}

		[HarmonyPatch(typeof(Smelter), nameof(Smelter.OnAddOre))]
		private static class AddOre
		{
			private static bool Prefix(Smelter __instance, Humanoid user, ItemDrop.ItemData item, ref bool __result)
			{
				if (item != null || user != Player.m_localPlayer || !Held() || __instance.m_nview == null || !__instance.m_nview.IsValid()) return true;
				Inventory inv = user.GetInventory();
				bool kiln = IsKiln(__instance);
				int space = __instance.m_maxOre - __instance.GetQueueSize(), added = 0;
				string last = null;
				while (space > 0)
				{
					ItemDrop.ItemData ore = NextOre(__instance, inv, kiln);
					if (ore == null || ore.m_dropPrefab == null || !__instance.IsItemAllowed(ore.m_dropPrefab.name)) break;
					int n = Mathf.Min(space, ore.m_stack);
					string prefab = ore.m_dropPrefab.name;
					bool cheated = ore.m_cheated;
					last = ore.m_shared.m_name;
					if (!inv.RemoveItem(ore, n)) break;
					for (int k = 0; k < n; k++) __instance.m_nview.InvokeRPC("RPC_AddOre", prefab, cheated);
					space -= n;
					added += n;
				}
				// Then the Bags of Holding (they hold materials without putting them in the inventory).
				if (space > 0 && __instance.m_conversion != null)
					foreach (Smelter.ItemConversion c in __instance.m_conversion)
					{
						if (space <= 0) break;
						string from = c?.m_from != null ? c.m_from.name : null;
						if (from == null || (kiln && from != KilnWood) || !__instance.IsItemAllowed(from)) continue;
						int n = LegendaryLoot.Bags.BagOfHolding.TakeWhere(inv, name => name == from, space);
						if (n <= 0) continue;
						for (int k = 0; k < n; k++) __instance.m_nview.InvokeRPC("RPC_AddOre", from, false);
						space -= n;
						added += n;
						last = c.m_from.m_itemData.m_shared.m_name;
					}
				if (added == 0)
				{
					if (!kiln || space <= 0) return true;   // full, or nothing to add: let the game say why
					user.Message(MessageHud.MessageType.Center, "$msg_donthaveany $item_wood");   // the kiln's Add all never takes other woods
					__result = false;
					return false;
				}
				user.Message(MessageHud.MessageType.Center, $"$msg_added {last} x{added}");
				__instance.m_addedOreTime = Time.time;
				__result = true;
				return false;
			}
		}

		[HarmonyPatch(typeof(Smelter), nameof(Smelter.OnAddFuel))]
		private static class AddFuel
		{
			private static bool Prefix(Smelter __instance, Humanoid user, ItemDrop.ItemData item, ref bool __result)
			{
				if (item != null || user != Player.m_localPlayer || !Held() || __instance.m_fuelItem == null || __instance.m_nview == null || !__instance.m_nview.IsValid()) return true;
				string fuel = __instance.m_fuelItem.m_itemData.m_shared.m_name;
				Inventory inv = user.GetInventory();
				int space = Mathf.FloorToInt(__instance.m_maxFuel - __instance.GetFuel());
				int n = Mathf.Min(space, inv.CountItems(fuel));
				if (n <= 0) return true;
				inv.RemoveItem(fuel, n);
				for (int k = 0; k < n; k++) __instance.m_nview.InvokeRPC("RPC_AddFuel");
				user.Message(MessageHud.MessageType.Center, $"$msg_added {fuel} x{n}");
				__result = true;
				return false;
			}
		}

		/// <summary>
		/// The hint goes on the station's switch hover, not the smelter's own hover methods: some mod packs swap those
		/// callbacks out, and the line went missing.
		/// </summary>
		[HarmonyPatch(typeof(Switch), nameof(Switch.GetHoverText))]
		private static class HoverSwitch
		{
			private static void Postfix(Switch __instance, ref string __result)
			{
				if (string.IsNullOrEmpty(__result) || (Plugin.FillAllEnabled != null && !Plugin.FillAllEnabled.Value)) return;
				Smelter s = __instance.GetComponentInParent<Smelter>();
				if (s == null || (s.m_addOreSwitch != __instance && s.m_addWoodSwitch != __instance)) return;
				if (__result.Contains("Add all")) return;
				__result += Hint();
			}
		}

		[HarmonyPatch(typeof(Fireplace), nameof(Fireplace.Interact))]
		private static class AddFireFuel
		{
			private static bool Prefix(Fireplace __instance, Humanoid user, bool hold, bool alt, ref bool __result)
			{
				if (hold || user != Player.m_localPlayer || !Held() || !__instance.m_canRefill || __instance.m_infiniteFuel) return true;
				if (alt && __instance.m_canTurnOff) return true;   // Shift+E still turns a fire on and off
				if (__instance.m_fuelItem == null || __instance.m_nview == null || !__instance.m_nview.IsValid()) return true;
				if (!__instance.m_nview.HasOwner()) __instance.m_nview.ClaimOwnership();
				float fuelNow = __instance.m_nview.GetZDO().GetFloat(ZDOVars.s_fuel, 0f);
				string fuel = __instance.m_fuelItem.m_itemData.m_shared.m_name;
				Inventory inv = user.GetInventory();
				int n = Mathf.Min(Mathf.FloorToInt(__instance.m_maxFuel) - Mathf.CeilToInt(fuelNow), inv.CountItems(fuel));
				if (n <= 0) return true;   // full or none: the game says why
				inv.RemoveItem(fuel, n);
				for (int k = 0; k < n; k++) __instance.m_nview.InvokeRPC("RPC_AddFuel");
				user.Message(MessageHud.MessageType.Center, Localization.instance.Localize("$msg_fireadding", fuel) + $" x{n}");
				__instance.m_lastUseTime = Time.time;
				__result = true;
				return false;
			}
		}

		[HarmonyPatch(typeof(Fireplace), nameof(Fireplace.GetHoverText))]
		private static class HoverFire
		{
			private static void Postfix(Fireplace __instance, ref string __result)
			{
				if (string.IsNullOrEmpty(__result) || !__instance.m_canRefill || __instance.m_infiniteFuel) return;
				if (Plugin.FillAllEnabled == null || Plugin.FillAllEnabled.Value) __result += Hint();
			}
		}
	}
}
