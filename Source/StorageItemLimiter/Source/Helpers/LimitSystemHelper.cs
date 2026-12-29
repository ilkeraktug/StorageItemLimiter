using System.Collections.Generic;
using RimWorld;
using StorageItemLimiterMod.Source.Patches.Storage;
using StorageItemLimiterMod.Source.Trackers.LimitTrackers;
using Verse;

namespace StorageItemLimiterMod.Source.Helpers;

/// <summary>Reading and editing the limit tables of stockpiles and storage buildings.</summary>
public static class LimitSystemHelper
{
    // ---------------------------------------------------------------- tables

    /// <summary>The limit table of a stockpile or storage building (null when it has none).</summary>
    public static StorageLimitDictionary TableOf(object storage) => storage switch
    {
        Zone_Stockpile zone => StorageLimitTracker.ThingLimitsByZone.TryGetValue(zone.ID, out var t) ? t : null,
        Building_Storage building => StorageLimitTracker.ThingLimitsByStorage.TryGetValue(building, out var t) ? t : null,
        _ => null,
    };

    private static StorageLimitDictionary TableOrNew(object storage)
    {
        StorageLimitDictionary table = TableOf(storage);
        if (table == null)
        {
            table = new StorageLimitDictionary();
            SetTable(storage, table);
        }
        table.m_DataHolder ??= new Dictionary<string, int>();
        return table;
    }

    private static void SetTable(object storage, StorageLimitDictionary table)
    {
        switch (storage)
        {
            case Zone_Stockpile zone:
                if (table == null) StorageLimitTracker.ThingLimitsByZone.Remove(zone.ID);
                else StorageLimitTracker.ThingLimitsByZone[zone.ID] = table;
                break;
            case Building_Storage building:
                if (table == null) StorageLimitTracker.ThingLimitsByStorage.Remove(building);
                else StorageLimitTracker.ThingLimitsByStorage[building] = table;
                break;
        }
    }

    /// <summary>The storage itself plus, for a linked shelf whose limits are shared, the rest of its group.</summary>
    private static IEnumerable<object> SharingGroup(object storage)
    {
        yield return storage;
        if (storage is Building_Storage building && LinkedLimits.Shared && building.storageGroup?.members != null)
            foreach (IStorageGroupMember member in building.storageGroup.members)
                if (member is Building_Storage other && other != building)
                    yield return other;
    }

    // ---------------------------------------------------------------- limits

    public static int GetThingLimit(Zone_Stockpile __instance, string thingKey) => LimitIn(__instance, thingKey);

    public static int GetThingLimit(Building_Storage __instance, string thingKey) => LimitIn(__instance, thingKey);

    public static int GetThingLimit(Building_Storage __instance, ThingDef thingDef) => thingDef == null ? int.MaxValue : LimitIn(__instance, LimitKeys.Of(thingDef));

    private static int LimitIn(object storage, string thingKey)
    {
        if (storage == null || thingKey == null) return int.MaxValue;
        StorageLimitDictionary table = TableOf(storage);
        return table != null && table.TryGetLimit(thingKey, out int limit) ? limit : int.MaxValue;
    }

    // ---------------------------------------------------------------- limits in stacks

    /// <summary>How many items <paramref name="stacks"/> full stacks are (kept below "no limit").</summary>
    public static int ItemsIn(ThingDef def, int stacks) =>
        (int)System.Math.Min((long)stacks * StackSize(def), int.MaxValue - 1);

    /// <summary>The stacks needed for <paramref name="items"/> items, rounded up: a limit never gets smaller by
    /// switching it to stacks.</summary>
    public static int StacksFor(ThingDef def, int items) =>
        (int)(((long)items + StackSize(def) - 1) / StackSize(def));

    public static int StackSize(ThingDef def) => System.Math.Max(1, def.stackLimit);

    /// <summary>True when the player set this item's limit in stacks; <paramref name="stacks"/> is how many.</summary>
    public static bool IsInStacks(object storage, ThingDef def, out int stacks)
    {
        stacks = 0;
        StorageLimitDictionary table = def == null ? null : TableOf(storage);
        return table != null && table.m_Stacks.TryGetValue(LimitKeys.Of(def), out stacks);
    }

    public static void UpdateThingLimit(Zone_Stockpile __instance, ThingDef thingDef, int Limit) =>
        UpdateThingLimit(__instance, LimitKeys.Of(thingDef), Limit);

    public static void UpdateThingLimit(Zone_Stockpile __instance, string thingDef, int Limit) =>
        SetLimit(__instance, thingDef, Limit);

    /// <summary>Sets a shelf's limit; linked shelves that share limits get it too.</summary>
    public static void UpdateThingLimit(Building_Storage __instance, string thingDef, int Limit, bool bFirstTime = true) =>
        SetLimit(__instance, thingDef, Limit);

    /// <summary>Sets one item's limit as a number of items, or of stacks when <paramref name="inStacks"/>
    /// (int.MaxValue: no limit). Linked shelves that share limits all get it.</summary>
    public static void SetLimit(object storage, string thingKey, int limit, bool inStacks = false)
    {
        if (storage == null || thingKey == null) return;
        foreach (object target in SharingGroup(storage))
        {
            StorageLimitDictionary limits = TableOrNew(target);
            if (limit == int.MaxValue) limits.Remove(thingKey);
            else limits.Set(thingKey, limit, inStacks);
        }
        LimitEngine.Notify_LimitChanged(storage as ISlotGroupParent);
    }

    /// <summary>Sets the same limit on several items at once (the "Add limits" picker; "each", not a combined total).</summary>
    public static void SetLimits(object storage, IEnumerable<ThingDef> defs, int limit, bool inStacks = false)
    {
        if (storage == null || defs == null) return;
        foreach (ThingDef def in defs)
            if (def != null) SetLimit(storage, LimitKeys.Of(def), limit, inStacks);
    }

    /// <summary>Removes one item's limit (the × in the Limits tab).</summary>
    public static void RemoveLimit(object storage, ThingDef def)
    {
        if (storage != null && def != null) SetLimit(storage, LimitKeys.Of(def), int.MaxValue);
    }

    /// <summary>The storage's limits as (item, limit in items), sorted by item name; unknown items (mod removed) left out.</summary>
    public static List<(ThingDef def, int limit)> LimitsOf(object storage)
    {
        var result = new List<(ThingDef, int)>();
        StorageLimitDictionary table = TableOf(storage);
        if (table?.m_DataHolder == null) return result;
        foreach (string key in table.m_DataHolder.Keys)
        {
            if (!table.TryGetLimit(key, out int limit) || limit == int.MaxValue) continue;
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(key);
            if (def != null) result.Add((def, limit));
        }
        result.Sort((a, b) => string.Compare(a.Item1.label, b.Item1.label, System.StringComparison.OrdinalIgnoreCase));
        return result;
    }

    /// <summary>The "Clear limit settings" button: a linked shelf that shares limits clears its whole group.</summary>
    public static void RemoveLimitSettings(object __instance)
    {
        if (__instance == null) return;
        foreach (object target in SharingGroup(__instance))
            SetTable(target, null);
        LimitEngine.Notify_LimitChanged(__instance as ISlotGroupParent);
    }

    // ---------------------------------------------------------------- counts shown in the limit window

    public static int GetCurrentThingCount(Zone_Stockpile __instance, string thingKey) =>
        __instance == null ? 0 : StoredOwn(__instance, thingKey);

    public static int GetCurrentThingCount(Building_Storage __instance, string thingKey) =>
        __instance == null ? 0 : StoredOwn(__instance, thingKey);

    public static int GetCurrentThingCountForAllLinkedStorages(Building_Storage __instance, string thingKey)
    {
        if (__instance == null) return 0;
        if (__instance.storageGroup?.members == null) return StoredOwn(__instance, thingKey);
        int count = 0;
        foreach (IStorageGroupMember member in __instance.storageGroup.members)
            if (member is Building_Storage building) count += StoredOwn(building, thingKey);
        return count;
    }

    /// <summary>What the limit window shows as "current" for this storage.</summary>
    public static int GetDisplayedCount(ISlotGroupParent storage, ThingDef def) =>
        def == null ? 0 : LimitEngine.StoredCount(storage, def);

    private static int StoredOwn(ISlotGroupParent storage, string thingKey)
    {
        ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(thingKey);
        if (def == null) return 0;
        // Only this storage's own cells (not its linked group).
        if (storage is Building_Storage b && b.storageGroup != null)
        {
            int count = 0;
            SlotGroup group = b.GetSlotGroup();
            Map map = b.Map;
            if (group == null || map == null) return 0;
            foreach (IntVec3 cell in group.CellsList)
            {
                if (map.haulDestinationManager.SlotGroupAt(cell) != group) continue;
                foreach (Thing thing in map.thingGrid.ThingsListAtFast(cell))
                    if (thing.def == def) count += thing.stackCount;
            }
            return count;
        }
        return LimitEngine.StoredCount(storage, def);
    }

    public static bool HasEnoughStorage(Zone_Stockpile __instance, ThingDef thingDef) =>
        __instance == null || LimitEngine.RoomFor(__instance, thingDef, null) > 0;

    public static bool HasEnoughStorage(Building_Storage __instance, ThingDef thingDef) =>
        __instance == null || LimitEngine.RoomFor(__instance, thingDef, null) > 0;
}
