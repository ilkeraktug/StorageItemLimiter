using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using StorageItemLimiterMod.Source.Core.Mod;
using Verse;
using Verse.AI;

namespace StorageItemLimiterTests.Framework;

/// <summary>
/// A cleared, flat square in the middle of the quicktest map. Every test starts with Reset():
/// everything inside is wiped, colonists become haul-only workers, and mod settings go back to defaults.
/// Coordinates passed to the builders are relative to the arena's lower-left corner.
/// </summary>
public static class Arena
{
	public const int Size = 40;

	public static Map CurMap;
	public static CellRect Rect;
	public static readonly List<Pawn> Haulers = new();
	private static Dictionary<FieldInfo, object> defaultModSettings;

	public static IntVec3 C(int x, int z) => new IntVec3(Rect.minX + x, 0, Rect.minZ + z);
	public static CellRect R(int x, int z, int w, int h) => new CellRect(Rect.minX + x, Rect.minZ + z, w, h);

	// ------------------------------------------------------------------ lifecycle

	public static void GlobalSetup()
	{
		DebugSettings.enableRandomMentalStates = false;
		DebugSettings.enableStoryteller = false;

		defaultModSettings = typeof(StorageItemLimiterModSettings)
			.GetFields(BindingFlags.Public | BindingFlags.Static)
			.Where(f => !f.IsLiteral && !f.IsInitOnly)
			.ToDictionary(f => f, f => f.GetValue(null));

		Bind();
		TestRunner.Write($"Map {CurMap.Size.x}x{CurMap.Size.z}, arena {Rect}");

		// Remove everything that could interfere: animals, visitors, other stockpiles.
		foreach (Pawn p in CurMap.mapPawns.AllPawnsSpawned.ToList())
			if (p.Faction != Faction.OfPlayer) p.Destroy(DestroyMode.Vanish);
		foreach (Zone z in CurMap.zoneManager.AllZones.ToList())
			if (z is Zone_Stockpile) z.Delete();
	}

	/// <summary>Re-acquire the map after a save was loaded.</summary>
	/// <summary>
	/// Point the arena helpers (C, R, Count, Settle…) at another map, e.g. where a gravship landed.
	/// Keeps the hauler list. Call Bind() to return to the current map.
	/// </summary>
	public static void BindTo(Map map, IntVec3 lowerLeft)
	{
		CurMap = map;
		Rect = new CellRect(lowerLeft.x, lowerLeft.z, Size, Size).ClipInsideMap(map);
	}

	public static void Bind()
	{
		CurMap = Find.CurrentMap;
		int size = Math.Min(Size, Math.Min(CurMap.Size.x, CurMap.Size.z) - 12);
		Rect = CellRect.CenteredOn(CurMap.Center, size / 2).ClipInsideMap(CurMap);
		Haulers.Clear();
	}

	public static void Reset()
	{
		if (CurMap != Find.CurrentMap) Bind();

		foreach (var kv in defaultModSettings) kv.Key.SetValue(null, kv.Value);
		KeepModWindows = false;
		OnGui = null;
		foreach (Window w in Find.WindowStack.Windows.ToList())
			if (w.GetType().Namespace?.StartsWith("StorageItemLimiterMod") == true) Find.WindowStack.TryRemove(w, false);
		Find.Selector.ClearSelection();

		foreach (Pawn p in CurMap.mapPawns.FreeColonistsSpawned)
		{
			p.jobs?.StopAll();
			p.carryTracker?.DestroyCarriedThing();
			ClearHauledInventory(p);
		}

		foreach (Zone z in CurMap.zoneManager.AllZones.ToList())
			if (z.Cells.Any(c => Rect.ExpandedBy(1).Contains(c))) z.Delete();

		foreach (IntVec3 c in Rect.ExpandedBy(1).ClipInsideMap(CurMap))
		{
			foreach (Thing t in CurMap.thingGrid.ThingsListAt(c).ToList())
			{
				if (t is Pawn p && p.Faction == Faction.OfPlayer) continue;
				if (!t.Destroyed && t.def.destroyable) t.Destroy(DestroyMode.Vanish);
			}
			CurMap.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete);
			CurMap.roofGrid.SetRoof(c, null);
			CurMap.fogGrid.Unfog(c);
		}

		// Anything haulable elsewhere on the map must not steal our haulers' attention.
		foreach (Thing t in CurMap.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver).ToList())
			if (t.Spawned && !Rect.Contains(t.Position)) t.SetForbidden(true, false);

		// Wild animals / visitors may have wandered in since the last test.
		foreach (Pawn p in CurMap.mapPawns.AllPawnsSpawned.ToList())
			if (p.Faction != Faction.OfPlayer && !p.Dead) p.Destroy(DestroyMode.Vanish);

		UseHaulers(1);
	}

	/// <summary>
	/// Empties what a colonist carries in its inventory. Pick Up And Haul hauls into the inventory; without this, a load
	/// picked up in one test would be unloaded in the next and show up as extra items there.
	/// </summary>
	public static void ClearHauledInventory(Pawn p)
	{
		p.inventory?.innerContainer.ClearAndDestroyContents();
		foreach (ThingComp comp in p.AllComps)
			if (comp.GetType().Name == "CompHauledToInventory")
			{
				object set = comp.GetType().GetMethod("GetHashSet")?.Invoke(comp, null);
				set?.GetType().GetMethod("Clear")?.Invoke(set, null);
			}
	}

	/// <summary>Exactly <paramref name="n"/> colonists will haul (and nothing else); the rest are drafted and parked outside.</summary>
	public static List<Pawn> UseHaulers(int n)
	{
		var colonists = CurMap.mapPawns.FreeColonistsSpawned.Where(p => !p.WorkTypeIsDisabled(WorkTypeDefOf.Hauling) && !p.DevelopmentalStage.Baby()).ToList();
		for (int tries = 0; colonists.Count < n && tries < 30; tries++)
		{
			Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true));
			if (p.WorkTypeIsDisabled(WorkTypeDefOf.Hauling)) { p.Destroy(); continue; }
			GenSpawn.Spawn(p, C(1, 1), CurMap);
			colonists.Add(p);
		}

		Haulers.Clear();
		int i = 0;
		foreach (Pawn p in CurMap.mapPawns.FreeColonistsSpawned.ToList())
		{
			p.jobs?.StopAll();
			p.carryTracker?.DestroyCarriedThing();
			bool hauler = i < n && colonists.Contains(p);
			if (p.drafter != null) p.drafter.Drafted = !hauler;
			SetOnlyHauling(p, hauler);
			if (hauler)
			{
				Haulers.Add(p);
				Teleport(p, C(2 + i, 1));
				i++;
			}
			else
			{
				Teleport(p, ParkingCell());
			}
		}
		return Haulers.ToList();
	}

	private static void SetOnlyHauling(Pawn p, bool haul)
	{
		if (p.workSettings == null) return;
		p.workSettings.EnableAndInitialize();
		foreach (WorkTypeDef w in DefDatabase<WorkTypeDef>.AllDefsListForReading)
		{
			if (p.WorkTypeIsDisabled(w)) continue;
			p.workSettings.SetPriority(w, haul && w == WorkTypeDefOf.Hauling ? 1 : 0);
		}
		// Needs are kept full (KeepPawnsHappy), so in its sleep hours a colonist can't sleep and just wanders instead
		// of hauling. Which tests hit those hours depends on the game clock, so tests failed at random. Work all day.
		if (p.timetable != null)
			for (int hour = 0; hour < 24; hour++)
				p.timetable.SetAssignment(hour, TimeAssignmentDefOf.Anything);
	}

	private static IntVec3 ParkingCell()
	{
		CellRect keepOut = Rect.ExpandedBy(3);
		foreach (IntVec3 c in GenRadial.RadialCellsAround(Rect.CenterCell, Rect.Width, Math.Min(60f, GenRadial.MaxRadialPatternRadius - 1f))) // 1.5 stops at ~56
			if (c.InBounds(CurMap) && !keepOut.Contains(c) && c.Standable(CurMap)) return c;
		return Rect.Min;
	}

	public static void Teleport(Pawn p, IntVec3 c)
	{
		p.Position = c;
		p.Notify_Teleported();
	}

	public static bool IsHaulJob(JobDef d) =>
		d != null && (d == JobDefOf.HaulToCell || d == JobDefOf.HaulToContainer || d.defName.IndexOf("Haul", StringComparison.OrdinalIgnoreCase) >= 0);

	// ------------------------------------------------------------------ keep the sim running

	/// <summary>UI tests: keep the mod's own windows open so the game draws them (normally pausing windows are closed).</summary>
	public static bool KeepModWindows;

	/// <summary>UI tests: code to run in the game's GUI pass every frame (e.g. popups that only show on hover).</summary>
	public static System.Action OnGui;

	public static void KeepGameRunning()
	{
		if (Find.TickManager == null) return;
		foreach (Window w in Find.WindowStack.Windows.ToList())
			if (!(KeepModWindows && w.GetType().Namespace?.StartsWith("StorageItemLimiterMod") == true))
			if (w.forcePause || w is Dialog_MessageBox || w is Dialog_NodeTree)
				Find.WindowStack.TryRemove(w, false);
		if (Find.TickManager.CurTimeSpeed != TimeSpeed.Ultrafast)
			Find.TickManager.CurTimeSpeed = TimeSpeed.Ultrafast;
	}

	public static void KeepPawnsHappy()
	{
		// After a save is loaded the arena still points at the old map until the test re-binds; use the live one.
		Map map = Find.CurrentMap;
		if (map == null || Find.TickManager.TicksGame % 60 != 0) return;
		foreach (Pawn p in map.mapPawns.FreeColonistsSpawned.ToList())
		{
			if (p.needs == null) continue;
			foreach (Need n in p.needs.AllNeeds)
			{
				if (n is Need_Mood) continue;
				try { n.CurLevelPercentage = 1f; } catch { }
			}
		}
		// An idle colonist only looks for work again when its wander ends, and on 1.5 one wander can walk to the far
		// edge of the map (2000+ ticks). Work that appears meanwhile (a limit lowered, "Haul extra out") then looks
		// like "nothing gets hauled" and the test fails at random. Cut long wanders short so haulers re-think.
		// Only colonists of the live map: after a save is loaded, Haulers still holds the old game's pawns.
		foreach (Pawn p in map.mapPawns.FreeColonistsSpawned.ToList())
		{
			if (!Haulers.Contains(p)) continue;
			Verse.AI.Job job = p.CurJob;
			if (job == null || (job.def != JobDefOf.GotoWander && job.def != JobDefOf.Wait_Wander)) continue;
			if (Find.TickManager.TicksGame - job.startTick > 300) p.jobs.EndCurrentJob(Verse.AI.JobCondition.InterruptForced);
		}
	}

	// ------------------------------------------------------------------ builders

	public static Zone_Stockpile Stockpile(CellRect cells, StoragePriority priority, params ThingDef[] allowed)
	{
		var zone = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, CurMap.zoneManager);
		CurMap.zoneManager.RegisterZone(zone);
		foreach (IntVec3 c in cells) zone.AddCell(c);
		AllowOnly(zone.settings, allowed);
		zone.settings.Priority = priority;
		return zone;
	}

	public static Building_Storage Storage(string defName, IntVec3 cell, StoragePriority priority, params ThingDef[] allowed)
	{
		ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
		if (def == null) throw new SkipException($"ThingDef '{defName}' not found");
		Thing t = ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null);
		t.SetFaction(Faction.OfPlayer);
		var b = GenSpawn.Spawn(t, cell, CurMap, Rot4.North) as Building_Storage;
		if (b == null) throw new SkipException($"'{defName}' is not a Building_Storage ({t.GetType().FullName})");
		AllowOnly(b.settings, allowed);
		b.settings.Priority = priority;
		return b;
	}

	public static void AllowOnly(StorageSettings s, ThingDef[] allowed)
	{
		s.filter.SetDisallowAll();
		foreach (SpecialThingFilterDef sf in DefDatabase<SpecialThingFilterDef>.AllDefsListForReading)
			s.filter.SetAllow(sf, true);
		foreach (ThingDef d in allowed) s.filter.SetAllow(d, true);
	}

	public static Thing Spawn(ThingDef def, int count, IntVec3 cell, ThingDef stuff = null, QualityCategory? quality = null)
	{
		if (def == null) throw new SkipException("missing ThingDef");
		Thing t = ThingMaker.MakeThing(def, stuff ?? (def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null));
		t.stackCount = Math.Min(count, def.stackLimit);
		if (quality.HasValue) t.TryGetComp<CompQuality>()?.SetQuality(quality.Value, ArtGenerationContext.Colony);
		GenPlace.TryPlaceThing(t, cell, CurMap, ThingPlaceMode.Near, out Thing placed);
		placed?.SetForbidden(false, false);
		return placed;
	}

	/// <summary>Spawn <paramref name="stacks"/> stacks in a row starting at relative (x,z).</summary>
	public static List<Thing> SpawnRow(ThingDef def, int stacks, int perStack, int x, int z)
	{
		var list = new List<Thing>();
		for (int i = 0; i < stacks; i++) list.Add(Spawn(def, perStack, C(x + i, z)));
		return list;
	}

	public static Corpse SpawnCorpse(string pawnKind, IntVec3 cell)
	{
		PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(pawnKind);
		if (kind == null) throw new SkipException($"PawnKindDef '{pawnKind}' not found");
		Pawn p = PawnGenerator.GeneratePawn(kind, null);
		GenSpawn.Spawn(p, cell, CurMap);
		p.Kill(null);
		Corpse corpse = p.Corpse;
		corpse?.SetForbidden(false, false);
		return corpse;
	}

	// ------------------------------------------------------------------ counting

	public static IEnumerable<Thing> ThingsIn(ISlotGroupParent storage) =>
		storage.AllSlotCells().SelectMany(c => CurMap.thingGrid.ThingsListAt(c)).Where(t => t.def.EverStorable(false) || t is Corpse);

	public static int Count(ISlotGroupParent storage, ThingDef def) =>
		ThingsIn(storage).Where(t => t.def == def).Sum(t => t.stackCount);

	/// <summary>All of <paramref name="def"/> inside the arena, on the ground, in storage or carried by a colonist there.</summary>
	public static int CountOnMap(ThingDef def) =>
		CurMap.listerThings.ThingsOfDef(def).Where(t => t.Spawned && Rect.Contains(t.Position)).Sum(t => t.stackCount) +
		CurMap.mapPawns.FreeColonistsSpawned.Where(p => Rect.Contains(p.Position)).Select(p => p.carryTracker?.CarriedThing).Where(t => t?.def == def).Sum(t => t.stackCount);

	/// <summary>Arena items of <paramref name="def"/> lying outside any storage.</summary>
	public static int CountLoose(ThingDef def) =>
		CurMap.listerThings.ThingsOfDef(def).Where(t => t.Spawned && Rect.Contains(t.Position) && t.Position.GetSlotGroup(CurMap) == null).Sum(t => t.stackCount);

	/// <summary>
	/// True if some loose, unforbidden item in the arena has a storage destination right now, i.e. hauling
	/// is not finished yet even if nothing moved for a while (slow-to-react colonists).
	/// </summary>
	public static bool AnyLooseItemWithDestination(out string why)
	{
		why = null;
		Pawn hauler = Haulers.FirstOrDefault(p => p.Spawned);
		if (hauler == null) return false;
		foreach (Thing t in CurMap.listerHaulables.ThingsPotentiallyNeedingHauling())
		{
			if (!t.Spawned || !Rect.Contains(t.Position) || t.IsForbidden(Faction.OfPlayer)) continue;
			if (t.Position.GetSlotGroup(CurMap) != null) continue;
			if (StoreUtility.TryFindBestBetterStorageFor(t, hauler, CurMap, StoragePriority.Unstored, Faction.OfPlayer, out IntVec3 cell, out IHaulDestination _, false))
			{
				why = $"{t.LabelCap} at {t.Position} -> {cell}";
				return true;
			}
		}
		return false;
	}
}
