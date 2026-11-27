using System.Collections.Generic;
using System.Linq;
using RimWorld;
using StorageItemLimiterMod.Source.Core.Mod;
using StorageItemLimiterTests.Framework;
using Verse;
using static StorageItemLimiterTests.Cases.Scenario;
using static StorageItemLimiterTests.Framework.Arena;

namespace StorageItemLimiterTests.Cases;

/// <summary>Every storage type × the important limit values.</summary>
public static class StorageTypeTests
{
	// ---- stockpile
	[SilTest("stockpile.limit10_one_big_stack", About = "A 75 stack must be split: 10 in, 65 to overflow.")]
	static IEnumerable<object> S1(TestContext t) => LimitWithOverflow(t, "stockpile", Steel, 10, 1, 75);

	[SilTest("stockpile.limit0")]
	static IEnumerable<object> S2(TestContext t) => LimitWithOverflow(t, "stockpile", Steel, 0, 1, 75);

	[SilTest("stockpile.limit1")]
	static IEnumerable<object> S3(TestContext t) => LimitWithOverflow(t, "stockpile", Steel, 1, 1, 75);

	[SilTest("stockpile.unlimited_minus1", PassesWithoutMod = true, About = "-1 in the window means unlimited.")]
	static IEnumerable<object> S4(TestContext t) => LimitWithOverflow(t, "stockpile", Steel, -1, 2, 75);

	[SilTest("stockpile.limit_above_total", PassesWithoutMod = true, About = "A limit above what exists must not block anything.")]
	static IEnumerable<object> S5(TestContext t) => LimitWithOverflow(t, "stockpile", Steel, 500, 2, 75);

	[SilTest("stockpile.many_small_stacks_one_hauler", About = "Opportunistic duplicate pickup: a hauler grabs neighbouring stacks of the same thing on the way. Limit must still hold.")]
	static IEnumerable<object> S6(TestContext t) => LimitWithOverflow(t, "stockpile", Steel, 5, 10, 3, haulers: 1);

	[SilTest("stockpile.concurrent_haulers", About = "Several haulers each see 'room for 25' and all deliver → overshoot.")]
	static IEnumerable<object> S7(TestContext t) => LimitWithOverflow(t, "stockpile", Steel, 25, 8, 20, haulers: 4);

	[SilTest("dumping.limit10", About = "Dumping stockpile preset.")]
	static IEnumerable<object> S8(TestContext t) => LimitWithOverflow(t, "dumping", Steel, 10, 1, 75);

	// ---- shelves
	[SilTest("shelf.limit10_one_big_stack")]
	static IEnumerable<object> B1(TestContext t) => LimitWithOverflow(t, "shelf", Steel, 10, 1, 75);

	[SilTest("shelf.limit0")]
	static IEnumerable<object> B2(TestContext t) => LimitWithOverflow(t, "shelf", Steel, 0, 1, 75);

	[SilTest("shelf.unlimited_minus1", PassesWithoutMod = true)]
	static IEnumerable<object> B3(TestContext t) => LimitWithOverflow(t, "shelf", Steel, -1, 2, 75);

	[SilTest("shelf.many_small_stacks_one_hauler")]
	static IEnumerable<object> B4(TestContext t) => LimitWithOverflow(t, "shelf", Steel, 5, 10, 3, haulers: 1);

	[SilTest("shelf.concurrent_haulers")]
	static IEnumerable<object> B5(TestContext t) => LimitWithOverflow(t, "shelf", Steel, 25, 8, 20, haulers: 4);

	[SilTest("smallshelf.limit10")]
	static IEnumerable<object> B6(TestContext t) => LimitWithOverflow(t, "smallshelf", Steel, 10, 1, 75);

	[SilTest("styledshelf.limit10", About = "Ideology's techist shelf is the plain Shelf def with a style; limits must not care about the look.")]
	static IEnumerable<object> B7(TestContext t) => LimitWithOverflow(t, "styledshelf", Steel, 10, 1, 75);

	// ---- other vanilla storage buildings
	[SilTest("hopper.limit10", About = "The nutrient paste hopper is a Building_Storage that only takes raw food.")]
	static IEnumerable<object> H1(TestContext t) => LimitWithOverflow(t, "hopper", Def("RawRice"), 10, 1, 75);

	[SilTest("bookcase.limit2", About = "Bookcases (1.5+) hold books inside the building instead of on its cells.")]
	static IEnumerable<object> K1(TestContext t)
	{
		ThingDef caseDef = Def("Bookcase");
		ThingDef novel = Def("Novel");
		var chain = new List<string>();
		for (System.Type ty = caseDef.thingClass; ty != null && ty != typeof(object); ty = ty.BaseType) chain.Add(ty.Name);
		t.Info($"Bookcase class: {string.Join(" <- ", chain)}");
		if (!typeof(Building_Storage).IsAssignableFrom(caseDef.thingClass))
			t.Skip($"{caseDef.thingClass.Name} is not a Building_Storage: the mod offers no limits on bookcases");

		UseHaulers(1);
		var bookcase = (Building_Storage)Storage("Bookcase", C(22, 24), StoragePriority.Important, novel);
		Zone_Stockpile overflow = Overflow(novel);
		Limits.Set(bookcase, novel, 2);
		for (int i = 0; i < 5; i++) Spawn(novel, 1, C(2 + i, 8));
		int Held() => (bookcase as IThingHolder)?.GetDirectlyHeldThings()?.Where(x => x.def == novel).Sum(x => x.stackCount) ?? 0;
		int InCase() => Count(bookcase, novel) + Held();
		yield return Wait.Settle(() => InCase() * 100 + Count(overflow, novel));
		t.ExpectEq(2, InCase(), "novels in the bookcase (limit 2)");
		t.ExpectEq(3, Count(overflow, novel), "novels in overflow");
	}

	// ---- linked shelves (storage groups)
	static (Building_Storage a, Building_Storage b) LinkedShelves(ThingDef def)
	{
		Building_Storage a = Storage("Shelf", C(22, 24), StoragePriority.Important, def);
		Building_Storage b = Storage("Shelf", C(22, 27), StoragePriority.Important, def);
		StorageGroup group = CurMap.storageGroups.NewGroup("siltest");
		group.InitFrom(a); // like the vanilla "link" gizmo: group starts with the first shelf's settings
		StorageGroupUtility.SetStorageGroup(a, group);
		StorageGroupUtility.SetStorageGroup(b, group);
		return (a, b);
	}

	[SilTest("linked.shared_limit_counts_whole_group", About = "Default settings: limit is shared and counted across the whole linked group.")]
	static IEnumerable<object> L1(TestContext t)
	{
		UseHaulers(1); // races are covered by *.concurrent_haulers
		var (a, b) = LinkedShelves(Steel);
		Zone_Stockpile overflow = Overflow(Steel);
		Limits.Set(a, Steel, 10);
		t.ExpectEq(10, Limits.Get(b, Steel), "limit copied to the other linked shelf");
		SpawnRow(Steel, 2, 75, 2, 8);
		yield return Wait.Settle(() => Count(a, Steel) + Count(b, Steel) * 1000 + Count(overflow, Steel) * 1000000);
		t.ExpectEq(10, Count(a, Steel) + Count(b, Steel), "steel in the linked group");
		t.ExpectEq(140, Count(overflow, Steel), "steel in overflow");
	}

	[SilTest("linked.per_shelf_count_when_not_one_storage")]
	static IEnumerable<object> L2(TestContext t)
	{
		StorageItemLimiterModSettings.bShouldCountThingsAsOneLinkedStorage = false;
		UseHaulers(1);
		var (a, b) = LinkedShelves(Steel);
		Zone_Stockpile overflow = Overflow(Steel);
		Limits.Set(a, Steel, 10);
		SpawnRow(Steel, 2, 75, 2, 8);
		t.StartTrace();
		t.Track("steel in A", () => Count(a, Steel));
		t.Track("steel in B", () => Count(b, Steel));
		t.Track("steel in overflow", () => Count(overflow, Steel));
		t.Track("loose steel", () => CountLoose(Steel));
		yield return Wait.Settle(() => Count(a, Steel) + Count(b, Steel) * 1000 + Count(overflow, Steel) * 1000000);
		t.ExpectEq(10, Count(a, Steel), "steel in shelf A");
		t.ExpectEq(10, Count(b, Steel), "steel in shelf B");
	}

	[SilTest("linked.unlink_drops_limit_by_default")]
	static IEnumerable<object> L3(TestContext t)
	{
		var (a, b) = LinkedShelves(Steel);
		Limits.Set(a, Steel, 10);
		StorageGroupUtility.SetStorageGroup(b, null);
		yield return Wait.Ticks(1);
		t.ExpectEq(Limits.Unlimited, Limits.Get(b, Steel), "limit on unlinked shelf (keep-when-unlinked = off)");
		t.ExpectEq(10, Limits.Get(a, Steel), "limit on shelf that stayed in the group");
	}

	[SilTest("linked.unlink_keeps_limit_when_enabled", PassesWithoutMod = true /* keeping is the untouched behaviour; the patch only removes limits when the setting is off */)]
	static IEnumerable<object> L4(TestContext t)
	{
		StorageItemLimiterModSettings.bShouldKeepLimitSettingsWhenUnlinked = true;
		var (a, b) = LinkedShelves(Steel);
		Limits.Set(a, Steel, 10);
		StorageGroupUtility.SetStorageGroup(b, null);
		yield return Wait.Ticks(1);
		t.ExpectEq(10, Limits.Get(b, Steel), "limit on unlinked shelf (keep-when-unlinked = on)");
		Limits.Set(a, Steel, 3);
		t.ExpectEq(10, Limits.Get(b, Steel), "unlinked shelf must not follow later changes of its old group");
	}

	[SilTest("linked.new_member_gets_group_limits")]
	static IEnumerable<object> L5(TestContext t)
	{
		Building_Storage a = Storage("Shelf", C(22, 24), StoragePriority.Important, Steel);
		StorageGroup group = CurMap.storageGroups.NewGroup("siltest");
		group.InitFrom(a);
		StorageGroupUtility.SetStorageGroup(a, group);
		Limits.Set(a, Steel, 7);
		Building_Storage b = Storage("Shelf", C(22, 27), StoragePriority.Important, Steel);
		StorageGroupUtility.SetStorageGroup(b, group);
		yield return Wait.Ticks(1);
		t.ExpectEq(7, Limits.Get(b, Steel), "shelf that joined an existing limited group");
	}
}
