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

	// ------------------------------------------------------------------ a small colony, for the Steam screenshots

	static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamedSilentFail(name);

	static Thing Build(string defName, int x, int z, Rot4 rot, ThingDef stuff = null)
	{
		ThingDef def = Def(defName);
		if (def == null) return null;
		Thing b = ThingMaker.MakeThing(def, def.MadeFromStuff ? stuff ?? GenStuff.DefaultStuffFor(def) : null);
		if (b.def.CanHaveFaction) b.SetFaction(Faction.OfPlayer);
		return GenSpawn.Spawn(b, C(x, z), CurMap, rot, WipeMode.Vanish);
	}

	/// <summary>Walls on the edge of the rect (relative coords, inclusive), floor inside.</summary>
	static void Room(int x0, int z0, int x1, int z1, string floor)
	{
		TerrainDef f = DefDatabase<TerrainDef>.GetNamedSilentFail(floor);
		for (int x = x0; x <= x1; x++)
		for (int z = z0; z <= z1; z++)
		{
			bool edge = x == x0 || x == x1 || z == z0 || z == z1;
			if (edge) Build("Wall", x, z, Rot4.North, ThingDefOf.BlocksGranite);
			else if (f != null) CurMap.terrainGrid.SetTerrain(C(x, z), f); // no roof: the wide rooms would cave in
		}
	}

	static void Door(int x, int z) => Build("Door", x, z, Rot4.North, ThingDefOf.WoodLog);

	/// <summary>Exactly this many on this cell (no spreading to neighbours like Spawn does).</summary>
	static void Put(ThingDef def, int count, int x, int z)
	{
		if (def == null) return;
		Thing th = ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null);
		th.stackCount = System.Math.Min(count, def.stackLimit);
		GenSpawn.Spawn(th, C(x, z), CurMap);
		th.SetForbidden(false, false);
	}

	static Zone_Stockpile kitchen, storeroom;
	static Building_Storage workshopShelf, diningShelf, prisonShelf;

	[SilTest("demo.colony", PassesWithoutMod = true, About = "A small walled base (storeroom, kitchen, dining room, workshop, prison cell) where limits do ordinary jobs. Used for the Steam screenshots.")]
	static IEnumerable<object> Colony(TestContext t)
	{
		ThingDef rice = Def("RawRice"), potatoes = Def("RawPotatoes"), corn = Def("RawCorn"), meat = Def("Meat_Cow") ?? Def("Meat_Muffalo"),
			meal = ThingDefOf.MealSimple, herbal = Def("MedicineHerbal"), medicine = Def("MedicineIndustrial"),
			wood = ThingDefOf.WoodLog, components = ThingDefOf.ComponentIndustrial, plasteel = ThingDefOf.Plasteel;
		UseHaulers(3);
		// Fed before the meals are put out, or hungry colonists eat the prison cell's two right away.
		foreach (Pawn p in CurMap.mapPawns.FreeColonistsSpawned)
			if (p.needs?.food != null) p.needs.food.CurLevelPercentage = 1f;
		// Keep the over-limit steel on the workshop shelf for the pictures.
		StorageItemLimiterMod.Source.Core.Mod.StorageItemLimiterModSettings.bHaulExtraOut = false;

		// Ground: soil with grass and a few trees, instead of the arena's concrete.
		TerrainDef soil = TerrainDefOf.Soil;
		foreach (IntVec3 c in Rect.ExpandedBy(1).ClipInsideMap(CurMap)) CurMap.terrainGrid.SetTerrain(c, soil);

		Room(3, 4, 15, 14, "TileGranite");        // storeroom
		Room(15, 4, 23, 14, "SterileTile");       // kitchen
		Room(23, 4, 34, 14, "WoodPlankFloor");    // dining room
		Room(3, 14, 19, 24, "TileSandstone");     // workshop
		Room(19, 14, 26, 21, "FlagstoneGranite"); // prison cell
		Door(15, 9); Door(23, 9); Door(29, 4); Door(9, 14); Door(19, 17); Door(10, 4);

		// Storeroom: everything without a limit.
		storeroom = Stockpile(R(4, 5, 11, 9), StoragePriority.Normal,
			DefDatabase<ThingDef>.AllDefsListForReading.Where(d => d.EverStorable(false) && d.category == ThingCategory.Item && !d.IsCorpse).ToArray());
		storeroom.label = "Storeroom";
		int sx = 4;
		void Row(ThingDef def, int count, params int[] stacks) { if (def == null) return; foreach (int z in stacks) Put(def, count, sx, z); sx++; }
		Row(Steel, 75, 5, 6, 7, 8, 9);
		Row(Steel, 75, 5, 6, 7);
		Row(wood, 75, 5, 6, 7, 8, 9, 10);
		Row(wood, 75, 5, 6, 7, 8);
		Row(ThingDefOf.BlocksGranite, 75, 5, 6, 7, 8, 9, 10, 11, 12);
		Row(components, 34, 5);
		Row(ThingDefOf.Silver, 500, 5, 6);
		Row(Def("Cloth"), 75, 5, 6, 7);
		Row(Def("Leather_Plain"), 60, 5, 6);
		Row(rice, 75, 5, 6, 7, 8);
		Row(potatoes, 75, 5, 6, 7);
		sx = 9; Row(corn, 75, 9, 10); sx = 10; Row(Def("Chemfuel"), 75, 9); Row(medicine, 12, 9); Row(herbal, 18, 9); Row(Def("Beer"), 25, 9, 10);

		// Kitchen: stove and butcher table, a small stockpile that keeps raw food by the stove.
		Build("FueledStove", 18, 13, Rot4.North); // the cook stands on the side away from the wall
		Build("TableButcher", 18, 5, Rot4.South);
		kitchen = Stockpile(R(21, 10, 2, 4), StoragePriority.Important, new[] { rice, potatoes, corn, meat }.Where(d => d != null).ToArray());
		kitchen.label = "Kitchen";
		Put(rice, 60, 21, 13); Put(potatoes, 40, 22, 13); Put(potatoes, 20, 21, 12); Put(meat, 40, 22, 12); Put(corn, 30, 21, 11);

		// Dining room: tables, chairs, two linked shelves with 8 meals between them.
		foreach (int tx in new[] { 26, 30 })
		{
			Build("Table2x2c", tx, 7, Rot4.North, wood);
			Build("DiningChair", tx, 6, Rot4.North, wood); Build("DiningChair", tx + 1, 6, Rot4.North, wood);
			Build("DiningChair", tx, 9, Rot4.South, wood); Build("DiningChair", tx + 1, 9, Rot4.South, wood);
		}
		diningShelf = Storage("Shelf", C(25, 13), StoragePriority.Important, meal);
		Building_Storage diningShelf2 = Storage("Shelf", C(29, 13), StoragePriority.Important, meal);
		StorageGroup group = CurMap.storageGroups.NewGroup("Dining shelves");
		group.InitFrom(diningShelf);
		StorageGroupUtility.SetStorageGroup(diningShelf, group);
		StorageGroupUtility.SetStorageGroup(diningShelf2, group);
		Put(meal, 5, 25, 13); Put(meal, 3, 29, 13);
		Build("PlantPot", 33, 13, Rot4.North); Build("PlantPot", 24, 5, Rot4.North);
		Build("TorchLamp", 33, 5, Rot4.North);

		// Workshop: benches along the top wall, one shelf that keeps steel and components by them.
		Build("TableMachining", 6, 23, Rot4.North);
		Build("FueledSmithy", 11, 23, Rot4.North);
		Build("HandTailoringBench", 16, 23, Rot4.North);
		workshopShelf = Storage("Shelf", C(5, 16), StoragePriority.Important, Steel, components);
		Building_Storage plasteelShelf = Storage("Shelf", C(8, 16), StoragePriority.Important, plasteel, wood);
		Put(Steel, 75, 5, 16); Put(components, 10, 6, 16);
		Put(plasteel, 25, 8, 16); Put(wood, 30, 9, 16);
		Build("TorchLamp", 18, 15, Rot4.North);

		// Prison cell: a bed and a small shelf that never holds more than 2 meals.
		if (Build("Bed", 24, 19, Rot4.South, wood) is Building_Bed bed) bed.ForPrisoners = true;
		prisonShelf = Storage("ShelfSmall", C(20, 15), StoragePriority.Important, meal);
		Put(meal, 2, 20, 15);

		// Outside: grass, flowers and a few trees; a little wood left by the door to haul in.
		ThingDef grass = Def("Plant_Grass"), dandelion = Def("Plant_Dandelion"), oak = Def("Plant_TreeOak");
		foreach (IntVec3 c in Rect)
		{
			if (c.GetTerrain(CurMap) != soil || c.GetFirstThing<Pawn>(CurMap) != null || c.GetEdifice(CurMap) != null) continue;
			float r = Rand.Value;
			ThingDef p = r < 0.35f ? grass : r < 0.40f ? dandelion : null;
			if (p == null) continue;
			if (GenSpawn.Spawn(p, c, CurMap) is Plant pl) pl.Growth = Rand.Range(0.4f, 1f);
		}
		foreach (var (x, z) in new[] { (37, 30), (38, 8), (1, 32), (30, 34), (36, 20) })
			if (oak != null && C(x, z).GetEdifice(CurMap) == null && GenSpawn.Spawn(oak, C(x, z), CurMap, WipeMode.Vanish) is Plant tree) tree.Growth = 1f;
		Spawn(wood, 45, C(11, 2));

		foreach (Building b in CurMap.listerBuildings.allBuildingsColonist)
			b.TryGetComp<CompRefuelable>()?.Refuel(1000f);

		yield return Wait.Ticks(2);
		foreach (var (d, n) in new[] { (rice, 60), (potatoes, 60), (meat, 40), (corn, 30) })
			if (d != null) Limits.Set(kitchen, d, n);
		Limits.Set(diningShelf, meal, 8);
		Limits.Set(prisonShelf, meal, 2);
		Limits.Set(workshopShelf, Steel, 50); // lowered from 75: over its limit
		Limits.Set(workshopShelf, components, 10);
		Limits.Set(plasteelShelf, plasteel, 25);
		Limits.Set(plasteelShelf, wood, 30);

		// Colonists somewhere sensible instead of in a row at the corner.
		var spots = new[] { C(19, 8), C(28, 11), C(12, 19) };
		for (int i = 0; i < Haulers.Count && i < spots.Length; i++) Teleport(Haulers[i], spots[i]);

		Find.Selector.ClearSelection();
		Find.CameraDriver.SetRootPosAndSize(C(19, 14).ToVector3Shifted(), 14f);
		t.Info("colony ready");
	}

	[SilTest("demo.screenshots", PassesWithoutMod = false, About = "The small colony; saves screenshots of the overlay, gizmos, Limits tabs and the Set limits window to SILTests/shots.")]
	static IEnumerable<object> Shots(TestContext t)
	{
		foreach (object o in Colony(t)) yield return o;
		yield return Wait.Ticks(120); // colonists start walking about
		HideMouseover = true; // no cell info box or tooltip where the mouse happens to be
		// Stand still from here on, and put the meals back to the numbers set: meanwhile the game merges the two dining
		// stacks onto one shelf and colonists pack a meal into their inventory (both vanilla, checked with a trace).
		foreach (Pawn p in CurMap.mapPawns.FreeColonistsSpawned)
			if (p.drafter != null) p.drafter.Drafted = true;
		ExactlyOnCell(ThingDefOf.MealSimple, 5, 25, 13);
		ExactlyOnCell(ThingDefOf.MealSimple, 3, 29, 13);
		ExactlyOnCell(ThingDefOf.MealSimple, 2, 20, 15);
		Messages.Clear();
		bool helper = Prefs.AdaptiveTrainingEnabled;
		Prefs.AdaptiveTrainingEnabled = false; // no "Learning helper" box in the pictures

		string dir = System.IO.Path.Combine(TestRunner.OutputDir, "shots");
		System.IO.Directory.CreateDirectory(dir);
		KeepModWindows = true;

		// 1. Overlay on, nothing selected: the whole base with its numbers.
		StorageItemLimiterMod.Source.Core.Mod.StorageItemLimiterModSettings.bShowLimitsOverlay = true;
		Find.Selector.ClearSelection();
		foreach (object o in Shot(dir, "1_overlay")) yield return o;
		StorageItemLimiterMod.Source.Core.Mod.StorageItemLimiterModSettings.bShowLimitsOverlay = false;

		// 2. Workshop shelf selected: red "!" over it, Limits / Copy / Paste / Haul extra out buttons.
		Find.Selector.Select(workshopShelf, false, false);
		((MainTabWindow_Inspect)MainButtonDefOf.Inspect.TabWindow).OpenTabType = null;
		foreach (object o in Shot(dir, "2_badges")) yield return o;

		// 3. Its Limits tab: steel 75/50 in red.
		RimWorld.InspectPaneUtility.OpenTab(typeof(StorageItemLimiterMod.Source.UI.ITab_Limits));
		foreach (object o in Shot(dir, "3_tab_grouped")) yield return o;

		// 4. A dining shelf's Limits tab: linked shelves strip.
		Find.Selector.ClearSelection();
		Find.Selector.Select(diningShelf, false, false);
		RimWorld.InspectPaneUtility.OpenTab(typeof(StorageItemLimiterMod.Source.UI.ITab_Limits));
		foreach (object o in Shot(dir, "4_tab_linked")) yield return o;

		// 5. Set limits on the kitchen stockpile: corn being raised, rice and potatoes ticked to fill in.
		Find.Selector.ClearSelection();
		Find.Selector.Select(kitchen, false, false);
		var w = new StorageItemLimiterMod.Source.UI.AddLimitsWindow(kitchen) { forcePause = false };
		// "Only allowed here" on: just the kitchen's foods, not every animal's meat.
		typeof(StorageItemLimiterMod.Source.UI.AddLimitsWindow).GetField("onlyAllowed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(w, true);
		w.SetText(Def("RawCorn"), "45");
		w.Tick(Def("RawRice"));
		w.Tick(Def("RawPotatoes"));
		Find.WindowStack.Add(w);
		foreach (object o in Shot(dir, "5_set_limits")) yield return o;

		// 6. Saving a limit on items the kitchen doesn't take: the "Not allowed" dialog.
		foreach (string m in new[] { "Meat_Pig", "Meat_Chicken", "RawBerries" })
			if (Def(m) != null && w.Lists(Def(m))) w.SetText(Def(m), "30");
		w.Save();
		foreach (object o in Shot(dir, "6_not_allowed")) yield return o;
		Find.WindowStack.TryRemove(typeof(StorageItemLimiterMod.Source.UI.AllowItemsDialog), false);
		w.Discard();

		// 7-9. Limits in stacks: the tab, the limit window and "Set limits".
		foreach (var (d, n) in new[] { ("RawRice", 2), ("RawPotatoes", 1) })
			StorageItemLimiterMod.Source.Helpers.LimitSystemHelper.SetLimit(kitchen, d, n, true);
		RimWorld.InspectPaneUtility.OpenTab(typeof(StorageItemLimiterMod.Source.UI.ITab_Limits));
		foreach (object o in Shot(dir, "7_tab_stacks")) yield return o;
		var one = new StorageItemLimiterMod.Source.UI.SetLimitWindow(kitchen, Def("RawRice")) { forcePause = false };
		Find.WindowStack.Add(one);
		foreach (object o in Shot(dir, "8_limit_window_stacks")) yield return o;
		one.SwitchUnit(); // the box is focused here: it must show the new number
		foreach (object o in Shot(dir, "8b_limit_window_switched")) yield return o;
		one.Close(false);
		w = new StorageItemLimiterMod.Source.UI.AddLimitsWindow(kitchen) { forcePause = false };
		typeof(StorageItemLimiterMod.Source.UI.AddLimitsWindow).GetField("onlyAllowed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(w, true);
		w.Tick(Def("RawCorn"));
		w.Tick(Def("Meat_Cow"));
		w.ApplyToTicked("2", stacks: true);
		Find.WindowStack.Add(w);
		foreach (object o in Shot(dir, "9_set_limits_stacks")) yield return o;
		w.Discard();
		// Nothing changed yet, every item listed: grey Save and Fill in, full names of items not allowed here.
		w = new StorageItemLimiterMod.Source.UI.AddLimitsWindow(workshopShelf) { forcePause = false };
		Find.WindowStack.Add(w);
		foreach (object o in Shot(dir, "11_set_limits_no_changes")) yield return o;
		w.SetText(Steel, "2");
		w.Close(); // the X: asks
		var ask = Find.WindowStack.WindowOfType<StorageItemLimiterMod.Source.UI.AddLimitsWindow.DiscardQuestion>();
		if (ask != null) ask.forcePause = false;
		foreach (object o in Shot(dir, "12_discard_question")) yield return o;
		ask?.Close(false);
		w.Discard();
		// A linked shelf: its count line wraps, the window must still show both buttons.
		StorageItemLimiterMod.Source.Helpers.LimitSystemHelper.SetLimit(diningShelf, ThingDefOf.MealSimple.defName, 12, true);
		one = new StorageItemLimiterMod.Source.UI.SetLimitWindow(diningShelf, ThingDefOf.MealSimple) { forcePause = false };
		Find.WindowStack.Add(one);
		foreach (object o in Shot(dir, "10_limit_window_linked")) yield return o;
		one.Close(false);

		StorageItemLimiterMod.Source.Core.Mod.StorageItemLimiterModSettings.bHaulExtraOut = true;
		Prefs.AdaptiveTrainingEnabled = helper;
		HideMouseover = false;
		t.Info("screenshots in " + dir);
	}

	[SilTest("demo.languages", PassesWithoutMod = true, About = "The mod's windows in every language it ships; saves screenshots to SILTests/shots/languages.")]
	static IEnumerable<object> Languages(TestContext t)
	{
		foreach (object o in Colony(t)) yield return o;
		HideMouseover = true;
		string dir = System.IO.Path.Combine(TestRunner.OutputDir, "shots", "languages");
		System.IO.Directory.CreateDirectory(dir);
		KeepModWindows = true;
		StorageItemLimiterMod.Source.Helpers.LimitSystemHelper.SetLimit(kitchen, "RawRice", 2, true);
		StorageItemLimiterMod.Source.Helpers.LimitSystemHelper.SetLimit(workshopShelf, ThingDefOf.ComponentIndustrial.defName, 3, true);
		Find.Selector.ClearSelection();
		Find.Selector.Select(kitchen, false, false);
		RimWorld.InspectPaneUtility.OpenTab(typeof(StorageItemLimiterMod.Source.UI.ITab_Limits));
		LoadedLanguage before = LanguageDatabase.activeLanguage;
		try
		{
			foreach ((string folder, LoadedLanguage lang) in LanguageTests.Shipped())
			{
				if (lang == null) continue;
				LanguageDatabase.activeLanguage = lang;
				var one = new StorageItemLimiterMod.Source.UI.SetLimitWindow(kitchen, Def("RawRice")) { forcePause = false };
				Find.WindowStack.Add(one);
				foreach (object o in Shot(dir, folder + "_1")) yield return o;
				one.Close(false);
				var w = new StorageItemLimiterMod.Source.UI.AddLimitsWindow(workshopShelf) { forcePause = false };
				w.Tick(ThingDefOf.Chemfuel);
				w.ApplyToTicked("2", stacks: true);
				Find.WindowStack.Add(w);
				foreach (object o in Shot(dir, folder + "_2")) yield return o;
				w.Discard();
			}
		}
		finally
		{
			LanguageDatabase.activeLanguage = before;
			HideMouseover = false;
		}
	}

	static void ExactlyOnCell(ThingDef def, int count, int x, int z)
	{
		foreach (IntVec3 c in new[] { C(x, z), C(x + 1, z) })
			foreach (Thing th in CurMap.thingGrid.ThingsListAt(c).Where(th => th.def == def).ToList()) th.Destroy(DestroyMode.Vanish);
		Put(def, count, x, z);
	}

	public static bool HideMouseover;

	[HarmonyLib.HarmonyPatch(typeof(TooltipHandler), nameof(TooltipHandler.DoTooltipGUI))]
	static class HideTooltipPatch
	{
		static bool Prefix() => !HideMouseover;
	}

	[HarmonyLib.HarmonyPatch(typeof(MouseoverReadout), nameof(MouseoverReadout.MouseoverReadoutOnGUI))]
	static class HideMouseoverPatch
	{
		static bool Prefix() => !HideMouseover;
	}

	static IEnumerable<object> Shot(string dir, string name)
	{
		yield return Wait.DrawnFrames(40);
		UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, name + ".png"));
		yield return Wait.DrawnFrames(5);
	}
}
