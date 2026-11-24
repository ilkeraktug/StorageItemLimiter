using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;
using RimWorld;
using StorageItemLimiterMod.Source.Core.Mod;
using StorageItemLimiterMod.Source.Helpers;
using StorageItemLimiterMod.Source.Trackers.LimitTrackers;
using StorageItemLimiterTests.Framework;
using Verse;
using static StorageItemLimiterTests.Cases.Scenario;
using static StorageItemLimiterTests.Framework.Arena;

namespace StorageItemLimiterTests.Cases;

/// <summary>Edge cases found by reading the mod's code (2026-11-24).</summary>
public static class EdgeCaseTests
{
	static (Building_Storage a, Building_Storage b) TwoShelves()
	{
		Building_Storage a = Storage("Shelf", C(22, 24), StoragePriority.Important, Steel);
		Building_Storage b = Storage("Shelf", C(22, 27), StoragePriority.Important, Steel);
		return (a, b);
	}

	static void Link(Building_Storage a, Building_Storage b)
	{
		StorageGroup group = CurMap.storageGroups.NewGroup("siltest");
		group.InitFrom(a);
		StorageGroupUtility.SetStorageGroup(a, group);
		StorageGroupUtility.SetStorageGroup(b, group);
	}

	// ------------------------------------------------------------------ linking depends on what the player has selected

	[SilTest("linked.link_with_both_selected", About = "The real 'link' gizmo runs with the shelves selected; the mod's link patch reads Find.Selector.")]
	static IEnumerable<object> K1(TestContext t)
	{
		var (a, b) = TwoShelves();
		Limits.Set(a, Steel, 7);
		Find.Selector.ClearSelection();
		Find.Selector.Select(a, false, false);
		Find.Selector.Select(b, false, false);
		Link(a, b);
		yield return Wait.Ticks(1);
		t.ExpectEq(7, Limits.Get(b, Steel), "limit on B after linking it to limited A");
		Find.Selector.ClearSelection();
	}

	[SilTest("linked.unrelated_selected_shelf_untouched", PassesWithoutMod = true, About = "Link patch pastes into every SELECTED object; an unrelated selected shelf must not receive limits when other shelves get linked (gravship landing, other mods).")]
	static IEnumerable<object> K2(TestContext t)
	{
		var (a, b) = TwoShelves();
		Building_Storage x = Storage("Shelf", C(16, 30), StoragePriority.Important, Steel);
		Limits.Set(a, Steel, 7);
		Limits.Set(x, Steel, 3);
		Find.Selector.ClearSelection();
		Find.Selector.Select(x, false, false);
		Link(a, b);
		yield return Wait.Ticks(1);
		t.ExpectEq(3, Limits.Get(x, Steel), "limit on the selected but unrelated shelf X");
		Find.Selector.ClearSelection();
	}

	[SilTest("linked.share_off_does_not_copy_limits", PassesWithoutMod = true /* setting a limit goes through the mod's helper, which the control run keeps */, About = "Setting 'share limits when linked' = off: a limit set on A must stay on A.")]
	static IEnumerable<object> K3(TestContext t)
	{
		// The settings screen only offers "share" when linked shelves are not counted as one storage.
		StorageItemLimiterModSettings.bShouldCountThingsAsOneLinkedStorage = false;
		StorageItemLimiterModSettings.bShouldShareLimitSettingsWhenLinked = false;
		var (a, b) = TwoShelves();
		Link(a, b);
		Limits.Set(a, Steel, 10);
		yield return Wait.Ticks(1);
		t.ExpectEq(Limits.Unlimited, Limits.Get(b, Steel), "limit on linked B with sharing off");
	}

	[SilTest("linked.member_deconstructed_unselected")]
	static IEnumerable<object> K4(TestContext t)
	{
		var (a, b) = TwoShelves();
		Link(a, b);
		Limits.Set(a, Steel, 6);
		Find.Selector.ClearSelection();
		b.Destroy(DestroyMode.Deconstruct);
		yield return Wait.Ticks(1);
		t.ExpectEq(6, Limits.Get(a, Steel), "remaining shelf keeps the group limit");
		t.Expect(!StorageLimitTracker.ThingLimitsByStorage.ContainsKey(b), "tracker still holds the deconstructed member");
	}

	[SilTest("linked.clear_limits_clears_whole_group", PassesWithoutMod = true /* the clear logic is in the mod's helper, which the control run keeps */, About = "The 'clear limits' button on one linked shelf (shared limits).")]
	static IEnumerable<object> K5(TestContext t)
	{
		var (a, b) = TwoShelves();
		Link(a, b);
		Limits.Set(a, Steel, 6);
		LimitSystemHelper.RemoveLimitSettings(a);
		yield return Wait.Ticks(1);
		t.ExpectEq(Limits.Unlimited, Limits.Get(a, Steel), "cleared shelf A");
		t.ExpectEq(Limits.Unlimited, Limits.Get(b, Steel), "linked shelf B after clearing A");
	}

	[SilTest("clear_limits.zone_and_shelf")]
	static IEnumerable<object> K6(TestContext t)
	{
		Zone_Stockpile zone = Stockpile(R(22, 22, 3, 3), StoragePriority.Important, Steel);
		Building_Storage shelf = Storage("Shelf", C(16, 24), StoragePriority.Important, Steel);
		Limits.Set(zone, Steel, 0);
		Limits.Set(shelf, Steel, 0);
		Spawn(Steel, 20, C(2, 4));
		yield return Wait.Settle(() => Count(zone, Steel) * 1000 + Count(shelf, Steel));
		t.Require(Count(zone, Steel) + Count(shelf, Steel) == 0, "precondition: limit 0 is enforced before clearing");
		LimitSystemHelper.RemoveLimitSettings(zone);
		LimitSystemHelper.RemoveLimitSettings(shelf);
		SpawnRow(Steel, 2, 30, 2, 8);
		yield return Wait.Settle(() => Count(zone, Steel) * 1000 + Count(shelf, Steel));
		t.ExpectEq(80, Count(zone, Steel) + Count(shelf, Steel), "steel stored after clearing limit-0 settings");
	}

	// ------------------------------------------------------------------ zones

	[SilTest("zone.cut_in_half_keeps_limits", About = "Cutting a stockpile in two: 1.7 keeps one side (drops the other); every remaining part must keep the limit.")]
	static IEnumerable<object> Z1(TestContext t)
	{
		Zone_Stockpile zone = Stockpile(R(20, 22, 7, 3), StoragePriority.Important, Steel);
		Limits.Set(zone, Steel, 4);
		int before = zone.Cells.Count;
		foreach (IntVec3 c in R(23, 22, 1, 3)) zone.RemoveCell(c);
		zone.CheckContiguous();
		yield return Wait.Ticks(1);
		t.Info($"zone #{zone.ID}: {before} cells -> {zone.Cells.Count} cells, registered={CurMap.zoneManager.AllZones.Contains(zone)}; stockpiles now: " +
		       string.Join(", ", CurMap.zoneManager.AllZones.OfType<Zone_Stockpile>().Select(z => $"#{z.ID}({z.Cells.Count} cells @ {z.Cells.FirstOrDefault()})")));
		var parts = CurMap.zoneManager.AllZones.OfType<Zone_Stockpile>().Where(z => z.Cells.Any(c => R(20, 22, 7, 3).Contains(c))).ToList();
		t.Require(parts.Count >= 1, "test setup: no stockpile left after cutting it");
		foreach (Zone_Stockpile p in parts)
			t.ExpectEq(4, Limits.Get(p, Steel), $"limit on split part #{p.ID}");
		foreach (object o in ExpectEnforced(t, parts[0], Steel, 4, "remaining part")) yield return o;
	}

	[SilTest("zone.shelf_inside_stockpile_not_counted", About = "Zone count walks all zone cells; items on a shelf standing in the zone belong to the shelf, not the zone.")]
	static IEnumerable<object> Z2(TestContext t)
	{
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
		Building_Storage shelf = Storage("Shelf", C(22, 22), StoragePriority.Important, Steel);
		Spawn(Steel, 30, C(22, 22));
		yield return Wait.Ticks(30);
		t.Require(Count(shelf, Steel) == 30, $"test setup: 30 steel on the shelf (got {Count(shelf, Steel)})");
		Limits.Set(shelf, Steel, 30); // the shelf is full, so new steel must go to the stockpile's own cells
		Limits.Set(zone, Steel, 10);
		SpawnRow(Steel, 1, 50, 2, 8);
		yield return Wait.Settle(() => Count(zone, Steel));
		int zoneOnly = ThingsIn(zone).Where(x => x.def == Steel && x.Position.GetSlotGroup(CurMap)?.parent == zone).Sum(x => x.stackCount);
		t.ExpectEq(10, zoneOnly, "steel in the stockpile's own cells (shelf items must not use up the zone limit)");
	}

	[SilTest("multi.two_limited_same_priority", About = "Two limited stockpiles of equal priority, several haulers at once.")]
	static IEnumerable<object> M1(TestContext t)
	{
		UseHaulers(4);
		Zone_Stockpile a = Stockpile(R(20, 22, 3, 3), StoragePriority.Important, Steel);
		Zone_Stockpile b = Stockpile(R(25, 22, 3, 3), StoragePriority.Important, Steel);
		Zone_Stockpile overflow = Overflow(Steel);
		Limits.Set(a, Steel, 10);
		Limits.Set(b, Steel, 10);
		SpawnRow(Steel, 8, 20, 2, 8);
		yield return Wait.Settle(() => Count(a, Steel) * 10000 + Count(b, Steel) * 100 + Count(overflow, Steel));
		t.ExpectEq(10, Count(a, Steel), "stockpile A");
		t.ExpectEq(10, Count(b, Steel), "stockpile B");
		t.ExpectEq(140, Count(overflow, Steel), "overflow");
	}

	// ------------------------------------------------------------------ vanilla APIs other mods call (compat)

	static IEnumerable<object> FullLimitedZone(TestContext t, Action<Zone_Stockpile, Thing> check)
	{
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
		Limits.Set(zone, Steel, 10);
		Spawn(Steel, 10, C(22, 22));
		Thing loose = Spawn(Steel, 20, C(2, 8));
		loose.SetForbidden(true, false); // keep the hauler away; we only ask the API
		yield return Wait.Ticks(5);
		t.Require(Count(zone, Steel) == 10, "test setup: zone holds exactly its limit");
		check(zone, loose);
	}

	[SilTest("api.is_good_store_cell_respects_limit", About = "Pick Up And Haul & co. check cells with StoreUtility.IsGoodStoreCell; a full limited stockpile must say no.")]
	static IEnumerable<object> A1(TestContext t) => FullLimitedZone(t, (zone, loose) =>
	{
		IntVec3 empty = zone.Cells.First(c => c.GetFirstItem(CurMap) == null);
		t.Expect(!StoreUtility.IsGoodStoreCell(empty, CurMap, loose, Haulers[0], Faction.OfPlayer), "IsGoodStoreCell said yes to an empty cell of a full limited stockpile");
	});

	[SilTest("api.store_cell_in_specific_group_respects_limit", About = "TryFindBestBetterStoreCellForIn is used for 'take to specific stockpile' bills and by mods.")]
	static IEnumerable<object> A2(TestContext t) => FullLimitedZone(t, (zone, loose) =>
	{
		bool found = StoreUtility.TryFindBestBetterStoreCellForIn(loose, Haulers[0], CurMap, StoragePriority.Unstored, Faction.OfPlayer, zone.slotGroup, out IntVec3 cell, true);
		t.Expect(!found, $"TryFindBestBetterStoreCellForIn found {cell} in a full limited stockpile");
	});

	[SilTest("api.best_storage_respects_limit", About = "TryFindBestBetterStorageFor (cells + containers) is the entry point for most hauling.")]
	static IEnumerable<object> A3(TestContext t) => FullLimitedZone(t, (zone, loose) =>
	{
		bool found = StoreUtility.TryFindBestBetterStorageFor(loose, Haulers[0], CurMap, StoragePriority.Unstored, Faction.OfPlayer, out IntVec3 cell, out IHaulDestination dest, true);
		t.Expect(!found || dest != zone, $"TryFindBestBetterStorageFor picked the full limited stockpile (cell {cell})");
	});

	[SilTest("hauling.job_count_never_zero", PassesWithoutMod = true /* no limits without the mod, so the game never sizes a haul at 0 */, About = "Code review: the haul-size patch could set a haul of 0 (or fewer) items into a full limited storage. The count must stay >= 1; the delivery check keeps the limit.")]
	static IEnumerable<object> H1(TestContext t) => FullLimitedZone(t, (zone, loose) =>
	{
		IntVec3 empty = zone.Cells.First(c => c.GetFirstItem(CurMap) == null);
		Verse.AI.Job job = Verse.AI.HaulAIUtility.HaulToCellStorageJob(Haulers[0], loose, empty, false);
		t.Require(job != null, "test setup: no job made");
		t.Expect(job.count >= 1, $"haul job into a full limited stockpile has count {job.count}");
	});

	[SilTest("ui.limit_input_parsing", PassesWithoutMod = true /* only calls the window's parser, patches play no part */, About = "Code review: the limit window used int.Parse, so an empty box, \"5-\" or a huge number threw an exception.")]
	static IEnumerable<object> U1(TestContext t)
	{
		void Check(string input, bool ok, int expected)
		{
			bool parsed;
			int value;
			string error;
			try { parsed = StorageItemLimiterMod.Source.UI.SetLimitWindow.TryParseLimit(input, out value, out error); }
			catch (Exception e) { t.Expect(false, $"'{input}' threw {e.GetType().Name}"); return; }
			t.Expect(parsed == ok, $"'{input}': accepted={parsed}, expected {ok}");
			if (ok && parsed) t.ExpectEq(expected, value, $"'{input}' value");
			if (!ok) t.Expect(!string.IsNullOrEmpty(error), $"'{input}' rejected without a reason");
		}
		Check("", false, 0);
		Check("   ", false, 0);
		Check("5-", false, 0);
		Check("abc", false, 0);
		Check("1.5", false, 0);
		Check("99999999999", false, 0);
		Check("2147483647", false, 0);
		Check("0", true, 0);
		Check("12", true, 12);
		Check(" 12 ", true, 12);
		Check("-1", true, Limits.Unlimited);
		Check("-", true, Limits.Unlimited);
		Check("∞", true, Limits.Unlimited);
		yield break;
	}

	// ------------------------------------------------------------------ labels as keys

	[SilTest("labels.translation_keeps_limits", About = "Limits are keyed by the translated label. Simulate a language change by renaming the def.")]
	static IEnumerable<object> L1(TestContext t)
	{
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
		Zone_Stockpile overflow = Overflow(Steel);
		Limits.Set(zone, Steel, 10);
		string original = Steel.label;
		var cache = AccessTools.Field(typeof(Def), "cachedLabelCap");
		try
		{
			Steel.label = "stahl";
			cache.SetValue(Steel, Activator.CreateInstance(cache.FieldType));
			t.Info($"steel now labelled '{Steel.LabelCap}'");
			SpawnRow(Steel, 1, 75, 2, 8);
			yield return Wait.Settle(() => Count(zone, Steel) * 1000 + Count(overflow, Steel));
			t.ExpectEq(10, Count(zone, Steel), "steel stored after the language change");
		}
		finally
		{
			Steel.label = original;
			cache.SetValue(Steel, Activator.CreateInstance(cache.FieldType));
		}
	}

	[SilTest("labels.same_label_different_items", About = "Two different items with the same label share one limit key.")]
	static IEnumerable<object> L2(TestContext t)
	{
		var pairs = DefDatabase<ThingDef>.AllDefsListForReading
			.Where(d => d.category == ThingCategory.Item && d.EverStorable(false) && !d.MadeFromStuff && d.stackLimit > 1 && !d.IsCorpse && d.thingClass != typeof(MinifiedThing))
			.GroupBy(d => d.LabelCap.ToString().ToLowerInvariant())
			.Where(g => g.Count() > 1)
			.ToList();
		t.Info($"{pairs.Count} label collision(s) among stackable items: {string.Join("; ", pairs.Take(8).Select(g => g.Key + " = " + string.Join("/", g.Select(d => d.defName))))}");
		if (pairs.Count == 0) t.Skip("no two stackable items share a label in this mod list");
		ThingDef a = pairs[0].ElementAt(0), b = pairs[0].ElementAt(1);
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, a, b);
		Limits.Set(zone, a, 0);
		Spawn(b, Math.Min(10, b.stackLimit), C(2, 8));
		yield return Wait.Settle(() => Count(zone, b));
		t.ExpectEq(Math.Min(10, b.stackLimit), Count(zone, b), $"{b.defName} stored although only {a.defName} was limited to 0");
	}

	// ------------------------------------------------------------------ performance

	[SilTest("perf.store_cell_search_with_many_limits", PassesWithoutMod = true, About = "The mod replaces TryFindBestBetterStoreCellFor and scans cells to count items; colonies with many limited stockpiles call it constantly.")]
	static IEnumerable<object> P1(TestContext t)
	{
		ThingDef[] defs = { Steel, ThingDefOf.WoodLog, ThingDefOf.ComponentIndustrial, ThingDefOf.Plasteel, ThingDefOf.Silver };
		var zones = new List<Zone_Stockpile>();
		for (int i = 0; i < 6; i++)
			for (int j = 0; j < 5; j++)
			{
				Zone_Stockpile z = Stockpile(R(12 + i * 4, 12 + j * 4, 3, 3), StoragePriority.Important, defs);
				foreach (ThingDef d in defs) Limits.Set(z, d, 5);
				Spawn(defs[(i + j) % defs.Length], 5, C(12 + i * 4, 12 + j * 4));
				zones.Add(z);
			}
		Thing loose = Spawn(Steel, 30, C(2, 2));
		loose.SetForbidden(true, false);
		yield return Wait.Ticks(5);

		const int calls = 2000;
		var sw = Stopwatch.StartNew();
		for (int i = 0; i < calls; i++)
			StoreUtility.TryFindBestBetterStoreCellFor(loose, Haulers[0], CurMap, StoragePriority.Unstored, Faction.OfPlayer, out _, true);
		sw.Stop();
		double us = sw.Elapsed.TotalMilliseconds * 1000 / calls;
		t.Info($"{zones.Count} limited stockpiles x {defs.Length} limits: {us:F1} µs per TryFindBestBetterStoreCellFor");
		t.Expect(us < 200, $"store-cell search too slow: {us:F0} µs per call (budget 200 µs)");
	}
}
