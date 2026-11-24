using System.Collections.Generic;
using System.Linq;
using RimWorld;
using StorageItemLimiterTests.Framework;
using Verse;
using static StorageItemLimiterTests.Cases.Scenario;
using static StorageItemLimiterTests.Framework.Arena;

namespace StorageItemLimiterTests.Cases;

/// <summary>
/// Saves with known limits, used by persistence.* conversion tests.
/// "fixture." tests only run when asked for explicitly: Tests/run-tests.sh --make-fixtures
/// </summary>
public static class FixtureTests
{
	// Layout shared with the tests that load the fixture (positions relative to the arena).
	public static CellRect ZoneA => R(22, 22, 4, 4);   // Steel 12, Assault rifle 2
	public static IntVec3 ShelfPos => C(16, 24);        // Steel 7
	public static IntVec3 LinkedA => C(10, 24);         // linked pair, Steel 5
	public static IntVec3 LinkedB => C(10, 27);
	public static CellRect ZoneB => R(22, 30, 3, 3);   // Simple meal 3, Cow meat 4 (multi-word labels)

	public const string LabelFormatSave = "siltest_fixture_labels";

	[SilTest("fixture.label_format_save", About = "Written by the label-keyed mod version (before the switch to item IDs). Keep the file; it cannot be recreated once the format changed.")]
	static IEnumerable<object> MakeLabelFormatSave(TestContext t)
	{
		ThingDef rifle = Def("Gun_AssaultRifle"), cow = Def("Meat_Cow"), meal = ThingDefOf.MealSimple;

		Zone_Stockpile zoneA = Stockpile(ZoneA, StoragePriority.Important, Steel, rifle);
		Limits.Set(zoneA, Steel, 12);
		Limits.Set(zoneA, rifle, 2);

		Building_Storage shelf = Storage("Shelf", ShelfPos, StoragePriority.Important, Steel);
		Limits.Set(shelf, Steel, 7);

		Building_Storage a = Storage("Shelf", LinkedA, StoragePriority.Important, Steel);
		Building_Storage b = Storage("Shelf", LinkedB, StoragePriority.Important, Steel);
		StorageGroup group = CurMap.storageGroups.NewGroup("siltest");
		group.InitFrom(a);
		StorageGroupUtility.SetStorageGroup(a, group);
		StorageGroupUtility.SetStorageGroup(b, group);
		Limits.Set(a, Steel, 5);

		Zone_Stockpile zoneB = Stockpile(ZoneB, StoragePriority.Important, meal, cow);
		Limits.Set(zoneB, meal, 3);
		Limits.Set(zoneB, cow, 4);

		t.Info("limit keys written: " + string.Join(", ", new object[] { zoneA, shelf, a, zoneB }.SelectMany(s => KeysOf(s)).Distinct()));
		GameDataSaveLoader.SaveGame(LabelFormatSave);
		yield return Wait.Frames(5);
		t.Info($"saved '{LabelFormatSave}'");
	}

	static IEnumerable<string> KeysOf(object storage) => storage switch
	{
		Zone_Stockpile z => StorageItemLimiterMod.Source.Trackers.LimitTrackers.StorageLimitTracker.ThingLimitsByZone.TryGetValue(z.ID, out var d) ? d.m_DataHolder.Keys : Enumerable.Empty<string>(),
		Building_Storage b => StorageItemLimiterMod.Source.Trackers.LimitTrackers.StorageLimitTracker.ThingLimitsByStorage.TryGetValue(b, out var d) ? d.m_DataHolder.Keys : Enumerable.Empty<string>(),
		_ => Enumerable.Empty<string>(),
	};
}
