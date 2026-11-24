using System;
using HarmonyLib;
using RimWorld;
using StorageItemLimiterMod.Source.Helpers;
using Verse;
using Verse.AI;

namespace StorageItemLimiterMod.Source.Patches;

/// <summary>
/// Size of a haul to a storage cell:
/// - into a limited storage: no more than the room left (counting what other colonists are already bringing);
/// - out of a storage that holds more than its limit: no more than the extra, so the rest stays.
/// The job is never cancelled here (the game starts it without checking for "no job"); if a race leaves no room,
/// the delivery check (<see cref="Pawn_CarryTracker_TryDropCarriedThing_Patch"/>) takes the items elsewhere.
/// </summary>
[HarmonyPatch(typeof(HaulAIUtility), nameof(HaulAIUtility.HaulToCellStorageJob))]
public static class HaulAIUtility_HaulToCellStorageJob_Patches
{
	public static void Postfix(Job __result, Pawn p, Thing t, IntVec3 storeCell)
	{
		if (__result == null || t == null || p?.Map == null) return;

		ISlotGroupParent destination = LimitEngine.StorageAt(storeCell, p.Map);
		if (destination != null)
		{
			int room = LimitEngine.RoomFor(destination, t.def, p);
			if (room > 0 && room < __result.count) __result.count = room;
		}

		if (t.Spawned && t.Map == p.Map)
		{
			ISlotGroupParent source = LimitEngine.StorageAt(t.Position, t.Map);
			if (source != null && !LimitEngine.SameScope(source, destination) && LimitEngine.IsLimited(source, t.def))
			{
				int extra = LimitEngine.ExcessIn(source, t.def, p);
				if (extra > 0 && extra < __result.count) __result.count = extra;
			}
		}
	}
}

/// <summary>
/// Delivery check. A colonist arriving at a limited storage puts down only what still fits; the rest counts as a
/// failed drop, and the game's own haul code then carries it to the next best storage (or sets it aside).
/// This covers a limit lowered while colonists are on their way or already carrying.
/// </summary>
[HarmonyPatch(typeof(Pawn_CarryTracker), nameof(Pawn_CarryTracker.TryDropCarriedThing),
	new[] { typeof(IntVec3), typeof(ThingPlaceMode), typeof(Thing), typeof(Action<Thing, int>) },
	new[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out, ArgumentType.Normal })]
public static class Pawn_CarryTracker_TryDropCarriedThing_Patch
{
	private static bool dropping;

	public static bool Prefix(Pawn_CarryTracker __instance, IntVec3 __0, ThingPlaceMode __1, ref Thing __2, Action<Thing, int> __3, ref bool __result)
	{
		if (dropping || __1 != ThingPlaceMode.Direct) return true;
		Pawn pawn = __instance.pawn;
		Thing carried = __instance.CarriedThing;
		if (carried == null || pawn?.Map == null) return true;
		Job job = pawn.CurJob;
		if (job == null || job.haulMode != HaulMode.ToCellStorage) return true;

		ISlotGroupParent storage = LimitEngine.StorageAt(__0, pawn.Map);
		if (storage == null || !LimitEngine.IsLimited(storage, carried.def)) return true;

		int room = LimitEngine.RoomFor(storage, carried.def, pawn);
		if (room >= carried.stackCount) return true;

		LimitEngine.Invalidate();
		__2 = null;
		__result = false;
		if (room <= 0) return false;

		dropping = true;
		try
		{
			__instance.TryDropCarriedThing(__0, room, __1, out __2, __3);
		}
		finally
		{
			dropping = false;
			LimitEngine.Invalidate();
		}
		__result = false; // the rest is still carried: let the game find it another storage
		return false;
	}
}

/// <summary>Drops cached counts when hauls start/end or items enter/leave a storage.</summary>
[HarmonyPatch]
public static class LimitCacheInvalidation
{
	[HarmonyPostfix, HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.StartJob))]
	public static void StartJob() => LimitEngine.Invalidate();

	[HarmonyPostfix, HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.EndCurrentJob))]
	public static void EndCurrentJob() => LimitEngine.Invalidate();

	[HarmonyPostfix, HarmonyPatch(typeof(Zone_Stockpile), nameof(Zone_Stockpile.Notify_ReceivedThing))]
	public static void ZoneReceived() => LimitEngine.Invalidate();

	[HarmonyPostfix, HarmonyPatch(typeof(Zone_Stockpile), nameof(Zone_Stockpile.Notify_LostThing))]
	public static void ZoneLost() => LimitEngine.Invalidate();

	[HarmonyPostfix, HarmonyPatch(typeof(Building_Storage), nameof(Building_Storage.Notify_ReceivedThing))]
	public static void BuildingReceived() => LimitEngine.Invalidate();

	[HarmonyPostfix, HarmonyPatch(typeof(Building_Storage), nameof(Building_Storage.Notify_LostThing))]
	public static void BuildingLost() => LimitEngine.Invalidate();
}
