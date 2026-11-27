using System;
using System.Collections.Generic;
using RimWorld;
using StorageItemLimiterTests.Framework;
using Verse;
using static StorageItemLimiterTests.Framework.Arena;

namespace StorageItemLimiterTests.Cases;

/// <summary>Shared building blocks for the cases.</summary>
public static class Scenario
{
	public static ThingDef Steel => ThingDefOf.Steel;
	public static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamedSilentFail(name) ?? throw new SkipException($"ThingDef '{name}' not found");

	/// <summary>A low-priority stockpile far from everything that takes whatever the limited storage refuses.</summary>
	public static Zone_Stockpile Overflow(params ThingDef[] defs) => Stockpile(R(32, 2, 6, 6), StoragePriority.Low, defs);

	public static ISlotGroupParent MakeStorage(string kind, ThingDef def, StoragePriority priority = StoragePriority.Important)
	{
		switch (kind)
		{
			case "stockpile": return Stockpile(R(22, 22, 4, 4), priority, def);
			case "dumping": return MakeDumping(def, priority);
			case "shelf": return Storage("Shelf", C(22, 24), priority, def);
			case "smallshelf": return Storage("ShelfSmall", C(22, 24), priority, def);
			case "hopper": return Storage("Hopper", C(22, 24), priority, def);
			case "styledshelf": return StyledShelf(def, priority);
			default: throw new ArgumentException(kind);
		}
	}

	/// <summary>A shelf in Ideology's techist style: same def as the plain shelf, different look.</summary>
	private static Building_Storage StyledShelf(ThingDef def, StoragePriority priority)
	{
		if (!ModsConfig.IdeologyActive) throw new SkipException("Ideology not active");
		ThingStyleDef style = DefDatabase<ThingStyleDef>.GetNamedSilentFail("Techist_Shelf") ?? throw new SkipException("ThingStyleDef 'Techist_Shelf' not found");
		Building_Storage shelf = Storage("Shelf", C(22, 24), priority, def);
		shelf.StyleDef = style;
		return shelf;
	}

	private static Zone_Stockpile MakeDumping(ThingDef def, StoragePriority priority)
	{
		var zone = new Zone_Stockpile(StorageSettingsPreset.DumpingStockpile, CurMap.zoneManager);
		CurMap.zoneManager.RegisterZone(zone);
		foreach (IntVec3 c in R(22, 22, 4, 4)) zone.AddCell(c);
		AllowOnly(zone.settings, new[] { def });
		zone.settings.Priority = priority;
		return zone;
	}

	/// <summary>
	/// Classic check: limited storage (high priority) + overflow (low priority), loose items far away, N haulers.
	/// Correct behaviour: limited ends with exactly min(limit, total); overflow gets the rest; nothing left on the floor.
	/// </summary>
	public static IEnumerable<object> LimitWithOverflow(TestContext t, string kind, ThingDef def, int limit, int stacks, int perStack, int haulers = 1)
	{
		UseHaulers(haulers);
		ISlotGroupParent limited = MakeStorage(kind, def);
		Zone_Stockpile overflow = Overflow(def);
		Limits.Set(limited, def, limit);
		SpawnRow(def, stacks, perStack, 2, 8);
		int total = CountOnMap(def);
		t.Info($"{kind}: limit {(limit < 0 ? "∞" : limit.ToString())}, {stacks} stack(s) x {perStack} = {total} {def.defName}, {haulers} hauler(s)");

		yield return Wait.Settle(() => Count(limited, def) * 10000 + Count(overflow, def));

		int expected = limit < 0 ? total : Math.Min(limit, total);
		int end = CountOnMap(def);
		if (end != total) t.Note($"{total - end} {def.defName} disappeared during the test (eaten/rotted/destroyed)");
		t.ExpectEq(expected, Count(limited, def), $"{def.defName} in limited {kind}");
		t.ExpectEq(Math.Max(0, end - expected), Count(overflow, def), $"{def.defName} in overflow stockpile");
		t.ExpectEq(0, CountLoose(def), $"{def.defName} left on the floor");
	}

	/// <summary>
	/// Proves a limit is not just stored but enforced: spawns more <paramref name="def"/> far away and checks
	/// the storage ends with exactly <paramref name="limit"/>. (A test that only reads the stored number would
	/// also pass with the mod's patches removed — see the control run.)
	/// </summary>
	public static IEnumerable<object> ExpectEnforced(TestContext t, ISlotGroupParent storage, ThingDef def, int limit, string what)
	{
		if (Haulers.Count == 0) UseHaulers(1);
		int before = Count(storage, def);
		int left = Math.Max(15, limit - before + 15);
		for (int i = 0; left > 0; i++)
		{
			int n = Math.Min(left, def.stackLimit);
			Spawn(def, n, C(30 + i, 37));
			left -= n;
		}
		yield return Wait.Settle(() => Count(storage, def));
		t.ExpectEq(limit, Count(storage, def), $"{what}: limit enforced by colonists");
	}
}
