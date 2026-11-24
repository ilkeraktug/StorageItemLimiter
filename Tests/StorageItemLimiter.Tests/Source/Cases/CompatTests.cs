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

	/// <summary>Take off and land the ship 18 cells north on the same map (the real capture + placement code).</summary>
	static IEnumerable<object> Fly(TestContext t, Building_GravEngine engine, params Thing[] mustBeAboard)
	{
		yield return Wait.Ticks(2);
		engine.ForceSubstructureDirty();
		var launchInfo = HarmonyLib.AccessTools.Field(typeof(Building_GravEngine), "launchInfo");
		if (launchInfo.GetValue(engine) == null) launchInfo.SetValue(engine, System.Activator.CreateInstance(launchInfo.FieldType));
		Gravship ship = GravshipUtility.GenerateGravship(engine);
		t.Require(ship?.Things != null, "GenerateGravship returned nothing");
		t.Info($"gravship took off with {ship.Things.Count()} things: {string.Join(", ", ship.Things.Select(x => x.def.defName).Distinct())}");
		foreach (Thing th in mustBeAboard)
			t.Require(ship.Things.Contains(th), $"test setup: {th.LabelCap} was not taken aboard");
		yield return Wait.Ticks(2);
		GravshipPlacementUtility.PlaceGravshipInMap(ship, C(9, 27), CurMap, out List<Thing> _);
		yield return Wait.Ticks(2);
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
