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
		LimitSystemHelper.SetLimit(zone, LimitKeys.Of(Steel), 2, inStacks: true);
		LimitSystemHelper.SetLimit(shelf, LimitKeys.Of(ThingDefOf.WoodLog), 1, inStacks: true);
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

		// The Storage tab with tags.
		InspectPaneUtility.OpenTab(typeof(ITab_Storage));
		t.Expect(!MouseHint.Text().NullOrEmpty(), "the mouse hint text is empty");
		yield return Wait.DrawnFrames(20);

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

	[SilTest("ui.set_limits_window", About = "The 'Set limits' window: a number per item, 'fill in' for ticked items, an empty box removes a limit, items the storage doesn't allow are listed and can be allowed on save.")]
	static IEnumerable<object> SetLimits(TestContext t)
	{
		ThingDef wood = ThingDefOf.WoodLog, plasteel = ThingDefOf.Plasteel, gold = ThingDefOf.Gold, silver = ThingDefOf.Silver;
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel, wood, plasteel, gold);
		Limits.Set(zone, wood, 7);

		// One number per row; another row cleared; two ticked rows filled in at once.
		var w = new AddLimitsWindow(zone);
		t.Expect(w.Lists(Steel) && w.Lists(silver), "the window must list allowed and not-allowed items the stockpile can hold");
		w.SetText(Steel, "30");
		w.SetText(wood, "");
		w.Tick(plasteel);
		w.Tick(gold);
		w.ApplyToTicked("12");
		w.Save();
		t.ExpectEq(30, Limits.Get(zone, Steel), "steel typed in its own box");
		t.ExpectEq(Limits.Unlimited, Limits.Get(zone, wood), "wood whose box was emptied");
		t.ExpectEq(12, Limits.Get(zone, plasteel), "plasteel filled in with the ticked rows");
		t.ExpectEq(12, Limits.Get(zone, gold), "gold filled in with the ticked rows");

		// A not-allowed item: "only set the limit" keeps it disallowed, "allow and limit" allows it.
		var only = new AddLimitsWindow(zone);
		only.SetText(silver, "5");
		only.Save(allowDisallowed: false);
		t.ExpectEq(5, Limits.Get(zone, silver), "silver limit (only set the limit)");
		t.Expect(!zone.GetStoreSettings().filter.Allows(silver), "silver must stay disallowed");
		var allow = new AddLimitsWindow(zone);
		allow.SetText(silver, "6");
		allow.Save(allowDisallowed: true);
		t.ExpectEq(6, Limits.Get(zone, silver), "silver limit (allow and limit)");
		t.Expect(zone.GetStoreSettings().filter.Allows(silver), "silver must be allowed now");

		// Bad text changes nothing.
		var bad = new AddLimitsWindow(zone);
		bad.SetText(Steel, "abc");
		bad.Save();
		t.ExpectEq(30, Limits.Get(zone, Steel), "steel after typing letters");
		yield break;
	}

	[SilTest("ui.set_limits_unsaved_changes", PassesWithoutMod = true /* checks how the window closes, no patch involved */, About = "'Set limits' with unsaved changes: the X / Escape ask first and keep the window open, Discard closes it without saving, saving closes it without asking. Without changes it just closes.")]
	static IEnumerable<object> Unsaved(TestContext t)
	{
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
		Limits.Set(zone, Steel, 10);
		KeepModWindows = true;
		Dialog_MessageBox Question() => Find.WindowStack.WindowOfType<Dialog_MessageBox>();
		AddLimitsWindow Open()
		{
			var window = new AddLimitsWindow(zone) { forcePause = false };
			Find.WindowStack.Add(window);
			return window;
		}

		AddLimitsWindow w = Open();
		yield return Wait.DrawnFrames(3);
		t.ExpectEq(0, w.ChangeCount, "changes in a window just opened");
		w.Save();
		t.Expect(Find.WindowStack.IsOpen(w), "saving nothing must leave the window open");
		w.Close();
		t.Expect(!Find.WindowStack.IsOpen(w) && Question() == null, "no changes: closes without a question");

		w = Open();
		w.SetText(Steel, "25");
		t.ExpectEq(1, w.ChangeCount, "changes after typing one number");
		UnityEngine.Event outer = UnityEngine.Event.current;
		UnityEngine.Event.current = new UnityEngine.Event { type = UnityEngine.EventType.KeyDown, keyCode = UnityEngine.KeyCode.Escape };
		try { w.OnCancelKeyPressed(); }
		finally { UnityEngine.Event.current = outer; }
		Dialog_MessageBox question = Question();
		t.Expect(Find.WindowStack.IsOpen(w) && question != null, "Escape with a change: the window stays and asks");
		question?.Close(false); // keep editing
		t.Expect(Find.WindowStack.IsOpen(w), "keep editing: still open");
		t.ExpectEq(1, w.ChangeCount, "keep editing: the change is still there");
		w.Close();
		question = Question();
		t.Expect(question?.buttonAAction != null, "the X asks too");
		question?.buttonAAction?.Invoke();
		question?.Close(false);
		t.Expect(!Find.WindowStack.IsOpen(w), "discard closes the window");
		t.ExpectEq(10, Limits.Get(zone, Steel), "discard saves nothing");

		w = Open();
		w.SetText(Steel, "25");
		w.Save();
		t.Expect(!Find.WindowStack.IsOpen(w) && Question() == null, "saving closes without a question");
		t.ExpectEq(25, Limits.Get(zone, Steel), "the saved limit");
	}

	[SilTest("ui.copy_paste_limits_gizmos", About = "'Copy limits' and 'Paste limits' sit next to the game's Copy/Paste settings on stockpiles and shelves; Paste is greyed out until something was copied.")]
	static IEnumerable<object> CopyGizmo(TestContext t)
	{
		Zone_Stockpile zone = Stockpile(R(22, 22, 3, 3), StoragePriority.Important, Steel);
		Building_Storage shelf = Storage("Shelf", C(16, 24), StoragePriority.Important, Steel);
		Limits.Set(zone, Steel, 4);
		LimitsClipboard.Clear();
		Command_Action Find(IEnumerable<Gizmo> gizmos, string key) =>
			gizmos.OfType<StorageItemLimiterMod.Source.Patches.Storage.LimitsClipboardCommand>().FirstOrDefault(g => g.defaultLabel == key.Translate());

		Command_Action paste = Find(shelf.GetGizmos(), "pasteLimitsGizmoLabel");
		t.Expect(paste != null && paste.Disabled, "shelf: Paste limits shown and greyed out before copying");
		Command_Action copy = Find(zone.GetGizmos(), "copyLimitsGizmoLabel");
		t.Expect(copy != null, "stockpile: no Copy limits gizmo");
		copy?.action();
		paste = Find(shelf.GetGizmos(), "pasteLimitsGizmoLabel");
		t.Expect(paste != null && !paste.Disabled, "shelf: Paste limits usable after copying");
		paste?.action();
		t.ExpectEq(4, Limits.Get(shelf, Steel), "limit pasted onto the shelf via the gizmo");
		LimitsClipboard.Clear();
		yield break;
	}

	[SilTest("ui.limits_grouped_by_category", About = "The Limits tab and the map labels group limits under the top item categories (Foods, Manufactured, Raw resources...).")]
	static IEnumerable<object> Groups(TestContext t)
	{
		foreach (ThingDef def in new[] { Steel, ThingDefOf.MealSimple, ThingDefOf.ComponentIndustrial, ThingDefOf.WoodLog })
		{
			ThingCategoryDef top = ITab_Limits.TopCategory(def);
			t.Expect(top != null && top.parent == ThingCategoryDefOf.Root, $"{def.defName}: top category {top?.defName ?? "none"} is not right under the root");
		}
		t.Expect(ITab_Limits.TopCategory(ThingDefOf.MealSimple) != ITab_Limits.TopCategory(Steel), "meals and steel must be in different groups");
		yield break;
	}

	static int LiveMessages() =>
		(HarmonyLib.AccessTools.Field(typeof(Messages), "liveMessages")?.GetValue(null) as System.Collections.IList)?.Count ?? 0;

	[SilTest("ui.linked_strip_and_messages", About = "Linked shelves: the Limits tab knows the group; a shelf joining a group with other limits gets a message that its own limits were replaced.")]
	static IEnumerable<object> Linked(TestContext t)
	{
		Building_Storage a = Storage("Shelf", C(22, 24), StoragePriority.Important, Steel);
		Building_Storage b = Storage("Shelf", C(22, 27), StoragePriority.Important, Steel);
		Limits.Set(a, Steel, 10);
		Limits.Set(b, ThingDefOf.WoodLog, 4);
		t.Expect(ITab_Limits.LinkedShelves(a) == null, "an unlinked shelf has no linked group");
		yield return Wait.DrawnFrames(2);
		int before = LiveMessages();
		StorageGroup group = CurMap.storageGroups.NewGroup("siltest");
		group.InitFrom(a);
		StorageGroupUtility.SetStorageGroup(a, group);
		StorageGroupUtility.SetStorageGroup(b, group);
		t.ExpectEq(2, ITab_Limits.LinkedShelves(a)?.Count ?? 0, "shelves in the linked group");
		t.ExpectEq(10, Limits.Get(b, Steel), "b takes the group's steel limit");
		t.ExpectEq(Limits.Unlimited, Limits.Get(b, ThingDefOf.WoodLog), "b's own wood limit is replaced");
		t.Expect(LiveMessages() > before, "no message that b's limits were replaced");
	}
}
