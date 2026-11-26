using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using StorageItemLimiterMod.Source.Helpers;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace StorageItemLimiterMod.Source.Patches.Storage;

/// <summary>"Copy limits" and "Paste limits" next to the game's Copy/Paste settings buttons. They copy only the
/// limits; the game's buttons copy only what the storage allows.</summary>
[HarmonyPatch(typeof(StorageSettingsClipboard), "CopyPasteGizmosFor")]
public static class StorageSettingsPatches_CopyPasteGizmosFor_Patches
{
	private static readonly Texture2D CopyIcon = ContentFinder<Texture2D>.Get("UI/Commands/CopySettings");
	private static readonly Texture2D PasteIcon = ContentFinder<Texture2D>.Get("UI/Commands/PasteSettings");

	public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> __result, StorageSettings s)
	{
		foreach (Gizmo g in __result) yield return g;
		if (s?.owner is not (ISlotGroupParent or StorageGroup)) yield break;
		object storage = LimitsClipboard.Owner(s.owner);
		if (storage == null) yield break;

		yield return new LimitsClipboardCommand
		{
			defaultLabel = "copyLimitsGizmoLabel".Translate(),
			defaultDesc = "copyLimitsGizmoDesc".Translate(),
			icon = CopyIcon,
			action = () =>
			{
				LimitsClipboard.Copy(storage);
				SoundDefOf.Tick_High.PlayOneShotOnCamera();
				Messages.Message("copyLimitsDone".Translate(LimitsClipboard.Count), MessageTypeDefOf.SilentInput, false);
			},
		};

		var paste = new LimitsClipboardCommand
		{
			defaultLabel = "pasteLimitsGizmoLabel".Translate(),
			defaultDesc = "pasteLimitsGizmoDesc".Translate(LimitsClipboard.Count),
			icon = PasteIcon,
			action = () =>
			{
				LimitsClipboard.PasteInto(storage);
				SoundDefOf.Tick_Low.PlayOneShotOnCamera();
			},
		};
		if (!LimitsClipboard.HasCopy) paste.Disable("pasteLimitsNothingCopied".Translate());
		yield return paste;
	}
}

/// <summary>The game's copy/paste icon with the Limits icon in its corner, so it reads "copy/paste limits".</summary>
public class LimitsClipboardCommand : Command_Action
{
	public override void DrawIcon(Rect rect, Material buttonMat, GizmoRenderParms parms)
	{
		base.DrawIcon(rect, buttonMat, parms);
		var corner = new Rect(rect.xMax - rect.width * 0.5f, rect.y + 2f, rect.width * 0.48f, rect.height * 0.48f);
		GUI.DrawTexture(corner, UI.LimitTextures.Gizmo);
	}
}
