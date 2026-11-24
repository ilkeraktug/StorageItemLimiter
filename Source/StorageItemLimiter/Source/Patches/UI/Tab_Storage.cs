using System;
using HarmonyLib;
using RimWorld;
using StorageItemLimiterMod.Source.Core.Mod;
using StorageItemLimiterMod.Source.Helpers;
using StorageItemLimiterMod.Source.UI;
using UnityEngine;
using Verse;

namespace StorageItemLimiterMod.Source.Patches.UI;

/// <summary>
/// While a storage tab draws, remembers which stockpile or storage building it shows, so item rows and the
/// "clear limits" button act on that storage (not on whatever happens to be selected first).
/// </summary>
[HarmonyPatch(typeof(ITab_Storage), "FillTab")]
public static class ITab_Storage_FillTab_Patch
{
	public static ISlotGroupParent Current;

	private static readonly Func<ITab_Storage, IStoreSettingsParent> selStoreSettingsParent =
		AccessTools.MethodDelegate<Func<ITab_Storage, IStoreSettingsParent>>(AccessTools.PropertyGetter(typeof(ITab_Storage), "SelStoreSettingsParent"));

	public static void Prefix(ITab_Storage __instance)
	{
		Current = StorageOf(selStoreSettingsParent(__instance));
	}

	public static ISlotGroupParent StorageOf(IStoreSettingsParent parent)
	{
		switch (parent)
		{
			case Zone_Stockpile zone: return zone;
			case Building_Storage building: return building;
			case StorageGroup group:
				foreach (IStorageGroupMember member in group.members)
					if (member is Building_Storage b) return b;
				return null;
			default: return null;
		}
	}

	public static void Postfix()
	{
		if (Current == null || !StorageItemLimiterModSettings.bShowClearLimitSettingsButton) return;
		ISlotGroupParent storage = Current;

		var rect = new Rect(180f, 10f, 95f, 29f);
		using (new TextBlock(GameFont.Tiny))
		{
			if (!Widgets.ButtonText(rect, StringHTMLHelper.GetColoredString((string)"clearItemLimitsLabel".Translate("\n"), HTMLColors.Red)))
				return;
		}

		if (!StorageItemLimiterModSettings.bShowWarningWhenClearLimitSettingsClicked)
		{
			LimitSystemHelper.RemoveLimitSettings(storage);
			return;
		}

		string name = storage is Zone zone ? zone.label : (storage as Thing)?.Label ?? "";
		string warning = (string)"clearItemLimitsWarningLabel".Translate() +
		                 StringHTMLHelper.GetColoredString(StringHTMLHelper.RemoveDigits(name), HTMLColors.Cyan);
		Find.WindowStack.Add(new Dialog_ClearLimitSettingsWarning(warning,
			StringHTMLHelper.GetColoredString("clearItemLimitsWarningYesButton".Translate(), HTMLColors.Red, true),
			"clearItemLimitsWarningTip".Translate(),
			() => LimitSystemHelper.RemoveLimitSettings(storage)));
	}

	public static void Finalizer() => Current = null;
}
