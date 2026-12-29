using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using StorageItemLimiterMod.Source.Helpers;
using StorageItemLimiterMod.Source.Trackers.LimitTrackers;
using UnityEngine;
using Verse;

namespace StorageItemLimiterMod.Source.Patches.Expose;

/// <summary>
/// Stockpile limits are saved with the game (GameComponent_StorageLimits). Saves from older versions kept them
/// inside each stockpile under "ThingLimitsByZone" (label keys): read those once and move them into the table.
/// </summary>
[HarmonyPatch(typeof(Zone_Stockpile), nameof(Zone_Stockpile.ExposeData), null)]
public static class StockpileZone_ExposeData_Patcher
{
	public static void Postfix(Zone_Stockpile __instance)
	{
		if (Scribe.mode != LoadSaveMode.LoadingVars) return;

		Dictionary<string, int> legacy = null;
		Scribe_Collections.Look(ref legacy, "ThingLimitsByZone", LookMode.Value, LookMode.Value);
		if (legacy == null || legacy.Count == 0) return;

		// The game-level table wins if it already has limits for this stockpile.
		if (StorageLimitTracker.ThingLimitsByZone.TryGetValue(__instance.ID, out StorageLimitDictionary existing) && existing?.m_DataHolder?.Count > 0) return;
		StorageLimitTracker.ThingLimitsByZone[__instance.ID] = new StorageLimitDictionary(LimitKeys.ConvertLegacyKeys(legacy));
	}
}

[HarmonyPatch(typeof(Building_Storage), nameof(Building_Storage.ExposeData), null)]
public static class Building_Storage_ExposeData_Patcher
{
	public static void Postfix(Building_Storage __instance)
	{
		if (!StorageLimitTracker.ThingLimitsByStorage.ContainsKey(__instance))
		{
			StorageLimitTracker.ThingLimitsByStorage.Add(__instance, new StorageLimitDictionary());
		}
		else if (StorageLimitTracker.ThingLimitsByStorage[__instance].m_DataHolder == null)
		{
			StorageLimitTracker.ThingLimitsByStorage[__instance].m_DataHolder = new();
		}
		
		StorageLimitDictionary table = StorageLimitTracker.ThingLimitsByStorage[__instance];
		table.RefreshItemNumbers();
		Scribe_Collections.Look(ref table.m_DataHolder, "ThingLimitsByStorage", LookMode.Value, LookMode.Value);
		if (Scribe.mode == LoadSaveMode.LoadingVars)
			table.m_DataHolder = LimitKeys.ConvertLegacyKeys(table.m_DataHolder);
		table.ExposeStacks("ThingLimitsByStorageStacks");
	}
}
