using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using StorageItemLimiterMod.Source.Helpers;
using StorageItemLimiterMod.Source.Trackers.CopyTrackers;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace StorageItemLimiterMod.Source.Patches.Storage;

[HarmonyPatch(typeof(StorageSettingsClipboard), "Copy")]
public static class StorageSettingsPatches_CopyFrom_Patches
{
	public static void Postfix(StorageSettings s)
	{
		StorageCopyTracker.LastCopiedObject = Owner(s);
	}

	/// <summary>The stockpile or shelf a settings object belongs to. Linked shelves keep their settings in the
	/// group; any member stands for the group (they share limits).</summary>
	public static object Owner(StorageSettings s)
	{
		if (s?.owner is StorageGroup group)
		{
			foreach (IStorageGroupMember member in group.members)
				if (member is Building_Storage building) return building;
			return null;
		}
		return s?.owner;
	}
}

[HarmonyPatch(typeof(StorageSettingsClipboard), "PasteInto")]
public static class StorageSettingsPatches_PasteInto_Patches
{
	public static void Postfix(StorageSettings s)
	{
		StorageSettingsHelper.PasteFromObject(StorageCopyTracker.LastCopiedObject, StorageSettingsPatches_CopyFrom_Patches.Owner(s));
	}
}

// The "copy limits with copy/paste" switch lives in the Limits tab now (was a gizmo next to Copy/Paste).
