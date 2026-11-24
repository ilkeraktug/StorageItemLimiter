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

[HarmonyPatch(typeof(StorageSettingsClipboard), "CopyPasteGizmosFor")]
public static class StorageSettingsPatches_CopyPasteGizmosFor_Patches
{
	public static void Postfix(ref IEnumerable<Gizmo> __result, StorageSettings s)
	{
		Command_Toggle command_Toggle = new Command_Toggle();
		command_Toggle.defaultLabel = "setShouldCopyLimitSettings".Translate();
		command_Toggle.defaultDesc = "setShouldCopyLimitSettingsDesc".Translate();
		command_Toggle.hotKey = KeyBindingDefOf.Command_ItemForbid;
		command_Toggle.icon = (Texture) ContentFinder<Texture2D>.Get("UI/Commands/CopySettings");;
		command_Toggle.isActive = () => StorageSettingsHelper.GetShouldCopyLimitSettings(s);
		command_Toggle.toggleAction = delegate
		{
			SoundDefOf.Tick_High.PlayOneShotOnCamera();
			StorageSettingsHelper.ToggleShouldCopyLimitSettings(s);
		};

		__result = __result.AddItem(command_Toggle);
	}
}