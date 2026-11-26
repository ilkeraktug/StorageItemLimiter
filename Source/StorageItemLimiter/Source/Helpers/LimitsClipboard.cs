using System.Collections.Generic;
using RimWorld;
using Verse;

namespace StorageItemLimiterMod.Source.Helpers;

/// <summary>
/// "Copy limits" / "Paste limits": copies only a storage's item limits (not what it allows) between stockpiles and
/// storage buildings. Pasting replaces the target's limits, like the game's own Paste settings. The game's
/// Copy/Paste settings no longer touch limits.
/// </summary>
public static class LimitsClipboard
{
	private static Dictionary<string, int> copied;

	public static bool HasCopy => copied != null;

	/// <summary>How many limits are on the clipboard.</summary>
	public static int Count => copied?.Count ?? 0;

	/// <summary>Takes a snapshot of the storage's limits (later changes to it don't change the copy).</summary>
	public static void Copy(object storage)
	{
		copied = new Dictionary<string, int>();
		Dictionary<string, int> table = LimitSystemHelper.TableOf(Owner(storage))?.m_DataHolder;
		if (table == null) return;
		foreach (KeyValuePair<string, int> entry in table)
			if (entry.Value != int.MaxValue) copied[entry.Key] = entry.Value;
	}

	/// <summary>Replaces the storage's limits with the copied ones (a linked shelf that shares limits: its whole group).</summary>
	public static void PasteInto(object storage)
	{
		storage = Owner(storage);
		if (copied == null || storage is not (Zone_Stockpile or Building_Storage)) return;
		var limits = new Dictionary<string, int>(copied);
		LimitSystemHelper.RemoveLimitSettings(storage);
		foreach (KeyValuePair<string, int> entry in limits)
		{
			switch (storage)
			{
				case Zone_Stockpile zone: LimitSystemHelper.UpdateThingLimit(zone, entry.Key, entry.Value); break;
				case Building_Storage building: LimitSystemHelper.UpdateThingLimit(building, entry.Key, entry.Value); break;
			}
		}
	}

	public static void Clear() => copied = null;

	/// <summary>The stockpile or shelf behind a settings owner. Linked shelves keep their settings in the group;
	/// any member stands for the group.</summary>
	public static object Owner(object owner)
	{
		if (owner is StorageGroup group)
		{
			foreach (IStorageGroupMember member in group.members)
				if (member is Building_Storage building) return building;
			return null;
		}
		return owner;
	}
}
