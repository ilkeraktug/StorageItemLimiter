using System.Collections.Generic;
using System.Linq;
using RimWorld;
using StorageItemLimiterMod.Source.Core.Mod;
using Verse;
using Verse.AI;

namespace StorageItemLimiterMod.Source.Helpers;

/// <summary>
/// The one place that answers "how much more of this item may go into this storage?".
///
/// A storage's count is what lies in its own cells plus what colonists are already bringing to it (hauls that
/// were started but not yet dropped). Counting the hauls on their way is what stops several colonists from each
/// seeing "room for 25" and all delivering. Linked shelves count together when "count all linked storage
/// buildings as one" is on.
/// </summary>
public static class LimitEngine
{
	public const int Unlimited = int.MaxValue;

	// ---------------------------------------------------------------- limits

	public static int LimitOf(ISlotGroupParent storage, ThingDef def)
	{
		if (def == null) return Unlimited;
		return storage switch
		{
			Zone_Stockpile zone => LimitSystemHelper.GetThingLimit(zone, LimitKeys.Of(def)),
			Building_Storage building => LimitSystemHelper.GetThingLimit(building, LimitKeys.Of(def)),
			_ => Unlimited,
		};
	}

	public static bool IsLimited(ISlotGroupParent storage, ThingDef def) => LimitOf(storage, def) != Unlimited;

	public static ISlotGroupParent StorageAt(IntVec3 cell, Map map) =>
		map == null || !cell.InBounds(map) ? null : map.haulDestinationManager.SlotGroupAt(cell)?.parent;

	// ---------------------------------------------------------------- which storages count together

	/// <summary>True when <paramref name="other"/> is counted together with <paramref name="storage"/>.</summary>
	public static bool SameScope(ISlotGroupParent storage, ISlotGroupParent other)
	{
		if (storage == null || other == null) return false;
		if (storage == other) return true;
		return StorageItemLimiterModSettings.bShouldCountThingsAsOneLinkedStorage &&
		       storage is Building_Storage a && other is Building_Storage b &&
		       a.storageGroup != null && a.storageGroup == b.storageGroup;
	}

	private static readonly List<ISlotGroupParent> scopeBuffer = new();

	private static List<ISlotGroupParent> Scope(ISlotGroupParent storage)
	{
		scopeBuffer.Clear();
		if (StorageItemLimiterModSettings.bShouldCountThingsAsOneLinkedStorage &&
		    storage is Building_Storage building && building.storageGroup?.members != null)
		{
			foreach (IStorageGroupMember member in building.storageGroup.members)
				if (member is ISlotGroupParent parent) scopeBuffer.Add(parent);
			if (!scopeBuffer.Contains(storage)) scopeBuffer.Add(storage);
		}
		else
		{
			scopeBuffer.Add(storage);
		}
		return scopeBuffer;
	}

	/// <summary>The key a storage's shared count is cached under (the linked group, or the storage itself).</summary>
	internal static object ScopeKey(ISlotGroupParent storage) =>
		StorageItemLimiterModSettings.bShouldCountThingsAsOneLinkedStorage && storage is Building_Storage b && b.storageGroup != null
			? b.storageGroup
			: storage;

	// ---------------------------------------------------------------- counting

	/// <summary>Items of <paramref name="def"/> lying in the storage (or its linked group). Items on a shelf that
	/// stands inside a stockpile belong to the shelf.</summary>
	public static int StoredCount(ISlotGroupParent storage, ThingDef def)
	{
		if (storage == null || def == null) return 0;
		int count = 0;
		foreach (ISlotGroupParent part in Scope(storage).ToArray())
			count += StoredCountOwnCells(part, def);
		return count;
	}

	/// <summary>Items of <paramref name="def"/> on this storage's own cells only (one shelf of a linked group).</summary>
	public static int StoredCountOwnCells(ISlotGroupParent storage, ThingDef def)
	{
		Map map = storage.Map;
		SlotGroup group = storage.GetSlotGroup();
		if (map == null || group == null) return 0;
		int count = 0;
		List<IntVec3> cells = group.CellsList;
		for (int i = 0; i < cells.Count; i++)
		{
			IntVec3 cell = cells[i];
			if (map.haulDestinationManager.SlotGroupAt(cell) != group) continue; // a shelf standing in the stockpile
			List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
			for (int j = 0; j < things.Count; j++)
				if (things[j].def == def) count += things[j].stackCount;
		}
		return count;
	}

	/// <summary>A job that carries something into a storage cell: the game's own hauls, and Pick Up And Haul's unload
	/// job (it carries one inventory stack at a time to targetB but doesn't mark itself as a storage haul).</summary>
	public static bool IsStorageHaul(Job job) =>
		job != null && (job.haulMode == HaulMode.ToCellStorage || (job.def != null && job.def == Patches.PickUpAndHaulCompat.UnloadJob));

	/// <summary>How many of <paramref name="def"/> this pawn's current haul is bringing into the storage's scope.</summary>
	public static int IncomingBy(Pawn pawn, ISlotGroupParent storage, ThingDef def)
	{
		Job job = pawn?.CurJob;
		if (!IsStorageHaul(job)) return 0;
		LocalTargetInfo dest = job.targetB;
		if (!dest.IsValid || dest.HasThing) return 0;
		Map map = pawn.Map;
		if (map == null || !SameScope(storage, StorageAt(dest.Cell, map))) return 0;

		Thing carried = pawn.carryTracker?.CarriedThing;
		if (carried != null)
			return carried.def == def ? carried.stackCount : 0;

		Thing source = job.targetA.Thing;
		if (source == null || source.def != def || !source.Spawned) return 0;
		if (SameScope(storage, StorageAt(source.Position, map))) return 0; // a move inside the same storage
		return job.count > 0 ? System.Math.Min(job.count, source.stackCount) : source.stackCount;
	}

	/// <summary>How many of <paramref name="def"/> this pawn is about to take out of the storage (picked a stored
	/// stack but not lifted it yet).</summary>
	private static int OutgoingBy(Pawn pawn, ISlotGroupParent storage, ThingDef def)
	{
		Job job = pawn?.CurJob;
		if (job == null || job.haulMode != HaulMode.ToCellStorage) return 0;
		if (pawn.carryTracker?.CarriedThing != null) return 0; // already lifted: no longer counted as stored
		Thing source = job.targetA.Thing;
		if (source == null || source.def != def || !source.Spawned) return 0;
		Map map = pawn.Map;
		if (!SameScope(storage, StorageAt(source.Position, map))) return 0;
		if (job.targetB.IsValid && !job.targetB.HasThing && SameScope(storage, StorageAt(job.targetB.Cell, map))) return 0;
		return job.count > 0 ? System.Math.Min(job.count, source.stackCount) : source.stackCount;
	}

	private struct Totals
	{
		public int stored, incoming, outgoing;
	}

	// One game tick's worth of totals, dropped whenever something that changes them happens (job start/end,
	// item stored/removed, limit edited). A store-cell search asks for the same storage once per cell.
	private static readonly Dictionary<(object, ThingDef), Totals> cache = new();
	private static int cacheTick = -1;

	public static void Invalidate() => cache.Clear();

	private static Totals TotalsFor(ISlotGroupParent storage, ThingDef def)
	{
		int tick = Find.TickManager?.TicksGame ?? 0;
		if (tick != cacheTick)
		{
			cache.Clear();
			cacheTick = tick;
		}

		var key = (ScopeKey(storage), def);
		if (cache.TryGetValue(key, out Totals totals)) return totals;

		totals.stored = StoredCount(storage, def);
		Map map = storage.Map;
		if (map != null)
		{
			IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
			for (int i = 0; i < pawns.Count; i++)
			{
				totals.incoming += IncomingBy(pawns[i], storage, def);
				totals.outgoing += OutgoingBy(pawns[i], storage, def);
			}
		}
		cache[key] = totals;
		return totals;
	}

	/// <summary>
	/// How many more of <paramref name="def"/> may still go into the storage, counting the items other colonists
	/// are already bringing. <paramref name="pawn"/>'s own haul is not counted against itself.
	/// <see cref="Unlimited"/> when there is no limit.
	/// </summary>
	public static int RoomFor(ISlotGroupParent storage, ThingDef def, Pawn pawn)
	{
		int limit = LimitOf(storage, def);
		if (limit == Unlimited) return Unlimited;
		Totals totals = TotalsFor(storage, def);
		// Others' hauls only. The totals are cached for the tick, the pawn's own haul is read live: if the pawn
		// lifted its stack after the totals were made (Pick Up And Haul takes it out of the inventory), its own
		// count isn't in them yet, and subtracting it would make room out of nothing.
		int incoming = System.Math.Max(0, totals.incoming - (pawn != null ? IncomingBy(pawn, storage, def) : 0));
		return limit - totals.stored - incoming;
	}

	/// <summary>How many stored items are above the limit and not yet being taken out (0 when within the limit).</summary>
	public static int ExcessIn(ISlotGroupParent storage, ThingDef def, Pawn exceptPawn = null)
	{
		int limit = LimitOf(storage, def);
		if (limit == Unlimited) return 0;
		Totals totals = TotalsFor(storage, def);
		int outgoing = totals.outgoing - (exceptPawn != null ? OutgoingBy(exceptPawn, storage, def) : 0);
		return System.Math.Max(0, totals.stored - limit - outgoing);
	}

	/// <summary>True when <paramref name="thing"/> lies in a limited storage that holds more than its limit, so
	/// colonists should take the extra out: always with the setting "haul extra items out", otherwise only after the
	/// player pressed "Haul extra out" on that storage.</summary>
	public static bool IsExtra(Thing thing)
	{
		if (thing == null || !thing.Spawned) return false;
		ISlotGroupParent storage = StorageAt(thing.Position, thing.Map);
		if (storage == null || !IsLimited(storage, thing.def)) return false;
		if (StorageItemLimiterModSettings.bHaulExtraOut) return ExcessIn(storage, thing.def) > 0;
		if (!haulOutOnce.Contains((storage, thing.def))) return false;
		if (ExcessIn(storage, thing.def) > 0) return true;
		if (StoredCount(storage, thing.def) <= LimitOf(storage, thing.def)) EndHaulOut(storage, thing.def);
		return false;
	}

	// ---------------------------------------------------------------- "Haul extra out" (once)

	/// <summary>Storage + item pairs whose extra colonists take out once, while the setting is off. An entry ends
	/// when the storage is back within that limit, or when its limits change.</summary>
	private static readonly HashSet<(ISlotGroupParent storage, ThingDef def)> haulOutOnce = new();

	/// <summary>Items this storage (or its linked group) holds more of than its limit.</summary>
	public static List<ThingDef> OverLimit(ISlotGroupParent storage) =>
		LimitSystemHelper.LimitsOf(storage).Where(l => StoredCount(storage, l.def) > l.limit).Select(l => l.def).ToList();

	/// <summary>True while colonists are taking out the extra after "Haul extra out" was pressed.</summary>
	public static bool HaulingExtraOut(ISlotGroupParent storage)
	{
		foreach ((ISlotGroupParent s, ThingDef def) in haulOutOnce.ToArray())
		{
			if (!SameScope(storage, s)) continue;
			if (StoredCount(s, def) > LimitOf(s, def)) return true;
			EndHaulOut(s, def);
		}
		return false;
	}

	/// <summary>"Haul extra out": colonists take out what is over the limit right now, then it stops.</summary>
	public static void HaulExtraOutOnce(ISlotGroupParent storage)
	{
		List<ThingDef> over = OverLimit(storage);
		foreach (ISlotGroupParent part in Scope(storage).ToArray())
			foreach (ThingDef def in over)
				haulOutOnce.Add((part, def));
		Recalc(storage);
	}

	private static void EndHaulOut(ISlotGroupParent storage, ThingDef def)
	{
		foreach (ISlotGroupParent part in Scope(storage).ToArray()) haulOutOnce.Remove((part, def));
	}

	public static void ResetForNewGame() => haulOutOnce.Clear();

	/// <summary>After a limit changed: let the haul lister look at the storage's items again right away, so
	/// extras get picked up without waiting for its slow background pass.</summary>
	public static void Notify_LimitChanged(ISlotGroupParent storage)
	{
		if (storage != null) haulOutOnce.RemoveWhere(e => SameScope(storage, e.storage));
		Recalc(storage);
	}

	private static void Recalc(ISlotGroupParent storage)
	{
		Invalidate();
		Map map = storage?.Map;
		if (map == null) return;
		foreach (ISlotGroupParent part in Scope(storage).ToArray())
		{
			SlotGroup group = part.GetSlotGroup();
			if (group != null) map.listerHaulables.RecalcAllInCells(group.CellsList);
		}
	}
}
