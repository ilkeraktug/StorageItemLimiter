using System.Collections.Generic;
using RimWorld;
using StorageItemLimiterMod.Source.Trackers.LimitTrackers;
using Verse;

namespace StorageItemLimiterMod.Source.Helpers;

/// <summary>
/// "Copy limits" / "Paste limits": copies only a storage's item limits (not what it allows) between stockpiles and
/// storage buildings. Pasting replaces the target's limits, like the game's own Paste settings. The game's
/// Copy/Paste settings no longer touch limits.
/// </summary>
public static class LimitsClipboard
{
	private static StorageLimitDictionary copied;

	public static bool HasCopy => copied != null;

	/// <summary>How many limits are on the clipboard.</summary>
	public static int Count => copied?.m_DataHolder.Count ?? 0;

	/// <summary>Takes a snapshot of the storage's limits (later changes to it don't change the copy).</summary>
	public static void Copy(object storage)
	{
		copied = LimitSystemHelper.TableOf(Owner(storage))?.Copy() ?? new StorageLimitDictionary();
		copied.m_DataHolder.RemoveAll(e => e.Value == int.MaxValue);
	}

	/// <summary>Replaces the storage's limits with the copied ones (a linked shelf that shares limits: its whole group).</summary>
	public static void PasteInto(object storage)
	{
		storage = Owner(storage);
		if (copied == null || storage is not (Zone_Stockpile or Building_Storage)) return;
		LimitSystemHelper.RemoveLimitSettings(storage);
		foreach (KeyValuePair<string, int> entry in copied.m_DataHolder)
		{
			bool inStacks = copied.m_Stacks.TryGetValue(entry.Key, out int stacks);
			LimitSystemHelper.SetLimit(storage, entry.Key, inStacks ? stacks : entry.Value, inStacks);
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
