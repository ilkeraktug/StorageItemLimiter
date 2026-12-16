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
/// The job is never cancelled here (the game starts it without checking for "no job") and never sized below 1;
/// if a race leaves no room, the delivery check (<see cref="Pawn_CarryTracker_TryDropCarriedThing_Patch"/>)
/// takes the items elsewhere.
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

		// The game sizes the haul by the cells IsGoodStoreCell accepts; when a race just filled the storage that
		// is 0, and a haul of 0 items logs an error and fails. Keep 1: the delivery check keeps it out.
		if (__result.count < 1) __result.count = 1;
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
		if (!LimitEngine.IsStorageHaul(job)) return true;

		ISlotGroupParent storage = LimitEngine.StorageAt(__0, pawn.Map);
		if (storage == null || !LimitEngine.IsLimited(storage, carried.def)) return true;

		LimitEngine.Invalidate(); // count fresh: the stack may have been lifted this very tick
		int room = LimitEngine.RoomFor(storage, carried.def, pawn);
		if (room >= carried.stackCount) return true;

		__2 = null;
		__result = false;

		// Pick Up And Haul's unload job: a failed drop makes the game look for another cell of the same storage and
		// "arrive" there at once, so a full storage would loop within the tick until the game crashes (1.5/1.6).
		// Put down what fits, set the rest outside storage for a later haul, and let the job go on.
		if (job.def == PickUpAndHaulCompat.UnloadJob)
		{
			dropping = true;
			try
			{
				if (room > 0) __instance.TryDropCarriedThing(__0, room, __1, out __2, __3);
				Thing rest = __instance.CarriedThing;
				// no free cell outside storage nearby: down at the colonist's feet rather than a failed drop
				if (rest != null && !PickUpAndHaulCompat.DropOutsideStorage(pawn, __instance.innerContainer, rest, rest.stackCount))
					__instance.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Near, out _);
				__result = true;
			}
			finally
			{
				dropping = false;
				LimitEngine.Invalidate();
			}
			return false;
		}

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

/// <summary>
/// "Merge stacks" moves a partial stack onto another partial stack of the same storage. For linked shelves that are
/// counted one by one, that other stack can sit on a different shelf with its own limit: the merge must respect its
/// room (or not happen), otherwise colonists carry the stack back and forth forever.
/// </summary>
[HarmonyPatch(typeof(WorkGiver_Merge), nameof(WorkGiver_Merge.JobOnThing))]
public static class WorkGiver_Merge_JobOnThing_Patch
{
	public static void Postfix(ref Job __result, Pawn pawn, Thing t)
	{
		if (__result == null || t == null || pawn?.Map == null || !__result.targetB.IsValid) return;
		ISlotGroupParent destination = LimitEngine.StorageAt(__result.targetB.Cell, pawn.Map);
		if (destination == null || !LimitEngine.IsLimited(destination, t.def)) return;
		if (t.Spawned && LimitEngine.SameScope(destination, LimitEngine.StorageAt(t.Position, t.Map))) return;
		int room = LimitEngine.RoomFor(destination, t.def, pawn);
		if (room <= 0) __result = null;
		else if (__result.count > room) __result.count = room;
	}
}

/// <summary>
/// Filling a nutrient paste hopper is its own hauling job: it sends food straight to the hopper's cell without
/// the storage search above. With the hopper at its limit that became a haul of 1 (see the HaulToCellStorageJob
/// patch) that the delivery check then refused, so colonists carried the food one grain at a time, forever.
/// No room left: no hopper job.
/// </summary>
[HarmonyPatch(typeof(WorkGiver_CookFillHopper), nameof(WorkGiver_CookFillHopper.JobOnThing))]
public static class WorkGiver_CookFillHopper_JobOnThing_Patch
{
	public static void Postfix(ref Job __result, Pawn pawn)
	{
		if (__result == null || pawn?.Map == null || __result.def != JobDefOf.HaulToCell) return;
		Thing food = __result.targetA.Thing;
		if (food == null || !__result.targetB.IsValid || __result.targetB.HasThing) return;
		ISlotGroupParent hopper = LimitEngine.StorageAt(__result.targetB.Cell, pawn.Map);
		if (hopper == null || !LimitEngine.IsLimited(hopper, food.def)) return;
		if (LimitEngine.RoomFor(hopper, food.def, pawn) <= 0) __result = null;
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
