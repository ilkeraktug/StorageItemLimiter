using System.Collections.Generic;
using System.Linq;
using RimWorld;
using StorageItemLimiterMod.Source.Helpers;
using StorageItemLimiterMod.Source.Trackers.LimitTrackers;
using StorageItemLimiterTests.Framework;
using Verse;
using static StorageItemLimiterTests.Cases.Scenario;
using static StorageItemLimiterTests.Framework.Arena;

namespace StorageItemLimiterTests.Cases;

/// <summary>Creating, deleting, moving, copying storages; save / load.</summary>
public static class LifecycleTests
{
	[SilTest("lifecycle.zone_delete_forgets_limits", About = "Deleted zone's limits must not stay in the static tracker (they'd attach to a future zone / other save).")]
	static IEnumerable<object> Z1(TestContext t)
	{
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
		int id = zone.ID;
		Limits.Set(zone, Steel, 4);
		zone.Delete();
		yield return Wait.Ticks(1);
		t.Expect(!StorageLimitTracker.ThingLimitsByZone.ContainsKey(id), $"tracker still holds limits for deleted zone #{id}");
	}

	[SilTest("lifecycle.zone_resize_keeps_limits")]
	static IEnumerable<object> Z2(TestContext t)
	{
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
		Limits.Set(zone, Steel, 4);
		foreach (IntVec3 c in R(26, 22, 2, 4)) zone.AddCell(c);
		zone.RemoveCell(C(22, 22));
		yield return Wait.Ticks(1);
		t.ExpectEq(4, Limits.Get(zone, Steel), "limit after growing and shrinking the zone");
		foreach (object o in ExpectEnforced(t, zone, Steel, 4, "resized zone")) yield return o;
	}

	[SilTest("lifecycle.shelf_deconstruct_forgets_limits")]
	static IEnumerable<object> B1(TestContext t)
	{
		Building_Storage shelf = Storage("Shelf", C(22, 24), StoragePriority.Important, Steel);
		Limits.Set(shelf, Steel, 4);
		shelf.Destroy(DestroyMode.Deconstruct);
		yield return Wait.Ticks(1);
		t.Expect(!StorageLimitTracker.ThingLimitsByStorage.ContainsKey(shelf), "tracker still holds the destroyed shelf");
	}

	[SilTest("lifecycle.shelf_reinstall_keeps_limits", About = "Uninstall + reinstall (or minify mods) should keep limits like vanilla keeps the filter.")]
	static IEnumerable<object> B2(TestContext t)
	{
		Building_Storage shelf = Storage("Shelf", C(22, 24), StoragePriority.Important, Steel);
		Limits.Set(shelf, Steel, 4);
		MinifiedThing package = MinifyUtility.Uninstall(shelf);
		yield return Wait.Ticks(1);
		t.Require(package != null, "uninstall produced no package");
		Thing inner = package.InnerThing;
		package.GetDirectlyHeldThings().Remove(inner);
		package.Destroy();
		GenSpawn.Spawn(inner, C(16, 24), CurMap, Rot4.North);
		yield return Wait.Ticks(1);
		t.ExpectEq(4, Limits.Get((Building_Storage)inner, Steel), "limit after reinstalling the shelf");
		t.Expect(((Building_Storage)inner).settings.filter.Allows(Steel), "vanilla filter kept (sanity)");
		foreach (object o in ExpectEnforced(t, (Building_Storage)inner, Steel, 4, "reinstalled shelf")) yield return o;
	}

	[SilTest("lifecycle.copy_paste_zone_limits", PassesWithoutMod = true /* calls the clipboard directly; ui.copy_paste_limits_gizmos covers the buttons */)]
	static IEnumerable<object> C1(TestContext t)
	{
		Zone_Stockpile a = Stockpile(R(22, 22, 3, 3), StoragePriority.Important, Steel);
		Zone_Stockpile b = Stockpile(R(22, 27, 3, 3), StoragePriority.Important, Steel);
		Limits.Set(a, Steel, 6);
		LimitsClipboard.Copy(a);
		LimitsClipboard.PasteInto(b);
		yield return Wait.Ticks(1);
		t.ExpectEq(6, Limits.Get(b, Steel), "pasted limit");
		Limits.Set(a, Steel, 2);
		t.ExpectEq(6, Limits.Get(b, Steel), "pasted zone must not change when the source changes later (shared dictionary)");
		Limits.Set(b, Steel, 9);
		t.ExpectEq(2, Limits.Get(a, Steel), "source must not change when the pasted zone changes");
	}

	[SilTest("lifecycle.copy_paste_shelf_limits", PassesWithoutMod = true /* calls the clipboard directly; ui.copy_paste_limits_gizmos covers the buttons */)]
	static IEnumerable<object> C2(TestContext t)
	{
		Building_Storage a = Storage("Shelf", C(22, 24), StoragePriority.Important, Steel);
		Building_Storage b = Storage("Shelf", C(22, 28), StoragePriority.Important, Steel);
		Limits.Set(a, Steel, 6);
		LimitsClipboard.Copy(a);
		LimitsClipboard.PasteInto(b);
		yield return Wait.Ticks(1);
		t.ExpectEq(6, Limits.Get(b, Steel), "pasted limit");
		Limits.Set(a, Steel, 2);
		t.ExpectEq(6, Limits.Get(b, Steel), "pasted shelf must not change when the source changes later");
	}

	[SilTest("lifecycle.copy_paste_zone_to_shelf", PassesWithoutMod = true /* calls the clipboard directly; ui.copy_paste_limits_gizmos covers the buttons */)]
	static IEnumerable<object> C3(TestContext t)
	{
		Zone_Stockpile a = Stockpile(R(22, 22, 3, 3), StoragePriority.Important, Steel);
		Building_Storage b = Storage("Shelf", C(16, 24), StoragePriority.Important, Steel);
		Limits.Set(a, Steel, 6);
		LimitsClipboard.Copy(a);
		LimitsClipboard.PasteInto(b);
		yield return Wait.Ticks(1);
		t.ExpectEq(6, Limits.Get(b, Steel), "limit pasted from a stockpile onto a shelf");
	}

	[SilTest("lifecycle.paste_limits_replaces", PassesWithoutMod = true /* calls the clipboard directly; ui.copy_paste_limits_gizmos covers the buttons */, About = "Paste limits replaces the target's limits (its own extra limits go) and leaves what it allows alone.")]
	static IEnumerable<object> C4(TestContext t)
	{
		Zone_Stockpile a = Stockpile(R(22, 22, 3, 3), StoragePriority.Important, Steel);
		Zone_Stockpile b = Stockpile(R(22, 27, 3, 3), StoragePriority.Important, Steel, ThingDefOf.WoodLog);
		Limits.Set(a, Steel, 6);
		Limits.Set(b, Steel, 1);
		Limits.Set(b, ThingDefOf.WoodLog, 5);
		LimitsClipboard.Copy(a);
		LimitsClipboard.PasteInto(b);
		yield return Wait.Ticks(1);
		t.ExpectEq(6, Limits.Get(b, Steel), "pasted limit replaces the target's own");
		t.ExpectEq(Limits.Unlimited, Limits.Get(b, ThingDefOf.WoodLog), "the target's other limit is gone (replace, not add)");
		t.Expect(b.settings.filter.Allows(ThingDefOf.WoodLog), "what the target allows is unchanged");
	}

	[SilTest("lifecycle.game_paste_leaves_limits", PassesWithoutMod = true, About = "The game's Copy/Paste settings copy only what is allowed; limits move only with Copy/Paste limits.")]
	static IEnumerable<object> C5(TestContext t)
	{
		Zone_Stockpile a = Stockpile(R(22, 22, 3, 3), StoragePriority.Important, Steel);
		Zone_Stockpile b = Stockpile(R(22, 27, 3, 3), StoragePriority.Important, Steel);
		Limits.Set(a, Steel, 6);
		StorageSettingsClipboard.Copy(a.settings);
		StorageSettingsClipboard.PasteInto(b.settings);
		yield return Wait.Ticks(1);
		t.ExpectEq(Limits.Unlimited, Limits.Get(b, Steel), "game paste must not copy limits");
	}

	[SilTest("lifecycle.paste_limits_linked_group", PassesWithoutMod = true /* calls the clipboard directly; ui.copy_paste_limits_gizmos covers the buttons */, About = "Pasting limits onto a linked shelf that shares limits sets them on the whole group.")]
	static IEnumerable<object> C6(TestContext t)
	{
		Zone_Stockpile a = Stockpile(R(22, 22, 3, 3), StoragePriority.Important, Steel);
		Building_Storage s1 = Storage("Shelf", C(14, 24), StoragePriority.Important, Steel);
		Building_Storage s2 = Storage("Shelf", C(14, 28), StoragePriority.Important, Steel);
		StorageGroup group = CurMap.storageGroups.NewGroup("siltest");
		group.InitFrom(s1);
		StorageGroupUtility.SetStorageGroup(s1, group);
		StorageGroupUtility.SetStorageGroup(s2, group);
		Limits.Set(a, Steel, 7);
		LimitsClipboard.Copy(a);
		LimitsClipboard.PasteInto(s2);
		yield return Wait.Ticks(1);
		t.ExpectEq(7, Limits.Get(s1, Steel), "linked shelf 1");
		t.ExpectEq(7, Limits.Get(s2, Steel), "linked shelf 2");
	}

	// ------------------------------------------------------------------ save / load

	internal static IEnumerable<object> SaveAndLoad(TestContext t, string file, bool loadOnly = false)
	{
		Game old = Current.Game;
		if (!loadOnly)
		{
			GameDataSaveLoader.SaveGame(file);
			yield return Wait.Frames(5);
		}
		GameDataSaveLoader.LoadGame(file);
		yield return Wait.NewGame(old);
		Bind();
		t.Info($"loaded '{file}'");
	}

	[SilTest("persistence.save_load_keeps_limits")]
	static IEnumerable<object> P1(TestContext t)
	{
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
		Building_Storage shelf = Storage("Shelf", C(16, 24), StoragePriority.Important, Steel);
		int zoneId = zone.ID;
		IntVec3 shelfPos = shelf.Position;
		Limits.Set(zone, Steel, 12);
		Limits.Set(shelf, Steel, 7);

		foreach (object o in SaveAndLoad(t, "siltest_limits")) yield return o;

		Zone_Stockpile zone2 = CurMap.zoneManager.AllZones.OfType<Zone_Stockpile>().FirstOrDefault(z => z.ID == zoneId);
		Building_Storage shelf2 = CurMap.thingGrid.ThingAt<Building_Storage>(shelfPos);
		t.Require(zone2 != null && shelf2 != null, "zone/shelf missing after load");
		t.ExpectEq(12, Limits.Get(zone2, Steel), "stockpile limit after load");
		t.ExpectEq(7, Limits.Get(shelf2, Steel), "shelf limit after load");

		UseHaulers(1); // races are covered by *.concurrent_haulers
		SpawnRow(Steel, 2, 75, 2, 8);
		yield return Wait.Settle(() => Count(zone2, Steel) * 1000 + Count(shelf2, Steel));
		t.ExpectEq(12, Count(zone2, Steel), "steel hauled into stockpile after load");
		t.ExpectEq(7, Count(shelf2, Steel), "steel hauled onto shelf after load");
	}

	[SilTest("persistence.limits_do_not_leak_into_other_save", PassesWithoutMod = true /* per-game limit table (GameComponent, not a Harmony patch) is what is tested */, About = "Static trackers are never cleared on load: a zone with the same ID in another save inherits limits.")]
	static IEnumerable<object> P2(TestContext t)
	{
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
		int zoneId = zone.ID;
		foreach (object o in Save(t, "siltest_clean")) yield return o;

		// limit set AFTER the save → must not exist when that save is loaded again
		Limits.Set(CurMap.zoneManager.AllZones.First(z => z.ID == zoneId), Steel, 3);

		foreach (object o in SaveAndLoad(t, "siltest_clean", loadOnly: true)) yield return o;
		Zone_Stockpile zone2 = CurMap.zoneManager.AllZones.OfType<Zone_Stockpile>().FirstOrDefault(z => z.ID == zoneId);
		t.Require(zone2 != null, "zone missing after load");
		t.ExpectEq(Limits.Unlimited, Limits.Get(zone2, Steel), "limit on zone in a save that never had one");
	}

	static IEnumerable<object> Save(TestContext t, string file)
	{
		GameDataSaveLoader.SaveGame(file);
		yield return Wait.Frames(5);
		t.Info($"saved '{file}'");
	}

	[SilTest("persistence.no_stale_shelves_after_load", PassesWithoutMod = true /* per-game limit table (GameComponent, not a Harmony patch) is what is tested */, About = "Shelf limits are keyed by object; after load the old objects should be gone from the tracker.")]
	static IEnumerable<object> P3(TestContext t)
	{
		Building_Storage shelf = Storage("Shelf", C(16, 24), StoragePriority.Important, Steel);
		Limits.Set(shelf, Steel, 7);
		foreach (object o in SaveAndLoad(t, "siltest_stale")) yield return o;
		int stale = StorageLimitTracker.ThingLimitsByStorage.Keys.Count(b => b.Map == null || b.Destroyed || !b.Spawned);
		t.ExpectEq(0, stale, "tracker entries for shelves that no longer exist");
	}

	[SilTest("persistence.linked_shelves_after_load")]
	static IEnumerable<object> P4(TestContext t)
	{
		Building_Storage a = Storage("Shelf", C(22, 24), StoragePriority.Important, Steel);
		Building_Storage b = Storage("Shelf", C(22, 27), StoragePriority.Important, Steel);
		StorageGroup group = CurMap.storageGroups.NewGroup("siltest");
		group.InitFrom(a);
		StorageGroupUtility.SetStorageGroup(a, group);
		StorageGroupUtility.SetStorageGroup(b, group);
		Limits.Set(a, Steel, 8);
		IntVec3 pa = a.Position, pb = b.Position;
		foreach (object o in SaveAndLoad(t, "siltest_linked")) yield return o;
		Building_Storage a2 = CurMap.thingGrid.ThingAt<Building_Storage>(pa), b2 = CurMap.thingGrid.ThingAt<Building_Storage>(pb);
		t.Require(a2 != null && b2 != null, "shelves missing after load");
		t.ExpectEq(8, Limits.Get(a2, Steel), "limit on A after load");
		t.ExpectEq(8, Limits.Get(b2, Steel), "limit on B after load");
		Limits.Set(a2, Steel, 3);
		t.ExpectEq(3, Limits.Get(b2, Steel), "changing A after load still updates linked B");
	}

	[SilTest("persistence.mod_added_to_existing_save", About = "Code review: adding the mod to a running colony. A save without any of the mod's data must load without errors, and limits set afterwards must work.")]
	static IEnumerable<object> P8(TestContext t)
	{
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
		Building_Storage shelf = Storage("Shelf", C(16, 24), StoragePriority.Important, Steel);
		int zoneId = zone.ID;
		IntVec3 shelfPos = shelf.Position;
		const string file = "siltest_without_mod_data";
		GameDataSaveLoader.SaveGame(file);
		yield return Wait.Frames(5);

		// Remove everything the mod writes, as if the save was made before the mod was added.
		string path = GenFilePaths.FilePathForSavedGame(file);
		var doc = System.Xml.Linq.XDocument.Load(path);
		var modData = doc.Descendants().Where(e =>
			e.Name.LocalName == "ThingLimitsByStorage" ||
			(e.Name.LocalName == "li" && ((string)e.Attribute("Class") ?? "").EndsWith("GameComponent_StorageLimits"))).ToList();
		t.Require(modData.Count > 0, "test setup: no mod data found in the save");
		t.Info($"removed {modData.Count} mod nodes from the save");
		foreach (var e in modData) e.Remove();
		doc.Save(path);

		foreach (object o in SaveAndLoad(t, file, loadOnly: true)) yield return o;

		zone = CurMap.zoneManager.AllZones.OfType<Zone_Stockpile>().FirstOrDefault(z => z.ID == zoneId);
		shelf = CurMap.thingGrid.ThingAt<Building_Storage>(shelfPos);
		t.Require(zone != null && shelf != null, "zone/shelf missing after load");
		t.ExpectEq(Limits.Unlimited, Limits.Get(zone, Steel), "stockpile limit in a save without mod data");
		t.ExpectEq(Limits.Unlimited, Limits.Get(shelf, Steel), "shelf limit in a save without mod data");
		Limits.Set(zone, Steel, 6);
		Limits.Set(shelf, Steel, 4);
		foreach (object o in ExpectEnforced(t, zone, Steel, 6, "stockpile limit set after adding the mod")) yield return o;
		foreach (object o in ExpectEnforced(t, shelf, Steel, 4, "shelf limit set after adding the mod")) yield return o;
	}

	[SilTest("persistence.label_save_converts_to_ids", About = "A save written by the label-keyed version (Tests/Fixtures) must keep all limits, re-keyed by item ID (defName), and keep them through another save/load.")]
	static IEnumerable<object> P6(TestContext t)
	{
		if (!System.IO.File.Exists(System.IO.Path.Combine(GenFilePaths.SavedGamesFolderPath, FixtureTests.LabelFormatSave + ".rws")))
			t.Skip("fixture save missing (Tests/Fixtures not unpacked)");
#if RW_1_5
		t.Skip("fixture save was written by 1.7; 1.5 cannot load newer saves");
#endif
		// The fixture is a different game: come back to the run's game afterwards so later tests are unaffected.
		foreach (object o in Save(t, ResumeSave)) yield return o;
		foreach (object o in SaveAndLoad(t, FixtureTests.LabelFormatSave, loadOnly: true)) yield return o;

		ThingDef rifle = Def("Gun_AssaultRifle"), cow = Def("Meat_Cow"), meal = ThingDefOf.MealSimple;
		Zone_Stockpile zoneA = FixtureTests.ZoneA.CenterCell.GetZone(CurMap) as Zone_Stockpile;
		Zone_Stockpile zoneB = FixtureTests.ZoneB.CenterCell.GetZone(CurMap) as Zone_Stockpile;
		Building_Storage shelf = CurMap.thingGrid.ThingAt<Building_Storage>(FixtureTests.ShelfPos);
		Building_Storage la = CurMap.thingGrid.ThingAt<Building_Storage>(FixtureTests.LinkedA);
		Building_Storage lb = CurMap.thingGrid.ThingAt<Building_Storage>(FixtureTests.LinkedB);
		t.Require(zoneA != null && zoneB != null && shelf != null && la != null && lb != null, "fixture layout not found after load");

		void CheckAll(string when)
		{
			t.ExpectEq(12, Limits.Get(zoneA, Steel), $"{when}: stockpile A steel");
			t.ExpectEq(2, Limits.Get(zoneA, rifle), $"{when}: stockpile A assault rifle");
			t.ExpectEq(7, Limits.Get(shelf, Steel), $"{when}: shelf steel");
			t.ExpectEq(5, Limits.Get(la, Steel), $"{when}: linked shelf A steel");
			t.ExpectEq(5, Limits.Get(lb, Steel), $"{when}: linked shelf B steel");
			t.ExpectEq(3, Limits.Get(zoneB, meal), $"{when}: stockpile B simple meal");
			t.ExpectEq(4, Limits.Get(zoneB, cow), $"{when}: stockpile B cow meat (label 'Beef')");
			var keys = StorageLimitTracker.ThingLimitsByZone[zoneA.ID].m_DataHolder.Keys.OrderBy(k => k).ToList();
			t.Expect(keys.SequenceEqual(new[] { "Gun_AssaultRifle", "Steel" }), $"{when}: stockpile A is keyed by item ID, got [{string.Join(", ", keys)}]");
		}
		CheckAll("after loading the label-format save");

		int zoneAId = zoneA.ID;
		foreach (object o in SaveAndLoad(t, "siltest_converted")) yield return o;
		zoneA = CurMap.zoneManager.AllZones.OfType<Zone_Stockpile>().First(z => z.ID == zoneAId);
		zoneB = FixtureTests.ZoneB.CenterCell.GetZone(CurMap) as Zone_Stockpile;
		shelf = CurMap.thingGrid.ThingAt<Building_Storage>(FixtureTests.ShelfPos);
		la = CurMap.thingGrid.ThingAt<Building_Storage>(FixtureTests.LinkedA);
		lb = CurMap.thingGrid.ThingAt<Building_Storage>(FixtureTests.LinkedB);
		CheckAll("after saving and loading again in the new format");

		foreach (object o in ExpectEnforced(t, zoneA, Steel, 12, "converted stockpile")) yield return o;
		foreach (object o in SaveAndLoad(t, ResumeSave, loadOnly: true)) yield return o;
	}

	const string ResumeSave = "siltest_resume";

	[SilTest("persistence.other_game_does_not_inherit_limits", PassesWithoutMod = true /* per-game limit table (GameComponent, not a Harmony patch) is what is tested */, About = "Zone limits live in a static table keyed by zone ID that is never cleared on load. Another game numbers its zones from 1 again, so its new stockpiles inherit the previous game's limits.")]
	static IEnumerable<object> P7(TestContext t)
	{
		if (!System.IO.File.Exists(System.IO.Path.Combine(GenFilePaths.SavedGamesFolderPath, FixtureTests.LabelFormatSave + ".rws")))
			t.Skip("fixture save missing (Tests/Fixtures not unpacked)");
#if RW_1_5
		t.Skip("fixture save was written by 1.7; 1.5 cannot load newer saves");
#endif
		// Leave limited stockpiles behind in this game (low and high zone IDs).
		for (int i = 0; i < 20; i++)
		{
			Zone_Stockpile z = Stockpile(R(2 + i, 30, 1, 1), StoragePriority.Important, Steel);
			Limits.Set(z, Steel, 1);
		}
		foreach (object o in Save(t, ResumeSave)) yield return o;
		foreach (object o in SaveAndLoad(t, FixtureTests.LabelFormatSave, loadOnly: true)) yield return o;

		var fresh = new List<Zone_Stockpile>();
		for (int i = 0; i < 20; i++) fresh.Add(Stockpile(R(2 + i, 36, 1, 1), StoragePriority.Important, Steel));
		var inherited = fresh.Where(z => Limits.Get(z, Steel) != Limits.Unlimited).ToList();
		t.Info($"new stockpiles in the other game: IDs {fresh.First().ID}..{fresh.Last().ID}");
		t.ExpectEq(0, inherited.Count, $"new stockpiles that came with a limit (e.g. #{inherited.FirstOrDefault()?.ID})");
		int stale = StorageLimitTracker.ThingLimitsByZone.Keys.Count(id => !CurMap.zoneManager.AllZones.Any(z => z.ID == id) && StorageLimitTracker.ThingLimitsByZone[id].m_DataHolder?.Count > 0);
		t.ExpectEq(0, stale, "limit entries for zones that don't exist in the loaded game");
		foreach (object o in SaveAndLoad(t, ResumeSave, loadOnly: true)) yield return o;
	}
}
