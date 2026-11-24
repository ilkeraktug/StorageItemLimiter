using System.Collections.Generic;
using System.Linq;
using RimWorld;
using StorageItemLimiterMod.Source.Core.Mod;
using StorageItemLimiterMod.Source.Helpers;
using StorageItemLimiterMod.Source.Patches.UI;
using StorageItemLimiterMod.Source.UI;
using StorageItemLimiterTests.Framework;
using Verse;
using static StorageItemLimiterTests.Cases.Scenario;
using static StorageItemLimiterTests.Framework.Arena;

namespace StorageItemLimiterTests.Cases;

/// <summary>The Limits tab, the "Add limits" picker, the gizmo, the info-box line and the map markers.</summary>
public static class UiTests
{
	[SilTest("ui.limits_tab_on_every_storage", PassesWithoutMod = false, About = "Every storage building with a Storage tab (vanilla, DLC, Adaptive Storage, other mods) and every stockpile gets the Limits tab.")]
	static IEnumerable<object> Tabs(TestContext t)
	{
		var storageDefs = DefDatabase<ThingDef>.AllDefsListForReading
			.Where(d => d.thingClass != null && typeof(Building_Storage).IsAssignableFrom(d.thingClass) &&
			            d.inspectorTabs != null && d.inspectorTabs.Any(tab => typeof(ITab_Storage).IsAssignableFrom(tab)))
			.ToList();
		t.Require(storageDefs.Count > 0, "test setup: no storage building defs");
		var missing = storageDefs.Where(d => d.inspectorTabsResolved == null || !d.inspectorTabsResolved.Any(tab => tab is ITab_Limits)).Select(d => d.defName).ToList();
		t.Info($"{storageDefs.Count} storage building def(s), {storageDefs.Count(d => d.thingClass.FullName == "AdaptiveStorage.ThingClass")} from Adaptive Storage");
		t.Expect(missing.Count == 0, $"storage buildings without the Limits tab: {string.Join(", ", missing.Take(15))}");

		Zone_Stockpile zone = Stockpile(R(22, 22, 3, 3), StoragePriority.Important, Steel);
		t.Expect(zone.GetInspectTabs().Any(tab => tab is ITab_Limits), "stockpile has no Limits tab");
		Building_Storage shelf = Storage("Shelf", C(16, 24), StoragePriority.Important, Steel);
		t.Expect(shelf.GetInspectTabs().Any(tab => tab is ITab_Limits), "a spawned shelf has no Limits tab");
		yield break;
	}

	[SilTest("ui.add_limits_many_items", About = "The picker sets one number on several items at once ('each'); colonists obey every one of them.")]
	static IEnumerable<object> Many(TestContext t)
	{
		ThingDef[] meats = { Def("Meat_Cow"), Def("Meat_Chicken"), Def("Meat_Pig") };
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, meats);
		Zone_Stockpile overflow = Overflow(meats);
		LimitSystemHelper.SetLimits(zone, meats, 20);
		foreach (ThingDef m in meats) t.ExpectEq(20, Limits.Get(zone, m), $"{m.defName} limit after setting 3 items at once");
		for (int i = 0; i < meats.Length; i++) Spawn(meats[i], 50, C(2 + i * 2, 8));
		yield return Wait.Settle(() => meats.Sum(m => Count(zone, m)) * 1000 + meats.Sum(m => Count(overflow, m)));
		foreach (ThingDef m in meats) t.ExpectEq(20, Count(zone, m), $"{m.defName} in the stockpile");
	}

	[SilTest("ui.remove_one_limit", About = "The × in the Limits tab removes one item's limit and keeps the others.")]
	static IEnumerable<object> Remove(TestContext t)
	{
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel, ThingDefOf.WoodLog);
		Limits.Set(zone, Steel, 5);
		Limits.Set(zone, ThingDefOf.WoodLog, 7);
		LimitSystemHelper.RemoveLimit(zone, Steel);
		t.ExpectEq(Limits.Unlimited, Limits.Get(zone, Steel), "steel after removing its limit");
		t.ExpectEq(7, Limits.Get(zone, ThingDefOf.WoodLog), "wood keeps its limit");
		t.ExpectEq(1, LimitSystemHelper.LimitsOf(zone).Count, "limits listed in the tab");
		foreach (object o in ExpectEnforced(t, zone, ThingDefOf.WoodLog, 7, "wood after removing the steel limit")) yield return o;
	}

	[SilTest("ui.gizmo_and_info_line", About = "Selected storages show a 'Limits (n)' button and a 'Limits: ...' line in the info box, so limits are never forgotten.")]
	static IEnumerable<object> Gizmo(TestContext t)
	{
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel, ThingDefOf.WoodLog);
		Building_Storage shelf = Storage("Shelf", C(16, 24), StoragePriority.Important, Steel);
		Limits.Set(zone, Steel, 5);
		Limits.Set(zone, ThingDefOf.WoodLog, 7);
		Limits.Set(shelf, Steel, 3);
		Spawn(Steel, 5, C(22, 22));
		yield return Wait.Ticks(2);

		foreach ((string what, IEnumerable<Gizmo> gizmos, int n) in new[] { ("stockpile", zone.GetGizmos(), 2), ("shelf", shelf.GetGizmos(), 1) })
		{
			var cmd = gizmos.OfType<Command_Action>().FirstOrDefault(g => g.icon == LimitTextures.Gizmo);
			t.Expect(cmd != null, $"{what}: no Limits gizmo");
			if (cmd != null) t.Expect(cmd.defaultLabel.Contains(n.ToString()), $"{what}: gizmo label '{cmd.defaultLabel}' has no count {n}");
		}

		string zoneInfo = zone.GetInspectString();
		t.Expect(zoneInfo.Contains(Steel.LabelCap) && zoneInfo.Contains("5/5"), $"stockpile info box: '{zoneInfo}'");
		string shelfInfo = shelf.GetInspectString();
		t.Expect(shelfInfo.Contains(Steel.LabelCap) && shelfInfo.Contains("/3"), $"shelf info box: '{shelfInfo}'");
		Zone_Stockpile plain = Stockpile(R(28, 22, 2, 2), StoragePriority.Important, Steel);
		t.Expect(LimitsInspectStringPatches.Line(plain) == null, "a storage without limits must not get a Limits line");
	}

	[SilTest("ui.windows_and_tabs_draw", PassesWithoutMod = true /* checks the windows and tab draw without errors; the control run keeps those classes */, About = "Opens the Limits tab, the Storage tab, the 'Add limits' picker, the limit window and the map overlay while the game draws them; any drawing error fails the test.")]
	static IEnumerable<object> Draw(TestContext t)
	{
		Building_Storage shelf = Storage("Shelf", C(16, 24), StoragePriority.Important, Steel, ThingDefOf.WoodLog);
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
		Limits.Set(shelf, Steel, 3);
		Limits.Set(shelf, ThingDefOf.WoodLog, 4);
		Limits.Set(zone, Steel, 6);
		Spawn(Steel, 10, C(16, 24));
		KeepModWindows = true;
		yield return Wait.Ticks(2);

		// Badges (a storage is selected), then the Limits tab through its gizmo.
		Find.Selector.ClearSelection();
		Find.Selector.Select(shelf, false, false);
		LimitsGizmoPatches.MakeGizmo(shelf).action();
		yield return Wait.DrawnFrames(20);
		var inspect = MainButtonDefOf.Inspect.TabWindow as MainTabWindow_Inspect;
		t.Expect(inspect?.OpenTabType == typeof(ITab_Limits), $"the Limits gizmo opened {inspect?.OpenTabType?.Name ?? "nothing"}");

		// The Storage tab with tags, and the mouse hint popup (normally only on hover).
		InspectPaneUtility.OpenTab(typeof(ITab_Storage));
		OnGui = MouseHint.Show;
		yield return Wait.DrawnFrames(20);
		OnGui = null;

		// The windows (not pausing, so the test keeps ticking).
		var add = new AddLimitsWindow(shelf) { forcePause = false };
		var edit = new SetLimitWindow(shelf, Steel) { forcePause = false };
		Find.WindowStack.Add(add);
		Find.WindowStack.Add(edit);
		yield return Wait.DrawnFrames(20);
		t.Expect(Find.WindowStack.IsOpen(add), "the Add limits window closed itself");
		t.Expect(Find.WindowStack.IsOpen(edit), "the limit window closed itself");
		add.Close(false);
		edit.Close(false);

		// The zone's Limits tab, then the map overlay with labels.
		Find.Selector.ClearSelection();
		Find.Selector.Select(zone, false, false);
		InspectPaneUtility.OpenTab(typeof(ITab_Limits));
		StorageItemLimiterModSettings.bShowLimitsOverlay = true;
		yield return Wait.DrawnFrames(20);
		Find.Selector.ClearSelection();
		yield return Wait.DrawnFrames(10);
		t.Info("drew: badges, Limits tab (shelf, stockpile), Storage tab, mouse hint, Add limits, limit window, overlay");
	}
}
