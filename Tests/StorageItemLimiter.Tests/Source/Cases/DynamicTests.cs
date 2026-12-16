using System.Collections.Generic;
using System.Linq;
using RimWorld;
using StorageItemLimiterTests.Framework;
using Verse;
using Verse.AI;
using static StorageItemLimiterTests.Cases.Scenario;
using static StorageItemLimiterTests.Framework.Arena;

namespace StorageItemLimiterTests.Cases;

/// <summary>Limits changing while the colony is running.</summary>
public static class DynamicTests
{
	static bool HaulingInto(ISlotGroupParent storage) =>
		Haulers.Any(p => p.CurJob != null && IsHaulJob(p.CurJobDef) && p.CurJob.targetB.IsValid &&
		                 p.CurJob.targetB.Cell.GetSlotGroup(CurMap)?.parent == storage);

	static bool CarryingInto(ISlotGroupParent storage) =>
		HaulingInto(storage) && Haulers.Any(p => p.carryTracker?.CarriedThing != null);

	/// <summary>
	/// Reported by the author: pawns already decided to fill a storage, then the limit is lowered (e.g. to 5)
	/// in the window — they keep storing because the limit is only checked when the job is created.
	/// Correct: final amount is the new limit (extras hauled out to the overflow stockpile).
	/// Full job timeline is written to results.txt (trace).
	/// </summary>
	static IEnumerable<object> LowerLimitMidHaul(TestContext t, string kind, bool waitUntilCarrying)
	{
		UseHaulers(3);
		ISlotGroupParent storage = MakeStorage(kind, Steel);
		Zone_Stockpile overflow = Overflow(Steel);
		SpawnRow(Steel, 4, 75, 2, 4);
		SpawnRow(Steel, 6, 10, 2, 12);
		t.StartTrace();
		t.Track($"steel in {kind}", () => Count(storage, Steel));
		t.Track("steel in overflow", () => Count(overflow, Steel));

		if (waitUntilCarrying)
			yield return Wait.Until(() => CarryingInto(storage), $"a hauler carrying steel to the {kind}");
		else
			yield return Wait.Until(() => HaulingInto(storage), $"a hauler starting a job to the {kind}");

		int before = Count(storage, Steel);
		t.Info($">>> limit set to 5 now (already stored: {before}; haulers busy: {Haulers.Count(p => IsHaulJob(p.CurJobDef))})");
		Limits.Set(storage, Steel, 5);

		yield return Wait.Settle(() => Count(storage, Steel) * 10000 + Count(overflow, Steel));
		t.ExpectEq(5, Count(storage, Steel), $"steel in {kind} after lowering the limit to 5 mid-haul");
	}

	[SilTest("dynamic.midhaul_lower_limit_stockpile_job_started", About = "Author's bug: lower the limit after the pawn picked the storage (job started).")]
	static IEnumerable<object> M1(TestContext t) => LowerLimitMidHaul(t, "stockpile", false);

	[SilTest("dynamic.midhaul_lower_limit_stockpile_carrying", About = "Author's bug: lower the limit while the pawn is already carrying.")]
	static IEnumerable<object> M2(TestContext t) => LowerLimitMidHaul(t, "stockpile", true);

	[SilTest("dynamic.midhaul_lower_limit_shelf_carrying", About = "Author's bug on a shelf.")]
	static IEnumerable<object> M3(TestContext t) => LowerLimitMidHaul(t, "shelf", true);

	[SilTest("dynamic.lower_limit_hauls_extra_out", About = "Agreed behaviour: when stored > limit, colonists haul the extra to other valid storage.")]
	static IEnumerable<object> D1(TestContext t)
	{
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
		Zone_Stockpile overflow = Overflow(Steel);
		Spawn(Steel, 30, C(22, 22));
		yield return Wait.Ticks(60);
		t.Require(Count(zone, Steel) == 30, "setup: 30 steel stored");
		Limits.Set(zone, Steel, 10);
		yield return Wait.Settle(() => Count(zone, Steel) * 1000 + Count(overflow, Steel));
		t.ExpectEq(10, Count(zone, Steel), "steel left in the stockpile after lowering the limit 30 -> 10");
		t.ExpectEq(20, Count(overflow, Steel), "steel moved to overflow");
	}

	[SilTest("dynamic.haul_extra_out_button_once", About = "Setting \"haul extra out\" off: nothing moves until the player presses \"Haul extra out\"; then the extra goes once, and a later lower limit is not hauled out on its own.")]
	static IEnumerable<object> D1b(TestContext t)
	{
		StorageItemLimiterMod.Source.Core.Mod.StorageItemLimiterModSettings.bHaulExtraOut = false;
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
		Zone_Stockpile overflow = Overflow(Steel);
		Spawn(Steel, 30, C(22, 22));
		yield return Wait.Ticks(60);
		t.Require(Count(zone, Steel) == 30, "setup: 30 steel stored");
		Limits.Set(zone, Steel, 10);
		yield return Wait.Settle(() => Count(zone, Steel) * 1000 + Count(overflow, Steel));
		t.ExpectEq(30, Count(zone, Steel), "setting off: steel stays over the limit");
		t.Expect(StorageItemLimiterMod.Source.Helpers.LimitEngine.OverLimit(zone).Contains(Steel), "stockpile reported over its limit (button shown)");

		StorageItemLimiterMod.Source.Helpers.LimitEngine.HaulExtraOutOnce(zone);
		yield return Wait.Settle(() => Count(zone, Steel) * 1000 + Count(overflow, Steel));
		t.ExpectEq(10, Count(zone, Steel), "after the button: steel left in the stockpile");
		t.ExpectEq(20, Count(overflow, Steel), "after the button: steel moved to overflow");
		t.Expect(!StorageItemLimiterMod.Source.Helpers.LimitEngine.HaulingExtraOut(zone), "haul-out ended once within the limit");

		Limits.Set(zone, Steel, 5);
		yield return Wait.Settle(() => Count(zone, Steel) * 1000 + Count(overflow, Steel));
		t.ExpectEq(10, Count(zone, Steel), "button was once: a later lower limit isn't hauled out");
	}

	[SilTest("dynamic.lower_limit_shelf_hauls_extra_out")]
	static IEnumerable<object> D2(TestContext t)
	{
		Building_Storage shelf = Storage("Shelf", C(22, 24), StoragePriority.Important, Steel);
		Zone_Stockpile overflow = Overflow(Steel);
		Spawn(Steel, 30, C(22, 24));
		yield return Wait.Ticks(60);
		t.Require(Count(shelf, Steel) == 30, "setup: 30 steel on the shelf");
		Limits.Set(shelf, Steel, 10);
		yield return Wait.Settle(() => Count(shelf, Steel) * 1000 + Count(overflow, Steel));
		t.ExpectEq(10, Count(shelf, Steel), "steel left on the shelf after lowering the limit 30 -> 10");
	}

	[SilTest("dynamic.raise_limit_resumes_hauling")]
	static IEnumerable<object> D3(TestContext t)
	{
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel);
		Limits.Set(zone, Steel, 0);
		Spawn(Steel, 50, C(2, 8));
		yield return Wait.Ticks(1500);
		t.ExpectEq(0, Count(zone, Steel), "steel stored with limit 0");
		Limits.Set(zone, Steel, 20);
		yield return Wait.Settle(() => Count(zone, Steel));
		t.ExpectEq(20, Count(zone, Steel), "steel stored after raising the limit to 20");
	}

	[SilTest("dynamic.better_priority_move_respects_limit", About = "Items already stored in a Low stockpile get moved to a higher-priority limited one.")]
	static IEnumerable<object> D4(TestContext t)
	{
		Zone_Stockpile low = Overflow(Steel);
		Spawn(Steel, 75, C(32, 2));
		// A spawn can land next to the stockpile when its cell is taken; colonists carry it in first.
		yield return Wait.Until(() => Count(low, Steel) == 75, "setup: 75 steel stored in the low stockpile", 3000);
		t.Require(Count(low, Steel) == 75, "setup: 75 steel in the low stockpile");
		Zone_Stockpile high = Stockpile(R(22, 22, 4, 4), StoragePriority.Critical, Steel);
		Limits.Set(high, Steel, 10);
		yield return Wait.Settle(() => Count(high, Steel) * 1000 + Count(low, Steel));
		t.ExpectEq(10, Count(high, Steel), "steel moved into the critical (limit 10) stockpile");
		t.ExpectEq(65, Count(low, Steel), "steel staying in the low stockpile");
	}

	[SilTest("dynamic.midhaul_lower_limit_priority_move", About = "Author's edge case: colonists are moving stored items from a Low stockpile up to a Critical one; the Critical limit is lowered to 5 mid-move. Extras must stay in (or go back to) Low.")]
	static IEnumerable<object> D6(TestContext t)
	{
		UseHaulers(3);
		Zone_Stockpile low = Overflow(Steel);
		Spawn(Steel, 75, C(32, 2));
		Spawn(Steel, 75, C(33, 2));
		Spawn(Steel, 75, C(34, 2));
		yield return Wait.Until(() => Count(low, Steel) == 225, "setup: 225 steel stored in the low stockpile", 3000);
		t.Require(Count(low, Steel) == 225, $"setup: 225 steel in the low stockpile (got {Count(low, Steel)})");

		Zone_Stockpile high = Stockpile(R(4, 30, 4, 4), StoragePriority.Critical, Steel); // far away: moves take a while
		t.StartTrace();
		t.Track("steel in critical", () => Count(high, Steel));
		t.Track("steel in low", () => Count(low, Steel));
		yield return Wait.Until(() => CarryingInto(high), "a hauler carrying steel from Low to Critical");

		t.Info($">>> critical limit set to 5 now (already there: {Count(high, Steel)}; haulers busy: {Haulers.Count(p => IsHaulJob(p.CurJobDef))})");
		Limits.Set(high, Steel, 5);

		yield return Wait.Settle(() => Count(high, Steel) * 10000 + Count(low, Steel));
		t.ExpectEq(5, Count(high, Steel), "steel in the Critical stockpile after lowering its limit to 5 mid-move");
		t.ExpectEq(220, Count(low, Steel), "steel back in / left in the Low stockpile");
		t.ExpectEq(0, CountLoose(Steel), "steel dropped on the floor");
	}

	[SilTest("dynamic.limit_on_one_def_does_not_block_others", About = "Steel limited to 0 must not stop wood from being stored.")]
	static IEnumerable<object> D5(TestContext t)
	{
		ThingDef wood = ThingDefOf.WoodLog;
		Zone_Stockpile zone = Stockpile(R(22, 22, 4, 4), StoragePriority.Important, Steel, wood);
		Limits.Set(zone, Steel, 0);
		Spawn(Steel, 20, C(2, 8));
		Spawn(wood, 20, C(4, 8));
		yield return Wait.Settle(() => Count(zone, wood) * 1000 + Count(zone, Steel));
		t.ExpectEq(0, Count(zone, Steel), "steel (limit 0)");
		t.ExpectEq(20, Count(zone, wood), "wood (no limit)");
	}
}
