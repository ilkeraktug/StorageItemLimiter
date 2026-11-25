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


/// <summary>"Copy limits" toggle next to the game's Copy/Paste settings buttons: whether pasting settings from this
/// storage also pastes its limits.</summary>
[HarmonyPatch(typeof(StorageSettingsClipboard), "CopyPasteGizmosFor")]
public static class StorageSettingsPatches_CopyPasteGizmosFor_Patches
{
	public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> __result, StorageSettings s)
	{
		foreach (Gizmo g in __result) yield return g;
		if (s?.owner is not ISlotGroupParent) yield break;
		yield return new CopyLimitsToggle
		{
			defaultLabel = "copyLimitsGizmoLabel".Translate(),
			defaultDesc = "copyLimitsGizmoDesc".Translate(),
			icon = ContentFinder<Texture2D>.Get("UI/Commands/CopySettings"),
			isActive = () => StorageSettingsHelper.GetShouldCopyLimitSettings(s),
			toggleAction = () => StorageSettingsHelper.ToggleShouldCopyLimitSettings(s),
		};
	}
}

/// <summary>The game's copy icon with the Limits icon in its corner, so it reads "copy limits".</summary>
public class CopyLimitsToggle : Command_Toggle
{
	public override void DrawIcon(Rect rect, Material buttonMat, GizmoRenderParms parms)
	{
		base.DrawIcon(rect, buttonMat, parms);
		var corner = new Rect(rect.xMax - rect.width * 0.5f, rect.y + 2f, rect.width * 0.48f, rect.height * 0.48f);
		GUI.DrawTexture(corner, UI.LimitTextures.Gizmo);
	}
}
