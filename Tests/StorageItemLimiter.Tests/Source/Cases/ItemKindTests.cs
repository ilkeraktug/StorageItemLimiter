using System.Collections.Generic;
using System.Linq;
using RimWorld;
using StorageItemLimiterTests.Framework;
using Verse;
using static StorageItemLimiterTests.Cases.Scenario;
using static StorageItemLimiterTests.Framework.Arena;

namespace StorageItemLimiterTests.Cases;

/// <summary>Things whose label differs per instance (quality, stuff, corpse names) or that have many sibling defs.</summary>
public static class ItemKindTests
{
	[SilTest("items.quality_weapons", About = "Rifles of different quality are one row in the tree; the limit must count all of them.")]
	static IEnumerable<object> Q1(TestContext t)
	{
		ThingDef rifle = Def("Gun_AssaultRifle");
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, rifle);
		Zone_Stockpile overflow = Overflow(rifle);
		Limits.Set(zone, rifle, 2);
		QualityCategory[] qs = { QualityCategory.Awful, QualityCategory.Normal, QualityCategory.Good, QualityCategory.Excellent, QualityCategory.Legendary };
		for (int i = 0; i < qs.Length; i++) Spawn(rifle, 1, C(2 + i * 2, 8), quality: qs[i]);
		yield return Wait.Settle(() => Count(zone, rifle) * 100 + Count(overflow, rifle));
		t.ExpectEq(2, Count(zone, rifle), "rifles in limited stockpile");
		t.ExpectEq(3, Count(overflow, rifle), "rifles in overflow");
		t.ExpectEq(Count(zone, rifle), Limits.UiCount(zone, rifle), "count shown in the limit window ('current / limit')");
	}

	[SilTest("items.stuffed_apparel", About = "Parkas made of different stuff share a tree row.")]
	static IEnumerable<object> Q2(TestContext t)
	{
		ThingDef parka = Def("Apparel_Parka");
		ThingDef[] stuffs = new[] { "Cloth", "Synthread", "Leather_Plain" }.Select(s => DefDatabase<ThingDef>.GetNamedSilentFail(s)).Where(s => s != null).ToArray();
		t.Require(stuffs.Length >= 2, "need at least two stuffs for parkas");
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, parka);
		Zone_Stockpile overflow = Overflow(parka);
		Limits.Set(zone, parka, 3);
		// Colonists put on parkas lying around (cold map, outfit check), leaving too few to store: no outfit
		// changes during this test.
		foreach (Pawn w in CurMap.mapPawns.FreeColonistsSpawned)
			w.mindState.nextApparelOptimizeTick = Find.TickManager.TicksGame + 60000;
		int x = 2;
		foreach (ThingDef s in stuffs) { Spawn(parka, 1, C(x++, 8), s); Spawn(parka, 1, C(x++, 8), s); }
		int total = CountOnMap(parka);
		foreach (Thing p in CurMap.listerThings.ThingsOfDef(parka).Where(p => Rect.Contains(p.Position)))
		{
			bool found = StoreUtility.TryFindBestBetterStoreCellFor(p, Haulers[0], CurMap, StoragePriority.Unstored, Faction.OfPlayer, out IntVec3 cell);
			t.Info($"parka {p.LabelCap}: forbidden={p.IsForbidden(Faction.OfPlayer)} zoneAccepts={zone.settings.AllowedToAccept(p)} overflowAccepts={overflow.settings.AllowedToAccept(p)} bestCell={(found ? cell.ToString() : "none")} haulable={p.def.EverHaulable} inHaulList={CurMap.listerHaulables.ThingsPotentiallyNeedingHauling().Contains(p)}");
		}
		yield return Wait.Settle(() => Count(zone, parka) * 100 + Count(overflow, parka));
		if (Count(zone, parka) != 3)
		{
			foreach (Thing p in CurMap.listerThings.ThingsOfDef(parka))
				t.Info($"parka {p.LabelCap} at {p.Position} in={(zone.ContainsCell(p.Position) ? "zone" : overflow.ContainsCell(p.Position) ? "overflow" : "loose")} haulList={CurMap.listerHaulables.ThingsPotentiallyNeedingHauling().Contains(p)} validBest={p.IsInValidBestStorage()}");
			foreach (Pawn w in CurMap.mapPawns.FreeColonistsSpawned)
				foreach (Apparel a in w.apparel?.WornApparel ?? new List<Apparel>())
					if (a.def == parka) t.Info($"worn by {w.LabelShort}: {a.LabelCap}");
		}
		t.ExpectEq(3, Count(zone, parka), "parkas in limited stockpile");
		t.ExpectAtMost(total - 3, Count(overflow, parka), "parkas in overflow (colonists may wear some)");
		t.ExpectEq(Count(zone, parka), Limits.UiCount(zone, parka), "count shown in the limit window");
	}

	[SilTest("items.meat_types_are_independent")]
	static IEnumerable<object> Q3(TestContext t)
	{
		ThingDef cow = Def("Meat_Cow"), muffalo = Def("Meat_Muffalo");
		UseHaulers(1); // one hauler: this test is about separate limits per meat, not about racing haulers (see *.concurrent_haulers)
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, cow, muffalo);
		Zone_Stockpile overflow = Overflow(cow, muffalo);
		Limits.Set(zone, cow, 10);
		Spawn(cow, 30, C(2, 8));
		Spawn(muffalo, 30, C(4, 8));
		yield return Wait.Settle(() => Count(zone, cow) + Count(zone, muffalo) * 100 + Count(overflow, cow) * 10000 + Count(overflow, muffalo) * 1000000);
		foreach (ThingDef d in new[] { cow, muffalo })
			t.Info($"{d.defName}: zone={Count(zone, d)} overflow={Count(overflow, d)} loose={CountLoose(d)} total in arena={CountOnMap(d)} (spawned 30)");
		t.ExpectEq(10, Count(zone, cow), "cow meat (limited 10)");
		int muffaloLeft = CountOnMap(muffalo);
		if (muffaloLeft != 30) t.Note($"{30 - muffaloLeft} muffalo meat disappeared (eaten?)");
		t.ExpectEq(muffaloLeft, Count(zone, muffalo), "muffalo meat (no limit): all of it in the stockpile");
	}

	[SilTest("items.meals")]
	static IEnumerable<object> Q4(TestContext t) => LimitWithOverflow(t, "stockpile", ThingDefOf.MealSimple, 5, 1, 20);

	[SilTest("items.corpses", About = "Every corpse has its own name; the limit is on the corpse def row.")]
	static IEnumerable<object> Q5(TestContext t)
	{
		Corpse first = SpawnCorpse("Muffalo", C(2, 8));
		t.Require(first != null, "could not create a corpse");
		ThingDef corpseDef = first.def;
		SpawnCorpse("Muffalo", C(5, 8));
		SpawnCorpse("Muffalo", C(8, 8));
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, corpseDef);
		Zone_Stockpile overflow = Overflow(corpseDef);
		Limits.Set(zone, corpseDef, 1);
		yield return Wait.Settle(() => Count(zone, corpseDef) * 100 + Count(overflow, corpseDef));
		t.ExpectEq(1, Count(zone, corpseDef), "muffalo corpses in limited stockpile");
		t.ExpectEq(2, Count(overflow, corpseDef), "muffalo corpses in overflow");
	}

	[SilTest("items.ui_count_plain_resource", PassesWithoutMod = true, About = "Pure helper (window count), no patch involved.")]
	static IEnumerable<object> Q6(TestContext t)
	{
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
		Spawn(Steel, 40, C(22, 22));
		Spawn(Steel, 15, C(23, 22));
		yield return Wait.Ticks(1);
		t.ExpectEq(55, Limits.UiCount(zone, Steel), "count shown in the limit window");
	}
}
