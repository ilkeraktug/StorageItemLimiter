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
		StorageItemLimiterTests.Framework.Arena.OnGui = StorageItemLimiterMod.Source.Patches.UI.MouseHint.Show;
	}
}
