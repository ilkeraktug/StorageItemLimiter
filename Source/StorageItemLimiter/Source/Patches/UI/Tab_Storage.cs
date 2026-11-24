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
/// While a storage tab draws, remembers which stockpile or storage building it shows, so item rows act on that
/// storage (not on whatever happens to be selected first). "Clear all" moved to the Limits tab.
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

	public static void Finalizer() => Current = null;
}
