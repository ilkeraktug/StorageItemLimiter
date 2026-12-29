using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using StorageItemLimiterMod.Source.Helpers;
using Verse;
using Verse.AI;

namespace StorageItemLimiterMod.Source.Patches;

/// <summary>
/// Pick Up And Haul (Mehni's original and the "Continued" fork) hauls into the colonist's inventory: it plans a
/// whole trip at once, sizing each storage cell by its free stack space, and unloads later with its own job.
/// Three things keep limits there:
/// - planning: a cell of a limited storage offers no more than the room left, shared by every cell of that storage
///   within one plan (otherwise each cell would offer the full room again);
/// - unloading: its unload job counts as a haul into storage, so the delivery check and the "already on the way"
///   count cover it (<see cref="LimitEngine.IsStorageHaul"/>);
/// - starting: a stack the plan found no room for is taken off the trip (<see cref="PickUpAndHaul_StartJob_Patch"/>).
/// Nothing here runs without Pick Up And Haul.
/// </summary>
public static class PickUpAndHaulCompat
{
	private static JobDef unloadJob;
	private static bool unloadLooked;

	/// <summary>Pick Up And Haul's "unload your hauled inventory" job, or null when the mod isn't loaded.</summary>
	public static JobDef UnloadJob
	{
		get
		{
			if (!unloadLooked)
			{
				unloadJob = DefDatabase<JobDef>.GetNamedSilentFail("UnloadYourHauledInventory");
				unloadLooked = unloadJob != null || DefDatabase<JobDef>.AllDefsListForReading.Count > 0;
			}
			return unloadJob;
		}
	}

	private static JobDef haulJob;
	private static bool haulLooked;

	/// <summary>Pick Up And Haul's "haul to inventory" job, or null when the mod isn't loaded.</summary>
	private static JobDef HaulJob
	{
		get
		{
			if (!haulLooked)
			{
				haulJob = DefDatabase<JobDef>.GetNamedSilentFail("HaulToInventory");
				haulLooked = haulJob != null || DefDatabase<JobDef>.AllDefsListForReading.Count > 0;
			}
			return haulJob;
		}
	}

	/// <summary>
	/// Removes the stacks a trip would take 0 of. When the first stacks use up a limit exactly, the plan still queues
	/// the next one with a count of 0; the game then logs "Invalid count: 0" and the colonist takes 1 for nothing.
	/// The cells the plan queued stay: reserving them keeps the colonist's other hauls out of the full storage.
	/// </summary>
	internal static void DropEmptyStops(Job job)
	{
		if (job?.def == null || job.def != HaulJob || job.countQueue == null || job.targetQueueA == null) return;
		if (job.countQueue.Count != job.targetQueueA.Count) return;
		for (int i = job.countQueue.Count - 1; i >= 0 && job.countQueue.Count > 1; i--)
		{
			if (job.countQueue[i] > 0) continue;
			job.countQueue.RemoveAt(i);
			job.targetQueueA.RemoveAt(i);
		}
	}

	internal static System.Type WorkGiverType => AccessTools.TypeByName("PickUpAndHaul.WorkGiver_HaulToInventory");

	// Room already handed out to cells of each storage during the plan being made right now.
	internal static readonly Dictionary<object, int> planned = new();
	private static int plannedTick = -1;
	private static FieldInfo skipCellsField;
	private static bool skipCellsLooked;

	/// <summary>
	/// Starts a new tally when a new plan starts. Pick Up And Haul has no hook for that we can use (patching its
	/// JobOnThing crashes the Mono runtime of RimWorld 1.5/1.6), but every plan sizes its first cell while its static
	/// skipCells set is still null (it is created right after, and nulled again when the plan is done).
	/// A new game tick also starts a new tally.
	/// </summary>
	internal static void NewPlanIfStarted()
	{
		if (!skipCellsLooked)
		{
			skipCellsField = AccessTools.Field(WorkGiverType, "skipCells");
			skipCellsLooked = true;
		}
		int tick = Find.TickManager?.TicksGame ?? 0;
		if (tick != plannedTick || (skipCellsField != null && skipCellsField.GetValue(null) == null))
		{
			planned.Clear();
			plannedTick = tick;
		}
	}

	/// <summary>
	/// Puts <paramref name="count"/> of <paramref name="thing"/> (held in <paramref name="holder"/>: the colonist's
	/// inventory or hands) on the nearest reachable cell outside any storage, marked for hauling as Pick Up And Haul
	/// does. False when there is no such cell or the drop failed.
	/// </summary>
	internal static bool DropOutsideStorage(Pawn pawn, ThingOwner holder, Thing thing, int count)
	{
		Map map = pawn.Map;
		IntVec3 spot = IntVec3.Invalid;
		foreach (IntVec3 c in GenRadial.RadialCellsAround(pawn.Position, 12f, false))
		{
			if (!c.InBounds(map) || !c.Standable(map) || c.GetSlotGroup(map) != null) continue;
			if (!map.reachability.CanReach(pawn.Position, c, PathEndMode.OnCell, TraverseParms.For(pawn))) continue;
			spot = c;
			break;
		}
		if (!spot.IsValid) return false;

		if (!holder.TryDrop(thing, spot, map, ThingPlaceMode.Near, count, out Thing dropped)) return false;
		if (dropped != null && dropped.Spawned && dropped.def.EverHaulable && !dropped.def.alwaysHaulable && !dropped.IsInAnyStorage() &&
		    map.designationManager.DesignationOn(dropped, DesignationDefOf.Haul) == null)
			map.designationManager.AddDesignation(new Designation(dropped, DesignationDefOf.Haul));
		return true;
	}
}

[HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.StartJob))]
public static class PickUpAndHaul_StartJob_Patch
{
	public static bool Prepare() => PickUpAndHaulCompat.WorkGiverType != null;

	public static void Prefix(Job newJob) => PickUpAndHaulCompat.DropEmptyStops(newJob);
}

[HarmonyPatch]
public static class PickUpAndHaul_CapacityAt_Patch
{
	public static bool Prepare() => PickUpAndHaulCompat.WorkGiverType != null &&
	                                AccessTools.Method(PickUpAndHaulCompat.WorkGiverType, "CapacityAt", new[] { typeof(Thing), typeof(IntVec3), typeof(Map) }) != null;

	public static MethodBase TargetMethod() =>
		AccessTools.Method(PickUpAndHaulCompat.WorkGiverType, "CapacityAt", new[] { typeof(Thing), typeof(IntVec3), typeof(Map) });

	public static void Postfix(Thing thing, IntVec3 storeCell, Map map, ref int __result)
	{
		PickUpAndHaulCompat.NewPlanIfStarted();
		if (thing == null || map == null || __result <= 0) return;
		ISlotGroupParent storage = LimitEngine.StorageAt(storeCell, map);
		if (storage == null || !LimitEngine.IsLimited(storage, thing.def)) return;

		object key = (LimitEngine.ScopeKey(storage), thing.def);
		PickUpAndHaulCompat.planned.TryGetValue(key, out int alreadyPlanned);
		int room = LimitEngine.RoomFor(storage, thing.def, null) - alreadyPlanned;
		if (room < __result) __result = System.Math.Max(0, room);
		PickUpAndHaulCompat.planned[key] = alreadyPlanned + __result;
	}
}

/// <summary>
/// When Pick Up And Haul can't place an inventory stack (the "Continued" fork only unloads into a stockpile cell that
/// already holds a stack to merge with), it drops the stack at the colonist's feet. A colonist standing in a limited
/// stockpile then drops the whole stack into it, past the limit. Drop it on the nearest cell outside any storage
/// instead, marked for hauling as Pick Up And Haul does.
/// </summary>
[HarmonyPatch]
public static class PickUpAndHaul_TryDropThing_Patch
{
	private static MethodBase target;

	public static bool Prepare()
	{
		if (PickUpAndHaulCompat.WorkGiverType == null) return false;
		target = null;
		foreach (System.Type type in PickUpAndHaulCompat.WorkGiverType.Assembly.GetTypes())
		foreach (MethodInfo m in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
		{
			if (m.Name != "TryDropThing") continue;
			ParameterInfo[] p = m.GetParameters();
			if (p.Length >= 3 && p[0].ParameterType == typeof(Pawn) && p[1].ParameterType == typeof(Thing) && p[2].ParameterType == typeof(int))
				target = m;
		}
		return target != null;
	}

	public static MethodBase TargetMethod() => target;

	public static bool Prefix(Pawn __0, Thing __1, int __2)
	{
		Pawn pawn = __0;
		Thing thing = __1;
		Map map = pawn?.Map;
		if (map == null || thing == null || !pawn.Spawned) return true;
		ISlotGroupParent storage = LimitEngine.StorageAt(pawn.Position, map);
		if (storage == null || !LimitEngine.IsLimited(storage, thing.def)) return true;
		int count = __2 > 0 ? System.Math.Min(__2, thing.stackCount) : thing.stackCount;
		LimitEngine.Invalidate();
		int room = LimitEngine.RoomFor(storage, thing.def, pawn);
		if (room >= count) return true;

		// Pick Up And Haul "Continued" fills an empty stockpile exactly this way (its unload skips empty cells), so
		// what still fits goes down here as usual; only the rest is put outside.
		if (room > 0)
		{
			if (!pawn.inventory.innerContainer.TryDrop(thing, pawn.Position, map, ThingPlaceMode.Near, room, out _)) return true;
			count -= room;
			LimitEngine.Invalidate();
		}

		return !PickUpAndHaulCompat.DropOutsideStorage(pawn, pawn.inventory.innerContainer, thing, count);
	}
}
