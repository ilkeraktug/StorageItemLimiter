using HarmonyLib;
using RimWorld;
using StorageItemLimiterMod.Source.Helpers;
using Verse;

namespace StorageItemLimiterMod.Source.Patches.Storage;

/// <summary>
/// The game looks for a storage cell group by group (TryFindBestBetterStoreCellFor, TryFindBestBetterStoreCellForIn
/// for bills). Skip a whole limited group when it has no room left; the rest of the game's search runs unchanged
/// (priorities, factions, disabled storage, other mods' patches).
/// </summary>
[HarmonyPatch(typeof(StoreUtility), "TryFindBestBetterStoreCellForWorker")]
public static class StoreUtility_TryFindBestBetterStoreCellForWorker_Patch
{
	public static bool Prefix(Thing t, Pawn carrier, ISlotGroup slotGroup)
	{
		if (t == null || slotGroup is not SlotGroup group || group.parent == null) return true;
		return LimitEngine.RoomFor(group.parent, t.def, carrier) > 0;
	}
}

/// <summary>
/// Cell-level check used by the game and by other mods (Pick Up And Haul, "take to specific stockpile" bills…):
/// a cell of a limited storage with no room left is not a good store cell.
/// </summary>
[HarmonyPatch(typeof(StoreUtility), nameof(StoreUtility.IsGoodStoreCell))]
public static class StoreUtility_IsGoodStoreCell_Patch
{
	public static void Postfix(ref bool __result, IntVec3 c, Map map, Thing t, Pawn carrier)
	{
		if (!__result || t == null) return;
		ISlotGroupParent storage = LimitEngine.StorageAt(c, map);
		if (storage == null || !LimitEngine.IsLimited(storage, t.def)) return;
		if (LimitEngine.RoomFor(storage, t.def, carrier) <= 0) __result = false;
	}
}

/// <summary>
/// Items above a lowered limit are no longer "validly stored" (setting "haul extra items out"). The game then
/// treats them as unstored: they show up as hauling work and may go to storage of any priority that has room.
/// </summary>
[HarmonyPatch(typeof(Zone_Stockpile), nameof(Zone_Stockpile.Accepts))]
public static class Zone_Stockpile_Accepts_Patch
{
	public static void Postfix(ref bool __result, Zone_Stockpile __instance, Thing t) => StoredExtra.Apply(ref __result, __instance, t);
}

[HarmonyPatch(typeof(Building_Storage), nameof(Building_Storage.Accepts))]
public static class Building_Storage_Accepts_Patch
{
	public static void Postfix(ref bool __result, Building_Storage __instance, Thing t) => StoredExtra.Apply(ref __result, __instance, t);
}

public static class StoredExtra
{
	public static void Apply(ref bool accepts, ISlotGroupParent storage, Thing t)
	{
		if (!accepts || t == null || !t.Spawned || t.Map != storage.Map) return;
		if (!LimitEngine.SameScope(storage, LimitEngine.StorageAt(t.Position, t.Map))) return; // only items lying in it
		if (LimitEngine.IsExtra(t)) accepts = false;
	}
}
