using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using StorageItemLimiterMod.Source.Trackers.LimitTrackers;
using Verse;

namespace StorageItemLimiterMod.Source.Patches;

/// <summary>A deleted stockpile's limits are dropped, except while a gravship takes off: it deletes the stockpiles
/// on board and recreates them with the same ID when it lands.</summary>
[HarmonyPatch(typeof(Zone), nameof(Zone.Delete), new[] { typeof(bool) })]
public static class Zone_Delete_Patch
{
	public static void Postfix(Zone __instance)
	{
		if (__instance is Zone_Stockpile && !Gravship_TransferZones_Patch.InProgress)
			StorageLimitTracker.ThingLimitsByZone.Remove(__instance.ID);
	}
}

[HarmonyPatch(typeof(Gravship), "TransferZones")]
public static class Gravship_TransferZones_Patch
{
	public static bool InProgress;

	public static void Prefix() => InProgress = true;

	public static void Finalizer() => InProgress = false;
}

/// <summary>A shelf's limits are dropped only when the shelf is destroyed (deconstructed, burnt, ...). Uninstalling
/// boxes the very same object and a gravship flight despawns/respawns it, so those keep their limits.</summary>
[HarmonyPatch(typeof(Thing), nameof(Thing.Destroy))]
public static class Thing_Destroy_Patch
{
	public static void Postfix(Thing __instance)
	{
		if (__instance is Building_Storage storage && storage.Destroyed)
			StorageLimitTracker.ThingLimitsByStorage.Remove(storage);
	}
}
