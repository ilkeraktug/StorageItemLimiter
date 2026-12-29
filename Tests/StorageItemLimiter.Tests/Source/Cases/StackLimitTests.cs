using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using RimWorld;
using StorageItemLimiterMod.Source.Helpers;
using StorageItemLimiterMod.Source.UI;
using StorageItemLimiterTests.Framework;
using Verse;
using static StorageItemLimiterTests.Cases.Scenario;
using static StorageItemLimiterTests.Framework.Arena;

namespace StorageItemLimiterTests.Cases;

/// <summary>Limits set in stacks ("2 stacks of steel" instead of 150).</summary>
public static class StackLimitTests
{
	static void SetStacks(object storage, ThingDef def, int stacks) => LimitSystemHelper.SetLimit(storage, LimitKeys.Of(def), stacks, true);

	/// <summary>The number of stacks the limit is set to, or -1 when it is a number of items.</summary>
	static int Stacks(object storage, ThingDef def) => LimitSystemHelper.IsInStacks(storage, def, out int n) ? n : -1;

	/// <summary>Steel stacks to <paramref name="size"/> until disposed (also when a stack-size mod is loaded).</summary>
	sealed class SteelStack : System.IDisposable
	{
		private readonly int old = Steel.stackLimit;
		public SteelStack(int size) => Steel.stackLimit = size;
		public void Dispose() => Steel.stackLimit = old;
	}

	[SilTest("stacks.stockpile_and_shelf_hold_the_stacks", About = "Steam request: a limit of 2 stacks of steel keeps 150 in a stockpile, 1 stack keeps 75 on a shelf; the rest goes elsewhere.")]
	static IEnumerable<object> Hauled(TestContext t)
	{
		using var size = new SteelStack(75);
		UseHaulers(2);
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Critical, Steel);
		Building_Storage shelf = Storage("Shelf", C(16, 24), StoragePriority.Important, Steel);
		Zone_Stockpile overflow = Overflow(Steel);
		SetStacks(zone, Steel, 2);
		SetStacks(shelf, Steel, 1);
		SpawnRow(Steel, 7, 50, 2, 8);
		yield return Wait.Settle(() => Count(zone, Steel) * 1000000 + Count(shelf, Steel) * 1000 + Count(overflow, Steel));
		t.ExpectEq(150, Count(zone, Steel), "steel in the stockpile limited to 2 stacks");
		t.ExpectEq(75, Count(shelf, Steel), "steel on the shelf limited to 1 stack");
		t.ExpectEq(125, Count(overflow, Steel), "the rest in overflow");
	}

	[SilTest("stacks.follow_the_stack_size", About = "A limit in stacks follows the item's stack size (stack-size mods): 2 stacks are 150 at 75 and 200 at 100, and colonists fill up to it.")]
	static IEnumerable<object> Follows(TestContext t)
	{
		using var size = new SteelStack(75);
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel, ThingDefOf.WoodLog);
		SetStacks(zone, Steel, 2);
		Limits.Set(zone, ThingDefOf.WoodLog, 150);
		t.ExpectEq(150, Limits.Get(zone, Steel), "2 stacks of 75");
		Steel.stackLimit = 100;
		t.ExpectEq(200, Limits.Get(zone, Steel), "2 stacks of 100");
		t.ExpectEq(200, LimitSystemHelper.LimitsOf(zone).First(l => l.def == Steel).limit, "the limit listed in the tab");
		t.ExpectEq(150, Limits.Get(zone, ThingDefOf.WoodLog), "a limit in items stays as it is");
		foreach (object o in ExpectEnforced(t, zone, Steel, 200, "2 stacks of 100")) yield return o;
	}

	[SilTest("stacks.save_load", About = "Limits in stacks survive saving and loading (stockpile and shelf), follow a stack size that changed in between, and are also saved as items for older versions of the mod.")]
	static IEnumerable<object> SaveLoad(TestContext t)
	{
		using var size = new SteelStack(75);
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel, ThingDefOf.WoodLog);
		Building_Storage shelf = Storage("Shelf", C(16, 24), StoragePriority.Normal, Steel);
		int zoneId = zone.ID;
		IntVec3 shelfPos = shelf.Position;
		SetStacks(zone, Steel, 2);
		SetStacks(shelf, Steel, 1);
		Limits.Set(zone, ThingDefOf.WoodLog, 12);
		Steel.stackLimit = 80; // set at 75, saved at 80: the item numbers must be saved fresh

		const string file = "siltest_stacks";
		foreach (object o in LifecycleTests.SaveAndLoad(t, file)) yield return o;
		void Find()
		{
			zone = CurMap.zoneManager.AllZones.OfType<Zone_Stockpile>().FirstOrDefault(z => z.ID == zoneId);
			shelf = CurMap.thingGrid.ThingAt<Building_Storage>(shelfPos);
			t.Require(zone != null && shelf != null, "zone/shelf missing after load");
		}
		Find();
		t.ExpectEq(2, Stacks(zone, Steel), "stockpile: stacks after load");
		t.ExpectEq(1, Stacks(shelf, Steel), "shelf: stacks after load");
		t.ExpectEq(160, Limits.Get(zone, Steel), "stockpile limit after load");
		t.ExpectEq(80, Limits.Get(shelf, Steel), "shelf limit after load");
		t.ExpectEq(-1, Stacks(zone, ThingDefOf.WoodLog), "wood stays in items");
		t.ExpectEq(12, Limits.Get(zone, ThingDefOf.WoodLog), "wood limit after load");
		Steel.stackLimit = 100;
		t.ExpectEq(200, Limits.Get(zone, Steel), "stockpile limit with a larger stack size");

		// Without the stack nodes the save is what an older version of the mod reads: plain item numbers.
		string path = GenFilePaths.FilePathForSavedGame(file);
		XDocument doc = XDocument.Load(path);
		List<XElement> nodes = doc.Descendants("ThingLimitsByStorageStacks")
			.Concat(doc.Descendants("zoneLimits").Descendants("stacks")).ToList();
		t.ExpectEq(2, nodes.Count, "stack nodes in the save (one stockpile, one shelf; none for storages without)");
		foreach (XElement e in nodes) e.Remove();
		doc.Save(path);
		foreach (object o in LifecycleTests.SaveAndLoad(t, file, loadOnly: true)) yield return o;
		Find();
		t.ExpectEq(-1, Stacks(zone, Steel), "no stacks in an older save");
		t.ExpectEq(160, Limits.Get(zone, Steel), "stockpile: item number an older version reads");
		t.ExpectEq(80, Limits.Get(shelf, Steel), "shelf: item number an older version reads");
		foreach (object o in ExpectEnforced(t, zone, Steel, 160, "loaded stockpile")) yield return o;
	}

	[SilTest("stacks.copy_paste_and_linked_shelves", About = "Copy/Paste limits and linking shelves keep 'in stacks'; a changed or removed limit reaches the whole group.")]
	static IEnumerable<object> CopyAndLink(TestContext t)
	{
		using var size = new SteelStack(75);
		Zone_Stockpile zone = Stockpile(R(22, 30, 3, 3), StoragePriority.Normal, ThingDefOf.WoodLog);
		SetStacks(zone, Steel, 1);
		Limits.Set(zone, ThingDefOf.WoodLog, 9);
		Building_Storage a = Storage("Shelf", C(22, 24), StoragePriority.Important, Steel);
		Building_Storage b = Storage("Shelf", C(22, 27), StoragePriority.Important, Steel);
		LimitSystemHelper.SetLimit(zone, "SILTest_ItemOfARemovedMod", 2, true);
		LimitsClipboard.Copy(zone);
		SetStacks(zone, Steel, 3); // must not change the copy
		LimitsClipboard.PasteInto(a);
		LimitsClipboard.Clear();
		t.ExpectEq(1, Stacks(a, Steel), "pasted: steel in stacks");
		t.ExpectEq(-1, Stacks(a, ThingDefOf.WoodLog), "pasted: wood in items");
		t.ExpectEq(9, Limits.Get(a, ThingDefOf.WoodLog), "pasted: wood limit");
		t.Expect(LimitSystemHelper.TableOf(a).m_Stacks.ContainsKey("SILTest_ItemOfARemovedMod"), "pasted: a limit in stacks on an item whose mod is gone stays in stacks");

		StorageGroup group = CurMap.storageGroups.NewGroup("siltest");
		group.InitFrom(a);
		StorageGroupUtility.SetStorageGroup(a, group);
		StorageGroupUtility.SetStorageGroup(b, group);
		t.ExpectEq(1, Stacks(b, Steel), "a shelf joining the group takes its stacks");
		SpawnRow(Steel, 3, 50, 2, 8);
		yield return Wait.Settle(() => Count(a, Steel) * 1000 + Count(b, Steel));
		t.ExpectEq(75, Count(a, Steel) + Count(b, Steel), "steel on both linked shelves, limited to 1 stack together");

		SetStacks(b, Steel, 2);
		t.ExpectEq(2, Stacks(a, Steel), "changed on b: a");
		Limits.Set(a, Steel, 40);
		t.ExpectEq(-1, Stacks(b, Steel), "set to items on a: b is no longer in stacks");
		t.ExpectEq(40, Limits.Get(b, Steel), "set to items on a: b");
		SetStacks(a, Steel, 2);
		LimitSystemHelper.RemoveLimit(b, Steel);
		t.ExpectEq(-1, Stacks(a, Steel), "removed on b: a has no stacks left");
		t.ExpectEq(Limits.Unlimited, Limits.Get(a, Steel), "removed on b: a");
	}

	[SilTest("stacks.limit_window_switch", PassesWithoutMod = true /* checks the window's own numbers, no patch involved */, About = "The limit window's items/stacks switch: an untouched number is converted (rounded up), a typed one stays, switching back restores it.")]
	static IEnumerable<object> Window(TestContext t)
	{
		using var size = new SteelStack(75);
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
		Limits.Set(zone, Steel, 100);

		var w = new SetLimitWindow(zone, Steel);
		t.Expect(!w.InStacks && w.BoxText == "100", $"opens as set: '{w.BoxText}', stacks {w.InStacks}");
		w.SwitchUnit();
		t.Expect(w.InStacks && w.BoxText == "2", $"100 items -> 2 stacks (rounded up), got '{w.BoxText}'");
		w.SwitchUnit();
		t.Expect(!w.InStacks && w.BoxText == "100", $"back to items: 100 again, got '{w.BoxText}'");
		w.BoxText = "3";
		w.SwitchUnit();
		t.Expect(w.InStacks && w.BoxText == "3", $"a typed 3 stays 3, got '{w.BoxText}'");
		w.Accept();
		t.ExpectEq(3, Stacks(zone, Steel), "3 stacks set");
		t.ExpectEq(225, Limits.Get(zone, Steel), "3 stacks in items");

		w = new SetLimitWindow(zone, Steel);
		t.Expect(w.InStacks && w.BoxText == "3", $"reopens in stacks: '{w.BoxText}', stacks {w.InStacks}");
		w.SwitchUnit();
		t.Expect(!w.InStacks && w.BoxText == "225", $"3 stacks -> 225 items, got '{w.BoxText}'");
		w.SwitchUnit();
		w.BoxText = "2000000000";
		w.Accept();
		t.ExpectEq(3, Stacks(zone, Steel), "a number of stacks that is too many items is refused");
		w.BoxText = "∞";
		w.Accept();
		t.ExpectEq(Limits.Unlimited, Limits.Get(zone, Steel), "∞ removes the limit");
		t.ExpectEq(-1, Stacks(zone, Steel), "∞ leaves no stacks behind");

		ThingDef rifle = Def("Gun_AssaultRifle");
		SetStacks(zone, rifle, 2);
		t.ExpectEq(2 * rifle.stackLimit, Limits.Get(zone, rifle), "items that don't stack: 2 stacks are 2 items");
		SetStacks(zone, Steel, 0);
		t.ExpectEq(0, Limits.Get(zone, Steel), "0 stacks is a limit of 0");
		yield break;
	}

	[SilTest("stacks.set_limits_window", PassesWithoutMod = true /* checks what the window saves; hauling is covered by the other tests */, About = "'Set limits': ticked items filled in with 2 stacks each get their own number; changing only the unit is a change.")]
	static IEnumerable<object> Picker(TestContext t)
	{
		ThingDef wood = ThingDefOf.WoodLog, meal = ThingDefOf.MealSimple, silver = ThingDefOf.Silver;
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel, wood, meal, silver);
		Limits.Set(zone, silver, 2);

		var w = new AddLimitsWindow(zone);
		w.Tick(Steel);
		w.Tick(meal);
		w.ApplyToTicked("2", stacks: true);
		w.SetText(wood, "30");
		w.SetUnit(silver, true); // same 2, now stacks
		w.Save();
		t.ExpectEq(2 * Steel.stackLimit, Limits.Get(zone, Steel), "steel: 2 stacks");
		t.ExpectEq(2 * meal.stackLimit, Limits.Get(zone, meal), "simple meals: 2 stacks");
		t.ExpectEq(30, Limits.Get(zone, wood), "wood typed in items");
		t.ExpectEq(-1, Stacks(zone, wood), "wood is not in stacks");
		t.ExpectEq(2, Stacks(zone, silver), "silver: only the unit changed");

		w = new AddLimitsWindow(zone);
		w.SetUnit(Steel, false);
		w.SetText(meal, "");
		w.SetText(silver, "2000000000");
		w.Save();
		t.ExpectEq(2, Stacks(zone, Steel), "too many stacks in one box: nothing is saved");
		w.SetText(silver, "1");
		w.Save();
		t.ExpectEq(2, Limits.Get(zone, Steel), "steel switched to items");
		t.ExpectEq(-1, Stacks(zone, Steel), "steel is not in stacks");
		t.ExpectEq(Limits.Unlimited, Limits.Get(zone, meal), "meals: emptied box removes the limit");
		t.ExpectEq(silver.stackLimit, Limits.Get(zone, silver), "silver: 1 stack");
		yield break;
	}
}
