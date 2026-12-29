using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace LegendaryLoot.Core
{
	/// <summary>
	/// The hammer's remove and highlight rays ignore trigger colliders, so a piece's big invisible zone (a stall's,
	/// the stone oven's) can't be removed while you point past it. If the ray hits only triggers, it falls back to
	/// the vanilla ray, so a piece that is nothing but a trigger can still be removed.
	/// </summary>
	[HarmonyPatch]
	public static class PreciseRemove
	{
		private static readonly MethodInfo Vanilla = AccessTools.Method(typeof(Physics), nameof(Physics.Raycast),
			new[] { typeof(Vector3), typeof(Vector3), typeof(RaycastHit).MakeByRefType(), typeof(float), typeof(int) });

		private static IEnumerable<MethodBase> TargetMethods()
		{
			yield return AccessTools.Method(typeof(Player), nameof(Player.RemovePiece));
			yield return AccessTools.Method(typeof(Player), "UpdateWearNTearHover");
		}

		private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
		{
			MethodInfo ours = AccessTools.Method(typeof(PreciseRemove), nameof(Ray));
			foreach (CodeInstruction i in code)
			{
				if (i.Calls(Vanilla)) i.operand = ours;
				yield return i;
			}
		}

		public static bool Ray(Vector3 origin, Vector3 dir, out RaycastHit hit, float distance, int mask)
		{
			if (Plugin.PreciseRemove == null || Plugin.PreciseRemove.Value)
			{
				if (Physics.Raycast(origin, dir, out hit, distance, mask, QueryTriggerInteraction.Ignore)) return true;
			}
			return Physics.Raycast(origin, dir, out hit, distance, mask);
		}
	}
}
