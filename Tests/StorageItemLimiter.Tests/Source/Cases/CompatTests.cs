using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using StorageItemLimiterTests.Framework;
using Verse;
using static StorageItemLimiterTests.Cases.Scenario;
using static StorageItemLimiterTests.Framework.Arena;

namespace StorageItemLimiterTests.Cases;

/// <summary>DLC + other-mod interactions.</summary>
public static class CompatTests
{
#if !RW_1_5 // gravships came with 1.6 (Odyssey)
	// ------------------------------------------------------------------ Odyssey gravship

	/// <summary>Ship floor R(4,4,14,12) with grav engine, thruster and pilot console. Anything placed on it flies along.</summary>
	static Building_GravEngine BuildShip(TestContext t)
	{
		if (!ModsConfig.OdysseyActive) t.Skip("Odyssey not active");
		TerrainDef substructure = DefDatabase<TerrainDef>.GetNamedSilentFail("Substructure");
		t.Require(substructure != null, "Substructure terrain not found");
		// Foundations can't go under an existing floor: strip the arena's concrete first.
		foreach (IntVec3 c in R(4, 4, 14, 12))
		{
			CurMap.terrainGrid.RemoveTopLayer(c, false);
			CurMap.terrainGrid.SetFoundation(c, substructure);
		}
		t.Require(CurMap.terrainGrid.FoundationAt(C(9, 9)) == substructure, "test setup: substructure foundation not placed");
		Thing engine = ThingMaker.MakeThing(ThingDefOf.GravEngine);
		engine.SetFaction(Faction.OfPlayer);
		GenSpawn.Spawn(engine, C(9, 9), CurMap, Rot4.North);
		foreach (var (defName, cell, rot) in new[] { ("SmallThruster", C(10, 5), Rot4.South), ("PilotConsole", C(6, 12), Rot4.North) })
		{
			ThingDef partDef = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
			if (partDef == null) { t.Note($"{defName} not found"); continue; }
			Thing part = ThingMaker.MakeThing(partDef, partDef.MadeFromStuff ? GenStuff.DefaultStuffFor(partDef) : null);
			part.SetFaction(Faction.OfPlayer);
			GenSpawn.Spawn(part, cell, CurMap, rot);
		}
		return (Building_GravEngine)engine;
	}

	public class Flight { public Gravship Ship; }

	/// <summary>Real takeoff: captures everything on the ship floor (the original stockpiles are deleted).</summary>
	static IEnumerable<object> TakeOff(TestContext t, Building_GravEngine engine, Flight flight, params Thing[] mustBeAboard)
	{
		yield return Wait.Ticks(2);
		engine.ForceSubstructureDirty();
		var launchInfo = HarmonyLib.AccessTools.Field(typeof(Building_GravEngine), "launchInfo");
		if (launchInfo.GetValue(engine) == null) launchInfo.SetValue(engine, System.Activator.CreateInstance(launchInfo.FieldType));
		flight.Ship = GravshipUtility.GenerateGravship(engine);
		t.Require(flight.Ship?.Things != null, "GenerateGravship returned nothing");
		t.Info($"gravship took off with {flight.Ship.Things.Count()} things: {string.Join(", ", flight.Ship.Things.Select(x => x.def.defName).Distinct())}");
		foreach (Thing th in mustBeAboard)
			t.Require(flight.Ship.Things.Contains(th), $"test setup: {th.LabelCap} was not taken aboard");
		yield return Wait.Ticks(2);
	}

	/// <summary>Real landing: the engine ends up at <paramref name="engineCell"/> on <paramref name="map"/>.</summary>
	static IEnumerable<object> Land(Gravship ship, Map map, IntVec3 engineCell)
	{
		GravshipPlacementUtility.PlaceGravshipInMap(ship, engineCell, map, out List<Thing> _);
		yield return Wait.Ticks(2);
	}

	/// <summary>Take off and land the ship 18 cells north on the same map.</summary>
	static IEnumerable<object> Fly(TestContext t, Building_GravEngine engine, params Thing[] mustBeAboard)
	{
		var flight = new Flight();
		foreach (object o in TakeOff(t, engine, flight, mustBeAboard)) yield return o;
		foreach (object o in Land(flight.Ship, CurMap, C(9, 9) + ShipOffset)) yield return o;
	}

	static readonly IntVec3 ShipOffset = new IntVec3(0, 0, 18);

	[SilTest("compat.gravship_move_keeps_shelf_limits", About = "Moving a gravship despawns and respawns its buildings; shelf limits must survive the trip.")]
	static IEnumerable<object> G1(TestContext t)
	{
		Building_GravEngine engine = BuildShip(t);
		Building_Storage shelf = Storage("Shelf", C(14, 7), StoragePriority.Important, Steel);
		Limits.Set(shelf, Steel, 4);
		foreach (object o in Fly(t, engine, shelf)) yield return o;
		t.Require(shelf.Spawned && shelf.Position == C(14, 7) + ShipOffset, $"test setup: shelf not at landing spot (spawned={shelf.Spawned}, at {shelf.Position})");
		t.ExpectEq(4, Limits.Get(shelf, Steel), "shelf limit after gravship move");
		UseHaulers(1);
		SpawnRow(Steel, 1, 75, 2, 30);
		yield return Wait.Settle(() => Count(shelf, Steel));
		t.ExpectEq(4, Count(shelf, Steel), "steel hauled onto the shelf after landing");
	}

	[SilTest("compat.gravship_move_keeps_stockpile_limits", About = "Zones on the ship are transferred by the gravship code; limits are keyed by zone ID.")]
	static IEnumerable<object> G2(TestContext t)
	{
		Building_GravEngine engine = BuildShip(t);
		Zone_Stockpile zone = Stockpile(R(12, 11, 3, 3), StoragePriority.Important, Steel);
		int oldId = zone.ID;
		Limits.Set(zone, Steel, 6);
		foreach (object o in Fly(t, engine)) yield return o;
		Zone_Stockpile landed = (C(13, 12) + ShipOffset).GetZone(CurMap) as Zone_Stockpile;
		t.Require(landed != null, "no stockpile at the landing spot");
		t.Info($"zone before #{oldId}, after #{landed.ID}");
		t.ExpectEq(6, Limits.Get(landed, Steel), "stockpile limit after gravship move");
		foreach (object o in ExpectEnforced(t, landed, Steel, 6, "landed stockpile")) yield return o;
	}

	[SilTest("compat.gravship_move_keeps_linked_shelves", About = "Gravship copies storage groups; linked shelves must stay linked and keep their shared limit.")]
	static IEnumerable<object> G3(TestContext t)
	{
		Building_GravEngine engine = BuildShip(t);
		Building_Storage a = Storage("Shelf", C(13, 7), StoragePriority.Important, Steel);
		Building_Storage b = Storage("Shelf", C(13, 13), StoragePriority.Important, Steel);
		StorageGroup group = CurMap.storageGroups.NewGroup("siltest");
		group.InitFrom(a);
		StorageGroupUtility.SetStorageGroup(a, group);
		StorageGroupUtility.SetStorageGroup(b, group);
		Limits.Set(a, Steel, 5);
		foreach (object o in Fly(t, engine, a, b)) yield return o;
		t.Expect(a.storageGroup != null && a.storageGroup == b.storageGroup, "shelves are no longer linked after landing");
		t.ExpectEq(5, Limits.Get(a, Steel), "limit on shelf A after landing");
		t.ExpectEq(5, Limits.Get(b, Steel), "limit on shelf B after landing");
		Limits.Set(a, Steel, 2);
		t.ExpectEq(2, Limits.Get(b, Steel), "changing A after landing still updates linked B");
		UseHaulers(1);
		Spawn(Steel, 30, C(30, 37));
		yield return Wait.Settle(() => Count(a, Steel) * 1000 + Count(b, Steel));
		t.ExpectEq(2, Count(a, Steel) + Count(b, Steel), "linked group (limit 2) after landing: limit enforced by colonists");
	}

	/// <summary>A stockpile, a shelf and a linked shelf pair on the ship, all limited, plus a hauler aboard.</summary>
	class ShipCargo
	{
		public int ZoneId;
		public Building_Storage Shelf, LinkedA, LinkedB;
		public string HaulerId;
	}

	static ShipCargo LoadShip(TestContext t)
	{
		var c = new ShipCargo();
		Zone_Stockpile zone = Stockpile(R(12, 11, 3, 3), StoragePriority.Important, Steel);
		c.ZoneId = zone.ID;
		Limits.Set(zone, Steel, 6);
		c.Shelf = Storage("Shelf", C(14, 7), StoragePriority.Important, Steel);
		Limits.Set(c.Shelf, Steel, 4);
		c.LinkedA = Storage("Shelf", C(5, 7), StoragePriority.Important, Steel);
		c.LinkedB = Storage("Shelf", C(5, 9), StoragePriority.Important, Steel);
		StorageGroup group = CurMap.storageGroups.NewGroup("siltest");
		group.InitFrom(c.LinkedA);
		StorageGroupUtility.SetStorageGroup(c.LinkedA, group);
		StorageGroupUtility.SetStorageGroup(c.LinkedB, group);
		Limits.Set(c.LinkedA, Steel, 3);
		Pawn hauler = UseHaulers(1)[0];
		Teleport(hauler, C(8, 13)); // on the ship floor: flies along
		c.HaulerId = hauler.ThingID;
		return c;
	}

	/// <summary>After landing with the engine at <paramref name="engine"/> on <paramref name="map"/>: limits are there and the colonist who flew along obeys them.</summary>
	static IEnumerable<object> CheckLanded(TestContext t, ShipCargo c, Map map, IntVec3 engine)
	{
		IntVec3 offset = engine - C(9, 9);
		Zone_Stockpile zone = (C(13, 12) + offset).GetZone(map) as Zone_Stockpile;
		Building_Storage shelf = map.thingGrid.ThingAt<Building_Storage>(C(14, 7) + offset);
		Building_Storage la = map.thingGrid.ThingAt<Building_Storage>(C(5, 7) + offset);
		Building_Storage lb = map.thingGrid.ThingAt<Building_Storage>(C(5, 9) + offset);
		t.Require(zone != null && shelf != null && la != null && lb != null, "test setup: ship contents not found at the landing spot");
		t.Info($"stockpile #{c.ZoneId} landed as #{zone.ID}");
		t.ExpectEq(6, Limits.Get(zone, Steel), "stockpile limit after landing");
		t.ExpectEq(4, Limits.Get(shelf, Steel), "shelf limit after landing");
		t.ExpectEq(3, Limits.Get(la, Steel), "linked shelf A limit after landing");
		t.ExpectEq(3, Limits.Get(lb, Steel), "linked shelf B limit after landing");

		Pawn hauler = map.mapPawns.FreeColonistsSpawned.FirstOrDefault(p => p.ThingID == c.HaulerId);
		t.Require(hauler != null, "test setup: the colonist who flew along is not on the landing map");

		Map homeMap = CurMap;
		CellRect homeRect = Rect;
		var homeHaulers = Haulers.ToList();
		try
		{
			BindTo(map, C(0, 0) + offset);
			Haulers.Clear();
			Haulers.Add(hauler);
			// On the ship floor, next to the engine. The landing map is freshly generated: a spot further away can be
			// fogged or walled off (seeds 5 and 8 on 1.6 put it where nobody can haul it).
			Spawn(Steel, 30, C(9, 14));
			yield return Wait.Settle(() => Count(zone, Steel) * 10000 + Count(shelf, Steel) * 100 + Count(la, Steel) + Count(lb, Steel));
			t.ExpectEq(6, Count(zone, Steel), "steel hauled into the landed stockpile");
			t.ExpectEq(4, Count(shelf, Steel), "steel hauled onto the landed shelf");
			t.ExpectEq(3, Count(la, Steel) + Count(lb, Steel), "steel hauled onto the landed linked shelves");
		}
		finally
		{
			CurMap = homeMap;
			Rect = homeRect;
			Haulers.Clear();
			Haulers.AddRange(homeHaulers);
		}
	}

	[SilTest("compat.gravship_to_other_map_keeps_limits", About = "Takeoff deletes the stockpiles; landing on ANOTHER map recreates them with the same ID. Limits of stockpiles, shelves and linked shelves must come along.")]
	static IEnumerable<object> G4(TestContext t)
	{
		Building_GravEngine engine = BuildShip(t);
		ShipCargo cargo = LoadShip(t);
		var flight = new Flight();
		foreach (object o in TakeOff(t, engine, flight, cargo.Shelf, cargo.LinkedA, cargo.LinkedB)) yield return o;

		Map home = CurMap;
		PlanetTile tile = TileFinder.RandomSettlementTileFor(Faction.OfPlayer, false, null);
		Settlement settlement = SettleUtility.AddNewHome(tile, Faction.OfPlayer);
		Map other = GetOrGenerateMapUtility.GetOrGenerateMap(tile, new IntVec3(100, 1, 100), null, null, false);
		Current.Game.CurrentMap = home;
		t.Require(other != null && other != home, "test setup: no second map");
		t.Info($"second map {other.Size.x}x{other.Size.z} at tile {tile}");
		try
		{
			IntVec3 engineCell = other.Center;
			foreach (object o in Land(flight.Ship, other, engineCell)) yield return o;
			foreach (object o in CheckLanded(t, cargo, other, engineCell)) yield return o;
		}
		finally
		{
			Current.Game.CurrentMap = home;
			if (Find.Maps.Contains(other)) Current.Game.DeinitAndRemoveMap(other, false);
			if (settlement != null && !settlement.Destroyed) settlement.Destroy();
		}
	}

	[SilTest("compat.gravship_save_midflight_keeps_limits", About = "Save and load while the ship is in the air (stockpiles exist only inside the ship), then land.")]
	static IEnumerable<object> G5(TestContext t)
	{
		// The flying ship here is assembled by the test (no launch animation data); when the world map happens to
		// be drawn during the flight, vanilla Gravship.get_Material throws. Game/test artifact, not this mod.
		t.ToleratedErrors.Add("Exception drawing Gravship");
		Building_GravEngine engine = BuildShip(t);
		ShipCargo cargo = LoadShip(t);
		var flight = new Flight();
		foreach (object o in TakeOff(t, engine, flight, cargo.Shelf, cargo.LinkedA, cargo.LinkedB)) yield return o;

		// A real flight is a Gravship world object travelling on the planet; that's what gets saved.
		// Destination must be a different, far tile: if it equals the current tile the ship "arrives" at once and
		// the game opens the interactive landing screen (waits for a click forever).
		// A random tile can be close enough to arrive within the first ticks after loading: take the farthest of many.
		PlanetTile destination = TileFinder.RandomSettlementTileFor(Faction.OfPlayer, false, null);
		float farthest = Find.WorldGrid.ApproxDistanceInTiles(CurMap.Tile, destination);
		for (int i = 0; i < 40; i++)
		{
			PlanetTile candidate = TileFinder.RandomSettlementTileFor(Faction.OfPlayer, false, null);
			float d = Find.WorldGrid.ApproxDistanceInTiles(CurMap.Tile, candidate);
			if (d > farthest) { farthest = d; destination = candidate; }
		}
		t.Info($"flight destination {farthest:F0} tiles away");
		flight.Ship.Tile = CurMap.Tile;
		HarmonyLib.AccessTools.Field(typeof(Gravship), "initialTile")?.SetValue(flight.Ship, CurMap.Tile);
		HarmonyLib.AccessTools.Field(typeof(Gravship), "destinationTile")?.SetValue(flight.Ship, destination);
		if (!Find.WorldObjects.Contains(flight.Ship)) Find.WorldObjects.Add(flight.Ship);
		Game old = Current.Game;
		GameDataSaveLoader.SaveGame("siltest_midflight");
		yield return Wait.Frames(5);
		GameDataSaveLoader.LoadGame("siltest_midflight");
		yield return Wait.NewGame(old);
		Bind();
		t.Info("saved and loaded while in flight");

		Gravship ship = Find.WorldObjects.AllWorldObjects.OfType<Gravship>().FirstOrDefault() ?? Current.Game.Gravship;
		t.Require(ship != null, "test setup: no gravship in flight after loading");
		t.Info($"gravship in flight after load: {ship.Things.Count()} things");
		IntVec3 engineCell = C(9, 9) + ShipOffset;
		foreach (object o in Land(ship, CurMap, engineCell)) yield return o;
		if (Find.WorldObjects.Contains(ship)) Find.WorldObjects.Remove(ship);
		foreach (object o in CheckLanded(t, cargo, CurMap, engineCell)) yield return o;
	}

#endif

	// ------------------------------------------------------------------ Biotech mechs

	[SilTest("compat.mech_hauler_respects_limit", About = "Steam report: items ignored the limit, maybe because mechs did the hauling. A Lifter mech is the only hauler; the limit must hold.")]
	static IEnumerable<object> Mech(TestContext t)
	{
		if (!ModsConfig.BiotechActive) t.Skip("Biotech not active");
		PawnKindDef lifter = DefDatabase<PawnKindDef>.GetNamedSilentFail("Mech_Lifter");
		if (lifter == null) t.Skip("Mech_Lifter not found");
		UseHaulers(0);
		Pawn overseer = CurMap.mapPawns.FreeColonistsSpawned.FirstOrDefault(p => !p.DevelopmentalStage.Baby() && p.health.hediffSet.GetBrain() != null);
		t.Require(overseer != null, "test setup: no colonist to be the mechanitor");
		Hediff addedLink = null;
		if (!MechanitorUtility.IsMechanitor(overseer))
			addedLink = overseer.health.AddHediff(HediffDefOf.MechlinkImplant, overseer.health.hediffSet.GetBrain());
		Pawn mech = PawnGenerator.GeneratePawn(new PawnGenerationRequest(lifter, Faction.OfPlayer));
		GenSpawn.Spawn(mech, C(2, 1), CurMap);
		try
		{
			overseer.relations.AddDirectRelation(PawnRelationDefOf.Overseer, mech);
			t.Require(mech.GetOverseer() == overseer, "test setup: the mech has no overseer");
			Haulers.Add(mech);

			Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
			Zone_Stockpile overflow = Overflow(Steel);
			Limits.Set(zone, Steel, 10);
			SpawnRow(Steel, 2, 75, 2, 8);
			yield return Wait.Settle(() => Count(zone, Steel) * 1000 + Count(overflow, Steel));
			t.Require(Count(zone, Steel) + Count(overflow, Steel) > 0, "test setup: the mech hauled nothing");
			t.ExpectEq(10, Count(zone, Steel), "steel in the limited stockpile (mech hauler)");
			t.ExpectEq(140, Count(overflow, Steel), "steel in overflow (mech hauler)");
		}
		finally
		{
			Haulers.Remove(mech);
			if (!mech.Destroyed) mech.Destroy(DestroyMode.Vanish);
			if (addedLink != null && overseer.health.hediffSet.hediffs.Contains(addedLink)) overseer.health.RemoveHediff(addedLink);
		}
	}

	// ------------------------------------------------------------------ stack-size mods

	[SilTest("compat.big_stacks_respect_limit", About = "Stack-size mods (OgreStacks, Increased Stack...) let one stack hold hundreds. Simulated: steel stacks up to 750 during the test.")]
	static IEnumerable<object> BigStacks(TestContext t)
	{
		int oldLimit = Steel.stackLimit;
		Steel.stackLimit = 750;
		try
		{
			Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
			Zone_Stockpile overflow = Overflow(Steel);
			Limits.Set(zone, Steel, 10);
			Spawn(Steel, 750, C(2, 8));
			// One hauler moving 750 steel takes many trips: ~12k ticks on 1.7, close to the default 20k timeout.
			const int timeout = 60000;
			yield return Wait.Settle(() => Count(zone, Steel) * 1000 + Count(overflow, Steel), timeoutTicks: timeout);
			t.ExpectEq(10, Count(zone, Steel), "steel in the limited stockpile (stack of 750, limit 10)");
			t.ExpectEq(740, Count(overflow, Steel), "steel in overflow");
			Limits.Set(zone, Steel, 200);
			yield return Wait.Settle(() => Count(zone, Steel) * 1000 + Count(overflow, Steel), timeoutTicks: timeout);
			t.ExpectEq(200, Count(zone, Steel), "steel after raising the limit to 200 (more than a vanilla stack)");
		}
		finally
		{
			Steel.stackLimit = oldLimit;
		}
	}

	// ------------------------------------------------------------------ Adaptive Storage

	static ThingDef AdaptiveStorageDef(ThingDef mustAllow)
	{
		if (!ModsConfig.IsActive("adaptive.storage.framework")) throw new SkipException("Adaptive Storage Framework not active");
		ThingDef def = DefDatabase<ThingDef>.AllDefsListForReading
			.Where(d => d.thingClass != null && d.thingClass.FullName == "AdaptiveStorage.ThingClass" && !d.IsBlueprint && !d.IsFrame && d.building != null)
			.Where(d => d.building.fixedStorageSettings?.filter == null || d.building.fixedStorageSettings.filter.Allows(mustAllow))
			.OrderBy(d => d.size.Area)
			.FirstOrDefault();
		if (def == null) throw new SkipException($"no Adaptive Storage building that accepts {mustAllow.defName} (need a content module)");
		return def;
	}

	[SilTest("compat.adaptive_storage_limit", About = "Limits on an Adaptive Storage building (mod currently skips AS on purpose).")]
	static IEnumerable<object> A1(TestContext t)
	{
		ThingDef def = AdaptiveStorageDef(Steel);
		t.Info($"using {def.defName} ({def.size.x}x{def.size.z})");
		Building_Storage box = Storage(def.defName, C(22, 24), StoragePriority.Important, Steel);
		Zone_Stockpile overflow = Overflow(Steel);
		Limits.Set(box, Steel, 10);
		SpawnRow(Steel, 1, 75, 2, 8);
		yield return Wait.Settle(() => Count(box, Steel) * 1000 + Count(overflow, Steel));
		t.ExpectEq(10, Count(box, Steel), $"steel in {def.defName}");
		t.ExpectEq(65, Count(overflow, Steel), "steel in overflow");
	}

	/// <summary>An item the spawned building really accepts (asked through Accepts with only that item allowed):
	/// steel when possible, otherwise a stackable item, otherwise any simple item (stone chunks don't stack).</summary>
	static ThingDef ItemFor(Building_Storage building)
	{
		StorageSettings parent = building.GetParentStoreSettings();
		var candidates = DefDatabase<ThingDef>.AllDefsListForReading
			.Where(d => d.category == ThingCategory.Item && d.EverStorable(false) && !d.MadeFromStuff &&
			            !d.IsCorpse && d.thingClass != typeof(MinifiedThing) && !d.destroyOnDrop &&
			            (parent == null || parent.AllowedToAccept(d)))
			.OrderBy(d => d == Steel ? 0 : d.stackLimit >= 5 ? 1 : 2).ThenBy(d => d.defName);
		foreach (ThingDef d in candidates)
		{
			building.settings.filter.SetDisallowAll();
			building.settings.filter.SetAllow(d, true);
			Thing probe = ThingMaker.MakeThing(d);
			if (building.Accepts(probe)) return d;
		}
		return null;
	}

	static Building_Storage SpawnWithDefaultSettings(ThingDef def, IntVec3 cell)
	{
		Thing t = ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null);
		t.SetFaction(Faction.OfPlayer);
		return GenSpawn.Spawn(t, cell, CurMap, Rot4.North) as Building_Storage;
	}

	[SilTest("compat.adaptive_storage_every_building", About = "Every Adaptive Storage building that is loaded (all installed modules): a limit of 3 on an item it takes must hold. Steam users asked for this most (medicine cabinet, pots, baskets...).")]
	static IEnumerable<object> A3(TestContext t)
	{
		if (!ModsConfig.IsActive("adaptive.storage.framework")) t.Skip("Adaptive Storage Framework not active");
		List<ThingDef> buildings = DefDatabase<ThingDef>.AllDefsListForReading
			.Where(d => d.thingClass != null && d.thingClass.FullName == "AdaptiveStorage.ThingClass" && !d.IsBlueprint && !d.IsFrame && d.building != null)
			.OrderBy(d => d.defName)
			.ToList();
		if (buildings.Count == 0) t.Skip("no Adaptive Storage buildings loaded (need a content module)");
		// Adaptive Storage bug on RimWorld 1.7, in its own drawing code: StorageRenderer.GetColorFromRecipe ->
		// PooledList calls List.EnsureCapacity, which the 1.7 runtime doesn't have. Not ours; counted below.
		t.ToleratedErrors.Add("List`1.EnsureCapacity");
		foreach (object o in EveryBuilding(t, buildings, "Adaptive Storage")) yield return o;
		if (t.ToleratedErrorCount > 0) t.Note($"Adaptive Storage logged {t.ToleratedErrorCount} drawing error(s) (List.EnsureCapacity, its own 1.7 bug)");
	}

	/// <summary>Spawns each storage building with its default settings, limits an item it takes to 3, and checks
	/// colonists stop at 3 (batches of 6 buildings, 12 items each, overflow takes the rest).</summary>
	public static IEnumerable<object> EveryBuilding(TestContext t, List<ThingDef> buildings, string what)
	{
		t.Info($"{buildings.Count} {what} building(s): {string.Join(", ", buildings.Select(d => d.defName))}");

		const int limit = 3, perBuilding = 12, batchSize = 6;
		int checkedCount = 0;
		var skipped = new List<string>();
		var passedNames = new List<string>();
		for (int start = 0; start < buildings.Count; start += batchSize)
		{
			if (start > 0) Reset();
			UseHaulers(2);
			var placed = new List<(ThingDef def, Building_Storage storage, ThingDef item)>();
			for (int i = 0; i < batchSize && start + i < buildings.Count; i++)
			{
				ThingDef def = buildings[start + i];
				if (def.size.x > 5 || def.size.z > 5) { skipped.Add($"{def.defName} (size {def.size.x}x{def.size.z})"); continue; }
				Building_Storage storage = SpawnWithDefaultSettings(def, C(3 + i * 6, 26));
				if (storage == null) { skipped.Add($"{def.defName} (not a Building_Storage)"); continue; }
				ThingDef item = ItemFor(storage);
				if (item == null) { skipped.Add($"{def.defName} (no simple item it accepts)"); storage.Destroy(); continue; }
				AllowOnly(storage.settings, new[] { item });
				storage.settings.Priority = StoragePriority.Important;
				Limits.Set(storage, item, limit);
				placed.Add((def, storage, item));
			}
			if (placed.Count == 0) continue;

			ThingDef[] items = placed.Select(p => p.item).Distinct().ToArray();
			Zone_Stockpile overflow = Overflow(items);
			for (int i = 0; i < placed.Count; i++)
			{
				ThingDef item = placed[i].item;
				for (int left = perBuilding, k = 0; left > 0; k++)
				{
					int n = System.Math.Min(left, item.stackLimit);
					Thing spawned = Spawn(item, n, C(3 + i * 6 + k % 4, 6 + k / 4));
					// Items like stone chunks are only hauled when marked for hauling (vanilla rule).
					if (spawned != null && !item.alwaysHaulable && CurMap.designationManager.DesignationOn(spawned, DesignationDefOf.Haul) == null)
						CurMap.designationManager.AddDesignation(new Designation(spawned, DesignationDefOf.Haul));
					left -= n;
				}
			}
			yield return Wait.Settle(() => placed.Sum(p => Count(p.storage, p.item)) * 1000 + items.Sum(d => Count(overflow, d)));
			foreach (var (def, storage, item) in placed)
			{
				if (Count(storage, item) != limit)
					t.Info($"{def.defName}: {Count(storage, item)} {item.defName} stored, {Count(overflow, item)} in overflow, {CountLoose(item)} loose; accepts now: {storage.Accepts(ThingMaker.MakeThing(item))}, limit {Limits.Get(storage, item)}");
				t.ExpectEq(limit, Count(storage, item), $"{def.defName}: {item.defName} with limit {limit}");
				passedNames.Add($"{def.defName}={item.defName}");
				checkedCount++;
			}
		}
		if (skipped.Count > 0) t.Note($"not checked: {string.Join("; ", skipped)}");
		t.Info($"checked {checkedCount} of {buildings.Count} buildings: {string.Join(", ", passedNames)}");
		t.Require(checkedCount > 0, $"test setup: no {what} building could be checked");
	}

	[SilTest("compat.adaptive_storage_present_keeps_other_limits", About = "Code-review bug: the store-cell prefix gives up (runs vanilla) as soon as it meets an AS slot group, so ALL limits are ignored.")]
	static IEnumerable<object> A2(TestContext t)
	{
		ThingDef def = AdaptiveStorageDef(ThingDefOf.WoodLog);
		Storage(def.defName, C(16, 24), StoragePriority.Critical, ThingDefOf.WoodLog);
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
		Zone_Stockpile overflow = Overflow(Steel);
		Limits.Set(zone, Steel, 10);
		SpawnRow(Steel, 1, 75, 2, 8);
		yield return Wait.Settle(() => Count(zone, Steel) * 1000 + Count(overflow, Steel));
		t.ExpectEq(10, Count(zone, Steel), "steel in limited stockpile while an AS building exists");
	}
}
