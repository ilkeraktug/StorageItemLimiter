using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;
using RimWorld;
using StorageItemLimiterTests.Framework;
using Verse;
using static StorageItemLimiterTests.Cases.Scenario;
using static StorageItemLimiterTests.Framework.Arena;

namespace StorageItemLimiterTests.Cases;

/// <summary>
/// Time spent in game ticks while a test measures (<see cref="TickTimer.Start"/> .. <see cref="TickTimer.Stop"/>).
/// Rendering is not included, only the simulation, which is where the mod's hauling patches run.
/// </summary>
[HarmonyPatch(typeof(TickManager), nameof(TickManager.DoSingleTick))]
public static class TickTimer
{
	static bool on;
	static readonly Stopwatch sw = new();
	static long ticks;

	public static void Start() { sw.Reset(); ticks = 0; on = true; }
	public static void Stop() => on = false;
	public static double MicrosecondsPerTick => ticks == 0 ? 0 : sw.Elapsed.TotalMilliseconds * 1000 / ticks;
	public static long Ticks => ticks;

	static void Prefix() { if (on) sw.Start(); }
	static void Postfix() { if (on) { sw.Stop(); ticks++; } }
}

public static class PerfTests
{
	/// <summary>
	/// A busy base: 36 stockpiles with 12 limits each (432 limits), 6 haulers and 108 loose stacks to sort. Reports the
	/// simulation time per tick. Run it normally and with --control (the mod's patches removed): the difference is
	/// what the mod costs. Steam question: "How is the performance impact from this mod?"
	/// </summary>
	[SilTest("perf.big_base_tick_time", PassesWithoutMod = true, About = "36 limited stockpiles x 12 items, 6 haulers, 108 stacks to haul: simulation time per tick (compare with a --control run).")]
	static IEnumerable<object> BigBase(TestContext t)
	{
		ThingDef[] defs = new[] { "Steel", "WoodLog", "ComponentIndustrial", "Plasteel", "Silver", "Cloth", "RawRice", "RawPotatoes", "RawCorn", "MedicineHerbal", "MealSimple", "Chemfuel" }
			.Select(n => DefDatabase<ThingDef>.GetNamedSilentFail(n)).Where(d => d != null).ToArray();
		UseHaulers(6);
		int limits = 0;
		for (int i = 0; i < 6; i++)
		for (int j = 0; j < 6; j++)
		{
			Zone_Stockpile z = Stockpile(R(2 + i * 5, 14 + j * 4, 3, 3), StoragePriority.Important, defs);
			foreach (ThingDef d in defs) { Limits.Set(z, d, 10 + (i + j) % 5 * 5); limits++; }
		}
		Zone_Stockpile overflow = Stockpile(R(32, 2, 7, 10), StoragePriority.Low, defs);
		for (int k = 0; k < defs.Length; k++)
			for (int s = 0; s < 9; s++)
				Spawn(defs[k], System.Math.Min(30, defs[k].stackLimit), C(2 + (k * 9 + s) % 28, 2 + (k * 9 + s) / 28 * 2));

		const int window = 3000;
		TickTimer.Start();
		yield return Wait.Ticks(window);
		TickTimer.Stop();
		double busy = TickTimer.MicrosecondsPerTick;

		TickTimer.Start();
		yield return Wait.Ticks(1500);
		TickTimer.Stop();
		double later = TickTimer.MicrosecondsPerTick;

		string mode = TestRunner.Control ? "mod patches REMOVED (control)" : "mod active";
		t.Info($"{mode}: {limits} limits in 36 stockpiles, 6 haulers. Hauling phase: {busy:F0} µs/tick over {window} ticks; afterwards: {later:F0} µs/tick (60 ticks = 1 s at speed 1).");
		t.Note($"{mode}: {busy:F0} µs/tick while hauling, {later:F0} µs/tick afterwards ({limits} limits)");
	}
}
