using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using StorageItemLimiterMod.Source.Core.Mod;
using StorageItemLimiterMod.Source.Helpers;
using StorageItemLimiterMod.Source.Trackers.LimitTrackers;
using Verse;

namespace StorageItemLimiterMod.Source.Patches.Storage;

/// <summary>
/// A shelf joining a linked group takes the group's limits, like it takes the group's storage settings
/// (when limits are shared). Only the shelf that joins changes; nothing depends on what the player has selected.
/// </summary>
[HarmonyPatch(typeof(StorageGroupUtility), nameof(StorageGroupUtility.SetStorageGroup), null)]
public static class StorageGroupUtility_SetStorageGroup_Patches
{
	/// <summary>&gt; 0 while a shelf is being moved into a group (leaving its old group is part of the move).</summary>
	public static int Joining;

	public static void Prefix(StorageGroup newGroup)
	{
		if (newGroup != null) Joining++;
	}

	public static void Postfix(IStorageGroupMember member, StorageGroup newGroup)
	{
		if (newGroup?.members == null || member is not Building_Storage joining || !LinkedLimits.Shared) return;
		foreach (IStorageGroupMember other in newGroup.members)
		{
			if (other == member || other is not Building_Storage source) continue;
			LinkedLimits.CopyTable(source, joining);
			return;
		}
		// First member of a new group: the group starts with this shelf's limits.
	}

	public static void Finalizer(StorageGroup newGroup)
	{
		if (newGroup != null) Joining--;
	}
}

/// <summary>
/// A shelf the player unlinks drops its limits unless "keep limit settings when unlinked" is on. Not an unlink:
/// the last shelf of a group the game dissolves because only one member is left, a shelf moved into another
/// group (also what a gravship landing does), and a shelf that left because it moved to another map.
/// </summary>
[HarmonyPatch(typeof(StorageGroup), nameof(StorageGroup.RemoveMember), null)]
public static class StorageGroup_RemoveMember_Patches
{
	private static int depth;

	public static void Prefix() => depth++;

	public static void Postfix(IStorageGroupMember member)
	{
		if (depth != 1 || StorageGroupUtility_SetStorageGroup_Patches.Joining > 0) return;
		if (StorageItemLimiterModSettings.bShouldKeepLimitSettingsWhenUnlinked) return;
		if (member is not Building_Storage storage || !storage.Spawned || Building_Storage_SpawnSetup_Patch.InProgress) return;
		if (Gravship_TransferZones_Patch.InProgress || Gravship_CopyStorageGroups_Patch.InProgress) return;
		StorageLimitTracker.ThingLimitsByStorage.Remove(storage);
		LimitEngine.Invalidate();
	}

	public static void Finalizer() => depth--;
}

/// <summary>Gravship takeoff unlinks the shelves on board and links them again on landing.</summary>
[HarmonyPatch(typeof(Gravship), "CopyStorageGroups")]
public static class Gravship_CopyStorageGroups_Patch
{
	public static bool InProgress;

	public static void Prefix() => InProgress = true;

	public static void Finalizer() => InProgress = false;
}

[HarmonyPatch(typeof(Building_Storage), nameof(Building_Storage.SpawnSetup))]
public static class Building_Storage_SpawnSetup_Patch
{
	public static bool InProgress;

	public static void Prefix() => InProgress = true;

	public static void Finalizer() => InProgress = false;
}

public static class LinkedLimits
{
	/// <summary>Linked shelves share one set of limits: always when counted as one storage, otherwise when
	/// "share limit settings when linked" is on.</summary>
	public static bool Shared =>
		StorageItemLimiterModSettings.bShouldCountThingsAsOneLinkedStorage || StorageItemLimiterModSettings.bShouldShareLimitSettingsWhenLinked;

	public static void CopyTable(Building_Storage source, Building_Storage target)
	{
		if (source == null || target == null || source == target) return;
		if (StorageLimitTracker.ThingLimitsByStorage.TryGetValue(source, out StorageLimitDictionary table) && table?.m_DataHolder?.Count > 0)
			StorageLimitTracker.ThingLimitsByStorage[target] = table.Copy();
		else
			StorageLimitTracker.ThingLimitsByStorage.Remove(target);
		LimitEngine.Invalidate();
	}
}
