using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using StorageItemLimiterMod.Source.Core.Mod;
using StorageItemLimiterMod.Source.Helpers;
using StorageItemLimiterMod.Source.UI;
using UnityEngine;
using Verse;

namespace StorageItemLimiterMod.Source.Patches.UI;

/// <summary>
/// Adds the Limits tab to every storage building that has a Storage tab (vanilla, DLC, Adaptive Storage and other
/// mods' shelves), right after it.
/// </summary>
[StaticConstructorOnStartup]
public static class LimitsTabInjector
{
	public static readonly List<ThingDef> Patched = new();

	static LimitsTabInjector()
	{
		InspectTabBase shared = InspectTabManager.GetSharedInstance(typeof(ITab_Limits));
		foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
		{
			if (def.thingClass == null || !typeof(Building_Storage).IsAssignableFrom(def.thingClass)) continue;
			if (def.inspectorTabs == null || def.inspectorTabs.Contains(typeof(ITab_Limits))) continue;
			int storageTab = def.inspectorTabs.FindIndex(t => typeof(ITab_Storage).IsAssignableFrom(t));
			if (storageTab < 0) continue;
			def.inspectorTabs.Insert(storageTab + 1, typeof(ITab_Limits));
			if (def.inspectorTabsResolved != null && !def.inspectorTabsResolved.Contains(shared))
			{
				int resolved = def.inspectorTabsResolved.FindIndex(t => t is ITab_Storage);
				def.inspectorTabsResolved.Insert(resolved < 0 ? def.inspectorTabsResolved.Count : resolved + 1, shared);
			}
			Patched.Add(def);
		}
	}
}

[HarmonyPatch(typeof(Zone_Stockpile), nameof(Zone_Stockpile.GetInspectTabs))]
public static class Zone_Stockpile_GetInspectTabs_Patch
{
	public static IEnumerable<InspectTabBase> Postfix(IEnumerable<InspectTabBase> tabs)
	{
		bool added = false;
		foreach (InspectTabBase tab in tabs)
		{
			yield return tab;
			if (!added && tab is ITab_Storage)
			{
				added = true;
				yield return InspectTabManager.GetSharedInstance(typeof(ITab_Limits));
			}
		}
		if (!added) yield return InspectTabManager.GetSharedInstance(typeof(ITab_Limits));
	}
}

/// <summary>"Limits (n)" button on every selected stockpile and storage building: opens the Limits tab.</summary>
[HarmonyPatch]
public static class LimitsGizmoPatches
{
	[HarmonyPostfix, HarmonyPatch(typeof(Building_Storage), nameof(Building_Storage.GetGizmos))]
	public static IEnumerable<Gizmo> BuildingGizmos(IEnumerable<Gizmo> __result, Building_Storage __instance) => Append(__result, __instance);

	[HarmonyPostfix, HarmonyPatch(typeof(Zone_Stockpile), nameof(Zone_Stockpile.GetGizmos))]
	public static IEnumerable<Gizmo> ZoneGizmos(IEnumerable<Gizmo> __result, Zone_Stockpile __instance) => Append(__result, __instance);

	private static IEnumerable<Gizmo> Append(IEnumerable<Gizmo> gizmos, ISlotGroupParent storage)
	{
		foreach (Gizmo g in gizmos) yield return g;
		if (storage is Thing { Faction: { } faction } && faction != Faction.OfPlayer) yield break;
		yield return MakeGizmo(storage);
		if (!StorageItemLimiterModSettings.bHaulExtraOut && LimitEngine.OverLimit(storage).Count > 0)
			yield return MakeHaulOutGizmo(storage);
	}

	private static readonly Texture2D HaulIcon = ContentFinder<Texture2D>.Get("UI/Designators/Haul");

	/// <summary>"Haul extra out": shown on a storage over its limit while the setting "haul extra items out" is
	/// off. Colonists take the extra out once.</summary>
	public static Command_Action MakeHaulOutGizmo(ISlotGroupParent storage)
	{
		var cmd = new Command_Action
		{
			defaultLabel = "haulExtraOutGizmoLabel".Translate(),
			defaultDesc = "haulExtraOutGizmoDesc".Translate(),
			icon = HaulIcon,
			action = () => LimitEngine.HaulExtraOutOnce(storage),
		};
		if (LimitEngine.HaulingExtraOut(storage)) cmd.Disable("haulExtraOutGizmoBusy".Translate());
		return cmd;
	}

	public static Command_Action MakeGizmo(ISlotGroupParent storage)
	{
		int count = LimitSystemHelper.LimitsOf(storage).Count;
		return new Command_Action
		{
			defaultLabel = count > 0 ? "limitsGizmoLabelCount".Translate(count) : "limitsGizmoLabel".Translate(),
			defaultDesc = "limitsGizmoDesc".Translate(),
			icon = LimitTextures.Gizmo,
			action = () => InspectPaneUtility.OpenTab(typeof(ITab_Limits)),
		};
	}
}

/// <summary>Info box line: "Limits: Steel 50/50, Wood 12/30 +2", so a storage's limits are never forgotten.</summary>
[HarmonyPatch]
public static class LimitsInspectStringPatches
{
	private const int MaxShown = 3;

	[HarmonyPostfix, HarmonyPatch(typeof(Building_Storage), nameof(Building_Storage.GetInspectString))]
	public static void BuildingString(ref string __result, Building_Storage __instance) => __result = Append(__result, __instance);

	[HarmonyPostfix, HarmonyPatch(typeof(Zone), nameof(Zone.GetInspectString))]
	public static void ZoneString(ref string __result, Verse.Zone __instance)
	{
		if (__instance is Zone_Stockpile stockpile) __result = Append(__result, stockpile);
	}

	public static string Line(ISlotGroupParent storage)
	{
		List<(ThingDef def, int limit)> limits = LimitSystemHelper.LimitsOf(storage);
		if (limits.Count == 0) return null;
		var parts = limits
			.Select(l => (l.def, l.limit, stored: LimitEngine.StoredCount(storage, l.def)))
			.OrderByDescending(l => l.stored > l.limit)
			.Take(MaxShown)
			.Select(l =>
			{
				string part = $"{l.def.LabelCap} {l.stored}/{l.limit}";
				return l.stored > l.limit ? part.Colorize(ColorLibrary.RedReadable) : part;
			});
		string line = "limitsInspectLine".Translate() + string.Join(", ", parts);
		if (limits.Count > MaxShown) line += " " + "limitsOverlayMore".Translate(limits.Count - MaxShown);
		return line;
	}

	private static string Append(string text, ISlotGroupParent storage)
	{
		string line = Line(storage);
		if (line == null) return text;
		return text.NullOrEmpty() ? line : text.TrimEnd() + "\n" + line;
	}
}
