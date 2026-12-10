using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LegendaryLoot.Loot
{
	/// <summary>
	/// Creature drops come out as stacks: 30 resin is one item on the ground with 30 in it, not 30 items each with its
	/// own physics, puff and sound. Vanilla spawns every single unit, which lags badly with big swarms (and mods that
	/// add more drops). Items that don't stack still drop one by one. "5 - Enemies / Stack creature drops" turns it off.
	/// </summary>
	public static class StackedDrops
	{
		[HarmonyPatch(typeof(CharacterDrop), nameof(CharacterDrop.DropItems))]
		private static class Patch_DropItems
		{
			private static bool Prefix(List<KeyValuePair<GameObject, int>> drops, Vector3 centerPos, float dropArea, bool cheated)
			{
				if (Plugin.StackDrops == null || !Plugin.StackDrops.Value || drops == null) return true;
				foreach (KeyValuePair<GameObject, int> kv in drops)
				{
					GameObject prefab = kv.Key;
					if (prefab == null || kv.Value <= 0) continue;
					ItemDrop pd = prefab.GetComponent<ItemDrop>();
					int max = pd != null ? Mathf.Max(1, pd.m_itemData.m_shared.m_maxStackSize) : 1;
					int left = kv.Value;
					while (left > 0)
					{
						int n = Mathf.Min(left, max);
						left -= n;
						Spawn(prefab, n, centerPos, dropArea, cheated);
					}
				}
				return false;
			}
		}

		/// <summary>One drop, as vanilla makes it (random spin and spot, world level, a little pop), with n in the stack.</summary>
		private static void Spawn(GameObject prefab, int n, Vector3 centerPos, float dropArea, bool cheated)
		{
			Quaternion rot = Quaternion.Euler(0f, Random.Range(0, 360), 0f);
			Vector3 pos = centerPos + Random.insideUnitSphere * dropArea;
			GameObject go = Object.Instantiate(prefab, pos, rot);
			ItemDrop drop = go.GetComponent<ItemDrop>();
			if (drop != null)
			{
				drop.m_itemData.m_worldLevel = (byte)Game.m_worldLevel;
				drop.m_itemData.m_cheated = cheated;
				if (n > 1) drop.SetStack(n);
			}
			Rigidbody body = go.GetComponent<Rigidbody>();
			if (body != null)
			{
				Vector3 push = Random.insideUnitSphere;
				if (push.y < 0f) push.y = -push.y;
				body.AddForce(push * 5f, ForceMode.VelocityChange);
			}
		}
	}
}
