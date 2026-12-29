using System.Collections.Generic;
using System.Linq;
using RimWorld;
using StorageItemLimiterTests.Framework;
using Verse;
using static StorageItemLimiterTests.Cases.Scenario;
using static StorageItemLimiterTests.Framework.Arena;

namespace StorageItemLimiterTests.Cases;

/// <summary>
/// Other Workshop mods players asked about. Each test skips unless its mod is loaded; Tests/run-compat.sh runs the
/// whole suite once per mod (so every other test also runs with that mod) and these tests check the mod itself.
/// </summary>
public static class ModCompatTests
{
	static bool AnyActive(params string[] packageIds) => packageIds.Any(ModsConfig.IsActive);

	/// <summary>Items in colonists' inventories (Pick Up And Haul carries loads there, not in the hands).</summary>
	static int InInventories(ThingDef def) =>
		CurMap.mapPawns.FreeColonistsSpawned.Sum(p => p.inventory?.innerContainer.Where(x => x.def == def).Sum(x => x.stackCount) ?? 0);

	// ------------------------------------------------------------------ Pick Up And Haul

	static readonly string[] PickUpAndHaul = { "mehni.pickupandhaul", "memegoddess.pickupandhaul" };

	[SilTest("modcompat.pickupandhaul_respects_limit", About = "Pick Up And Haul: a colonist fills its inventory with several stacks and unloads them in one go. The limit must hold, and PUAH's own job must really have run.")]
	static IEnumerable<object> Puah(TestContext t) => PuahCase(t, 1);

	[SilTest("modcompat.pickupandhaul_three_haulers", About = "Pick Up And Haul with three colonists filling their inventories at the same time.")]
	static IEnumerable<object> Puah3(TestContext t) => PuahCase(t, 3);

	[SilTest("modcompat.pickupandhaul_no_other_storage", About = "Pick Up And Haul when the limited stockpile is the only storage (no overflow): limit 4, 19 steel. Found in the full suite: all 19 ended up stored.")]
	static IEnumerable<object> PuahOnly(TestContext t)
	{
		if (!AnyActive(PickUpAndHaul)) t.Skip("Pick Up And Haul not active");
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
		Limits.Set(zone, Steel, 4);
		t.StartTrace();
		t.TraceAllJobs = true;
		t.Track("stored", () => Count(zone, Steel));
		t.Track("inventory", () => InInventories(Steel));
		Spawn(Steel, 19, C(30, 37));
		JobLog.Clear();
		yield return Wait.Settle(() => Count(zone, Steel) * 1000 + InInventories(Steel));
		t.Info("haul jobs: " + string.Join(", ", JobLog.Started.Select(kv => $"{kv.Key} x{kv.Value}")));
		t.ExpectEq(4, Count(zone, Steel), "steel in the only (limited) stockpile");
	}

	[SilTest("modcompat.pickupandhaul_limit_used_up_mid_plan", About = "Pick Up And Haul: the first two stacks of a trip fill the limit exactly. The third must not be planned as a haul of 0 items ('Invalid count: 0' error, one item carried for nothing).")]
	static IEnumerable<object> PuahExact(TestContext t)
	{
		if (!AnyActive(PickUpAndHaul)) t.Skip("Pick Up And Haul not active");
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
		Limits.Set(zone, Steel, 40);
		for (int i = 0; i < 4; i++) Spawn(Steel, 20, C(2 + i, 8));
		JobLog.Clear();
		yield return Wait.Settle(() => Count(zone, Steel) * 1000 + InInventories(Steel));
		t.Require(JobLog.Count("HaulToInventory") > 0, "test setup: Pick Up And Haul's HaulToInventory job never ran");
		t.ExpectEq(40, Count(zone, Steel), "steel in the stockpile (limit 40)");
		t.ExpectEq(0, InInventories(Steel), "nothing left in colonists' inventories");
	}

	static IEnumerable<object> PuahCase(TestContext t, int haulers)
	{
		if (!AnyActive(PickUpAndHaul)) t.Skip("Pick Up And Haul not active");
		UseHaulers(haulers);
		ThingDef wood = ThingDefOf.WoodLog;
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel, wood);
		Zone_Stockpile overflow = Overflow(Steel, wood);
		Limits.Set(zone, Steel, 10);
		Limits.Set(zone, wood, 15);
		// Many small stacks spread out: the case PUAH is made for (one trip picks up all of them).
		for (int i = 0; i < 8; i++) Spawn(Steel, 20, C(2 + i * 2, 8));
		for (int i = 0; i < 6; i++) Spawn(wood, 20, C(2 + i * 2, 11));
		JobLog.Clear();
		yield return Wait.Settle(() => Count(zone, Steel) * 1000000 + Count(zone, wood) * 1000 + Count(overflow, Steel) + Count(overflow, wood) + InInventories(Steel) + InInventories(wood));
		string jobs = string.Join(", ", JobLog.Started.Where(kv => IsHaulJob(DefDatabase<Verse.JobDef>.GetNamedSilentFail(kv.Key))).Select(kv => $"{kv.Key} x{kv.Value}"));
		t.Info("haul jobs: " + jobs);
		t.Require(JobLog.Count("HaulToInventory") > 0, "test setup: Pick Up And Haul's HaulToInventory job never ran, so this tested vanilla hauling");
		t.ExpectEq(10, Count(zone, Steel), "steel in the limited stockpile (limit 10)");
		t.ExpectEq(15, Count(zone, wood), "wood in the limited stockpile (limit 15)");
		t.ExpectEq(150, Count(overflow, Steel) + InInventories(Steel), "the rest of the steel in overflow");
		t.ExpectEq(0, InInventories(Steel) + InInventories(wood), "nothing left in colonists' inventories");
	}

	// ------------------------------------------------------------------ stack-size mods (the real ones)

	static readonly string[] StackMods = { "ogre.ogrestack", "taveron.increasedstack" };

	[SilTest("modcompat.stack_mod_respects_limit", About = "OgreStack / Increased Stack loaded for real (compat.big_stacks_respect_limit only simulates them): one big steel stack, limit 10, then 200.")]
	static IEnumerable<object> Stacks(TestContext t)
	{
		if (!AnyActive(StackMods)) t.Skip("no stack-size mod active");
		t.Info($"steel stack limit with the mod: {Steel.stackLimit}, silver: {ThingDefOf.Silver.stackLimit}, simple meal: {ThingDefOf.MealSimple.stackLimit}");
		t.Require(Steel.stackLimit > 75, $"test setup: the stack mod didn't raise steel's stack limit ({Steel.stackLimit})");
		int total = System.Math.Min(Steel.stackLimit, 600);
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
		Zone_Stockpile overflow = Overflow(Steel);
		Limits.Set(zone, Steel, 10);
		Spawn(Steel, total, C(2, 8));
		const int timeout = 60000;
		yield return Wait.Settle(() => Count(zone, Steel) * 10000 + Count(overflow, Steel), timeoutTicks: timeout);
		t.ExpectEq(10, Count(zone, Steel), $"steel in the limited stockpile (one stack of {total}, limit 10)");
		t.ExpectEq(total - 10, Count(overflow, Steel), "steel in overflow");
		Limits.Set(zone, Steel, 200);
		yield return Wait.Settle(() => Count(zone, Steel) * 10000 + Count(overflow, Steel), timeoutTicks: timeout);
		t.ExpectEq(System.Math.Min(200, total), Count(zone, Steel), "steel after raising the limit to 200");
	}

	// ------------------------------------------------------------------ any other mod's items and storage buildings

	static readonly string[] NotChecked = { "brrainz.harmony", "ilkeraktug.storageitemlimitermod", "ilkeraktug.storageitemlimitermod.tests", "adaptive.storage.framework", "adaptive.storage.neolithic" };

	/// <summary>Loaded mods other than the game, its DLCs, Harmony, Adaptive Storage's own (tested elsewhere) and ours.</summary>
	static List<ModContentPack> OtherMods() => LoadedModManager.RunningModsListForReading
		.Where(m => !m.IsOfficialMod && !NotChecked.Contains(m.PackageId.ToLowerInvariant()))
		.ToList();

	[SilTest("modcompat.modded_items_respect_limit", About = "Every other loaded mod (e.g. Vanilla Recycling Expanded): up to 12 of its storable items, each with its own stockpile and a limit of 3. Steam report: VRE items ignored the limit.")]
	static IEnumerable<object> ModItems(TestContext t)
	{
		var mods = OtherMods();
		var items = new List<(ModContentPack mod, ThingDef def)>();
		foreach (ModContentPack mod in mods)
			foreach (ThingDef d in mod.AllDefs.OfType<ThingDef>()
				         .Where(d => d.category == ThingCategory.Item && d.EverStorable(false) && !d.IsCorpse && d.thingClass != typeof(MinifiedThing) &&
				                     !d.destroyOnDrop && d.alwaysHaulable && d.BaseMarketValue > 0f)
				         .OrderBy(d => d.defName).Take(12))
				items.Add((mod, d));
		if (items.Count == 0) t.Skip($"no other mod with storable items loaded ({string.Join(", ", mods.Select(m => m.PackageId))})");
		t.Info($"{items.Count} item(s) from {string.Join(", ", items.Select(i => i.mod.Name).Distinct())}: {string.Join(", ", items.Select(i => i.def.defName))}");

		const int limit = 3, spawnEach = 8, batch = 8;
		var failed = new List<string>();
		for (int start = 0; start < items.Count; start += batch)
		{
			if (start > 0) Reset();
			UseHaulers(2);
			var part = items.Skip(start).Take(batch).Select(i => i.def).ToList();
			var zones = new List<(ThingDef def, Zone_Stockpile zone)>();
			for (int i = 0; i < part.Count; i++)
			{
				Zone_Stockpile z = Stockpile(R(2 + (i % 4) * 5, 22 + (i / 4) * 5, 3, 3), StoragePriority.Important, part[i]);
				Limits.Set(z, part[i], limit);
				zones.Add((part[i], z));
			}
			Zone_Stockpile overflow = Overflow(part.ToArray());
			for (int i = 0; i < part.Count; i++)
				for (int left = spawnEach, k = 0; left > 0; k++)
				{
					int n = System.Math.Min(left, part[i].stackLimit);
					Spawn(part[i], n, C(2 + i * 4 + k % 3, 6 + k / 3));
					left -= n;
				}
			yield return Wait.Settle(() => zones.Sum(z => Count(z.zone, z.def)) * 1000 + part.Sum(d => Count(overflow, d)));
			foreach (var (def, zone) in zones)
			{
				int stored = Count(zone, def);
				if (stored != limit) failed.Add($"{def.defName} {stored}/{limit} ({def.modContentPack?.Name})");
				t.ExpectEq(limit, stored, $"{def.defName} ({def.modContentPack?.Name}) with limit {limit}");
			}
		}
		if (failed.Count > 0) t.Info("over or under the limit: " + string.Join("; ", failed));
	}

	[SilTest("modcompat.modded_storage_every_building", About = "Every storage building from other loaded mods that isn't Adaptive Storage (those have their own test), e.g. LWM's Deep Storage: a limit of 3 must hold.")]
	static IEnumerable<object> ModStorage(TestContext t)
	{
		var mods = OtherMods();
		List<ThingDef> buildings = mods.SelectMany(m => m.AllDefs.OfType<ThingDef>())
			.Where(d => d.thingClass != null && typeof(Building_Storage).IsAssignableFrom(d.thingClass) &&
			            d.thingClass.FullName != "AdaptiveStorage.ThingClass" && !d.IsBlueprint && !d.IsFrame && d.building != null)
			.Distinct().OrderBy(d => d.defName).ToList();
		if (buildings.Count == 0) t.Skip($"no storage buildings from other mods ({string.Join(", ", mods.Select(m => m.PackageId))})");
		foreach (object o in CompatTests.EveryBuilding(t, buildings, "modded storage")) yield return o;
	}
}
