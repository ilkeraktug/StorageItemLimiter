using System.Collections.Generic;
using System.Linq;
using RimWorld;
using StorageItemLimiterTests.Framework;
using Verse;
using static StorageItemLimiterTests.Cases.Scenario;
using static StorageItemLimiterTests.Framework.Arena;

namespace StorageItemLimiterTests.Cases;

/// <summary>
/// Not a test: a scene to look at the mod by hand. Runs only when named ("demo."), e.g. Tests/open-demo.bat,
/// which keeps the game open afterwards.
/// </summary>
public static class DemoTests
{
	[SilTest("demo.storage_scene", PassesWithoutMod = true, About = "Stockpiles and shelves with limits, loose items, three haulers. For looking at the UI by hand.")]
	static IEnumerable<object> Scene(TestContext t)
	{
		ThingDef wood = ThingDefOf.WoodLog, components = ThingDefOf.ComponentIndustrial, plasteel = ThingDefOf.Plasteel,
			silver = ThingDefOf.Silver, meal = ThingDefOf.MealSimple;
		UseHaulers(3);

		// Stockpile with limits: steel 50, wood 30 (components unlimited).
		Zone_Stockpile limited = Stockpile(R(4, 24, 6, 6), StoragePriority.Important, Steel, wood, components);
		limited.label = "Limited stockpile";
		Limits.Set(limited, Steel, 50);
		Limits.Set(limited, wood, 30);

		// Single shelf: components 10, plasteel 25.
		Building_Storage shelf = Storage("Shelf", C(14, 26), StoragePriority.Important, components, plasteel);
		Limits.Set(shelf, components, 10);
		Limits.Set(shelf, plasteel, 25);

		// Two linked shelves sharing one limit: simple meals 8 (counted together).
		Building_Storage linkedA = Storage("Shelf", C(20, 26), StoragePriority.Important, meal);
		Building_Storage linkedB = Storage("Shelf", C(20, 28), StoragePriority.Important, meal);
		StorageGroup group = CurMap.storageGroups.NewGroup("Linked meal shelves");
		group.InitFrom(linkedA);
		StorageGroupUtility.SetStorageGroup(linkedA, group);
		StorageGroupUtility.SetStorageGroup(linkedB, group);
		Limits.Set(linkedA, meal, 8);

		// Stockpile already over its limit: 200 silver stored, limit lowered to 50 -> the extra gets hauled out.
		Zone_Stockpile overLimit = Stockpile(R(4, 4, 4, 4), StoragePriority.Important, silver);
		overLimit.label = "Over-limit stockpile (silver 50)";
		Spawn(silver, 200, C(4, 4));

		// Low-priority overflow that takes everything else.
		Zone_Stockpile overflow = Stockpile(R(30, 24, 7, 7), StoragePriority.Low, Steel, wood, components, plasteel, silver, meal);
		overflow.label = "Overflow (no limits)";

		// Loose items to haul.
		SpawnRow(Steel, 3, 75, 12, 8);
		SpawnRow(wood, 2, 75, 12, 11);
		Spawn(components, 30, C(18, 8));
		Spawn(plasteel, 60, C(20, 8));
		Spawn(meal, 20, C(22, 8));

		yield return Wait.Ticks(2);
		Limits.Set(overLimit, silver, 50);

		Find.Selector.ClearSelection();
		Find.Selector.Select(shelf, false, false);
		RimWorld.InspectPaneUtility.OpenTab(typeof(StorageItemLimiterMod.Source.UI.ITab_Limits));
		Find.CameraDriver.JumpToCurrentMapLoc(C(18, 18));
		t.Info("scene ready: limited stockpile, shelf (Limits tab open), linked shelves, over-limit stockpile, overflow; 3 haulers");
	}

	[SilTest("demo.add_limits_window", PassesWithoutMod = true, About = "The storage scene with the 'Add limits' picker open on the stockpile.")]
	static IEnumerable<object> Picker(TestContext t)
	{
		foreach (object o in Scene(t)) yield return o;
		Zone_Stockpile zone = CurMap.zoneManager.AllZones.OfType<Zone_Stockpile>().First(z => z.label == "Limited stockpile");
		Find.Selector.ClearSelection();
		Find.Selector.Select(zone, false, false);
		Find.WindowStack.Add(new StorageItemLimiterMod.Source.UI.AddLimitsWindow(zone));
	}

	[SilTest("demo.storage_tab", PassesWithoutMod = true, About = "The storage scene with the shelf's Storage tab open (limit tags on item rows).")]
	static IEnumerable<object> StorageTab(TestContext t)
	{
		foreach (object o in Scene(t)) yield return o;
		RimWorld.InspectPaneUtility.OpenTab(typeof(ITab_Storage));
	}

	[SilTest("demo.screenshots", PassesWithoutMod = false, About = "The storage scene plus a stockpile with 24 limits; saves screenshots of the overlay, badges, Limits tabs and the Set limits window to SILTests/shots.")]
	static IEnumerable<object> Shots(TestContext t)
	{
		foreach (object o in Scene(t)) yield return o;
		ThingDef wood = ThingDefOf.WoodLog;

		// A stockpile with 24 limits, 2 of them over.
		var many = DefDatabase<ThingDef>.AllDefsListForReading
			.Where(d => d.EverStorable(false) && d.category == ThingCategory.Item && d.FirstThingCategory != null && !d.IsCorpse && d != Steel && d != wood)
			.OrderBy(d => d.defName).Take(22).ToList();
		Zone_Stockpile big = Stockpile(R(4, 14, 6, 6), StoragePriority.Critical, many.Concat(new[] { Steel, wood }).ToArray());
		big.label = "Big stockpile (24 limits)";
		StorageItemLimiterMod.Source.Core.Mod.StorageItemLimiterModSettings.bHaulExtraOut = false; // keep it over its limits for the pictures
		Spawn(Steel, 75, C(4, 14));
		Spawn(wood, 60, C(5, 14));
		yield return Wait.Ticks(2);
		StorageItemLimiterMod.Source.Helpers.LimitSystemHelper.SetLimits(big, many, 25);
		Limits.Set(big, Steel, 50);
		Limits.Set(big, wood, 30);
		Find.TickManager.Pause();

		string dir = System.IO.Path.Combine(TestRunner.OutputDir, "shots");
		System.IO.Directory.CreateDirectory(dir);
		KeepModWindows = true;
		Find.CameraDriver.JumpToCurrentMapLoc(C(14, 20));

		// 2. Overlay off, a storage selected: red "!" on over-limit storages only.
		StorageItemLimiterMod.Source.Core.Mod.StorageItemLimiterModSettings.bShowLimitsOverlay = false;
		Building_Storage shelf = CurMap.listerBuildings.AllBuildingsColonistOfClass<Building_Storage>().First(b => b.Position == C(14, 26));
		Find.Selector.Select(shelf, false, false);
		foreach (object o in Shot(dir, "2_badges")) yield return o;

		// 3. The big stockpile's Limits tab (grouped).
		Find.Selector.ClearSelection();
		Find.Selector.Select(big, false, false);
		RimWorld.InspectPaneUtility.OpenTab(typeof(StorageItemLimiterMod.Source.UI.ITab_Limits));
		foreach (object o in Shot(dir, "3_tab_grouped")) yield return o;

		// 4. A linked shelf's Limits tab (strip).
		Building_Storage linked = CurMap.listerBuildings.AllBuildingsColonistOfClass<Building_Storage>().First(b => b.Position == C(20, 26));
		Find.Selector.ClearSelection();
		Find.Selector.Select(linked, false, false);
		RimWorld.InspectPaneUtility.OpenTab(typeof(StorageItemLimiterMod.Source.UI.ITab_Limits));
		foreach (object o in Shot(dir, "4_tab_linked")) yield return o;

		// 5. The Set limits window on the limited stockpile, a few boxes edited and rows ticked.
		Zone_Stockpile zone = CurMap.zoneManager.AllZones.OfType<Zone_Stockpile>().First(z => z.label == "Limited stockpile");
		Find.Selector.ClearSelection();
		Find.Selector.Select(zone, false, false);
		var w = new StorageItemLimiterMod.Source.UI.AddLimitsWindow(zone) { forcePause = false };
		w.Tick(ThingDefOf.ComponentIndustrial);
		w.Tick(ThingDefOf.Plasteel);
		w.SetText(ThingDefOf.ComponentIndustrial, "40");
		Find.WindowStack.Add(w);
		foreach (object o in Shot(dir, "5_set_limits")) yield return o;

		// 6. Saving limits on items the stockpile doesn't allow: the "Not allowed" dialog.
		foreach (ThingDef d in DefDatabase<ThingDef>.AllDefsListForReading
			         .Where(d => w.Lists(d) && !zone.settings.filter.Allows(d) && d.IsIngestible).Take(5))
			w.SetText(d, "10");
		w.Save();
		foreach (object o in Shot(dir, "6_not_allowed")) yield return o;
		Find.WindowStack.TryRemove(typeof(StorageItemLimiterMod.Source.UI.AllowItemsDialog), false);
		w.Close(false);

		// 1. Overlay on, nothing selected (taken last, so the big stockpile's label is there).
		StorageItemLimiterMod.Source.Core.Mod.StorageItemLimiterModSettings.bShowLimitsOverlay = true;
		Find.Selector.ClearSelection();
		foreach (object o in Shot(dir, "1_overlay")) yield return o;
		StorageItemLimiterMod.Source.Core.Mod.StorageItemLimiterModSettings.bShowLimitsOverlay = false;
		StorageItemLimiterMod.Source.Core.Mod.StorageItemLimiterModSettings.bHaulExtraOut = true;
		t.Info("screenshots in " + dir);
	}

	static IEnumerable<object> Shot(string dir, string name)
	{
		yield return Wait.DrawnFrames(40);
		UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, name + ".png"));
		yield return Wait.DrawnFrames(5);
	}
}
