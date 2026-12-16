using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace StorageItemLimiterTests.Framework;

public class SilTestMod : Mod
{
	public SilTestMod(ModContentPack content) : base(content)
	{
		if (!TestRunner.Enabled) return;
		Log.Message("[SILTest] -siltest passed, test runner armed");
		new Harmony("ilkeraktug.StorageItemLimiterMod.Tests").PatchAll(typeof(SilTestMod).Assembly);
	}
}

public class SilTestGameComponent : GameComponent
{
	public SilTestGameComponent(Game game) { }
	public override void GameComponentUpdate() => TestRunner.Update();
	public override void GameComponentTick() => TestRunner.Tick();
	public override void GameComponentOnGUI() => Arena.OnGui?.Invoke();
}

// ---------------------------------------------------------------- quiet, fast world (only patched when -siltest)

[HarmonyPatch(typeof(Storyteller), nameof(Storyteller.StorytellerTick))]
static class NoStoryteller { static bool Prefix() => false; }

[HarmonyPatch(typeof(TickManager), nameof(TickManager.TickRateMultiplier), MethodType.Getter)]
static class FasterUltrafast
{
	static void Postfix(TickManager __instance, ref float __result)
	{
		if (__instance.CurTimeSpeed == TimeSpeed.Ultrafast) __result = TestRunner.SpeedMultiplier;
	}
}

// ---------------------------------------------------------------- haul tracing (only logs while a test calls StartTrace)

[HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.StartJob))]
static class TraceJobStart
{
	static void Postfix(Job newJob, Pawn ___pawn)
	{
		TestContext t = TestRunner.Current;
		if (t == null || newJob?.def == null) return; // the job may already be back in the pool
		JobLog.Seen(newJob.def.defName);
		if (!t.Tracing) return;
		if (!Arena.IsHaulJob(newJob.def))
		{
			if (t.TraceAllJobs && Arena.Haulers.Contains(___pawn)) t.Info($"job {___pawn.LabelShort} {newJob.def.defName} A={newJob.targetA} B={newJob.targetB}");
			return;
		}
		t.Info($"JOB START {___pawn.LabelShort} {newJob.def.defName} {Trace.Describe(newJob, ___pawn)}");
	}
}

[HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.EndCurrentJob))]
static class TraceJobEnd
{
	static void Prefix(JobCondition condition, Pawn ___pawn, Pawn_JobTracker __instance)
	{
		TestContext t = TestRunner.Current;
		Job job = __instance.curJob;
		if (t == null || !t.Tracing || job == null || !Arena.IsHaulJob(job.def)) return;
		Thing carried = ___pawn.carryTracker?.CarriedThing;
		t.Info($"JOB END   {___pawn.LabelShort} {job.def.defName} {condition} carrying={(carried == null ? "nothing" : carried.LabelCap)} {Trace.Describe(job, ___pawn)}");
	}
}

/// <summary>Which job defs started since the last Clear (any pawn), e.g. to prove another mod's hauling job ran.</summary>
public static class JobLog
{
	public static readonly System.Collections.Generic.Dictionary<string, int> Started = new();
	public static void Clear() => Started.Clear();
	public static void Seen(string def) => Started[def] = Started.TryGetValue(def, out int n) ? n + 1 : 1;
	public static int Count(string def) => Started.TryGetValue(def, out int n) ? n : 0;
}

public static class Trace
{
	public static string Describe(Job job, Pawn pawn)
	{
		Thing thing = job.targetA.Thing;
		string what = thing == null ? "?" : $"{thing.def.defName}x{thing.stackCount}";
		string dest = "?";
		if (job.targetB.IsValid && pawn.Map != null)
		{
			IntVec3 cell = job.targetB.Cell;
			ISlotGroupParent parent = cell.GetSlotGroup(pawn.Map)?.parent;
			if (parent != null && thing != null)
			{
				int limit = Limits.Get(parent, thing.def);
				int stored = Arena.Count(parent, thing.def);
				dest = $"{parent.SlotYielderLabel()} stored={stored} limit={(limit == int.MaxValue ? "∞" : limit.ToString())}";
			}
			else dest = cell.ToString();
		}
		return $"thing={what} count={job.count} dupes={job.haulOpportunisticDuplicates} -> {dest}";
	}
}

// Test ships in compat.gravship_* have no working thrusters/console; give them a launch direction so the
// vanilla Gravship constructor can finish. Only fills in what vanilla would otherwise NRE on.
#if !RW_1_5
[HarmonyPatch(typeof(RimWorld.Planet.Gravship), "DetermineLaunchDirection")]
static class TestShipLaunchDirection
{
	static bool Prefix(ref IntVec3 ___launchDirection, Thing ___pilotConsole)
	{
		if (___launchDirection != IntVec3.Zero || ___pilotConsole != null) return true;
		___launchDirection = IntVec3.North;
		return false;
	}
}
#endif

// Any error the game logs while a test runs makes that test ERROR (an exception in the mod must never hide behind a PASS).
[HarmonyPatch(typeof(Log), nameof(Log.Error), new[] { typeof(string) })]
static class CaptureGameErrors
{
	static void Postfix(string text)
	{
		TestContext t = TestRunner.Current;
		if (t == null || text == null || text.StartsWith("[SILTest]")) return;
		foreach (string known in t.ToleratedErrors)
			if (text.Contains(known)) { t.ToleratedErrorCount++; return; }
		string first = text.Split(new[] { '\r', '\n' })[0];
		t.GameErrors.Add(first.Length > 300 ? first.Substring(0, 300) : first);
	}
}

// While tracing: an item that lands in a storage which is then over its limit logs where it came from (call stack).
[HarmonyPatch(typeof(Thing), nameof(Thing.SpawnSetup))]
static class TraceOverLimitSpawn
{
	static void Postfix(Thing __instance, Map map)
	{
		TestContext t = TestRunner.Current;
		if (t == null || !t.Tracing || map == null || __instance.def.category != ThingCategory.Item) return;
		var storage = StorageItemLimiterMod.Source.Helpers.LimitEngine.StorageAt(__instance.Position, map);
		if (storage == null || !StorageItemLimiterMod.Source.Helpers.LimitEngine.IsLimited(storage, __instance.def)) return;
		int limit = StorageItemLimiterMod.Source.Helpers.LimitEngine.LimitOf(storage, __instance.def);
		int stored = StorageItemLimiterMod.Source.Helpers.LimitEngine.StoredCount(storage, __instance.def);
		if (stored <= limit) return;
		string stack = string.Join(" < ", new System.Diagnostics.StackTrace(1, false).GetFrames()
			.Select(f => f.GetMethod()).Where(m => m != null).Take(12).Select(m => m.DeclaringType?.Name + "." + m.Name));
		t.Info($"OVER LIMIT {__instance.def.defName}x{__instance.stackCount} at {__instance.Position}: {storage.SlotYielderLabel()} {stored}/{limit} via {stack}");
	}
}

// While tracing: every drop into a limited storage, with what the delivery check sees.
[HarmonyPatch(typeof(Pawn_CarryTracker), nameof(Pawn_CarryTracker.TryDropCarriedThing),
	new[] { typeof(IntVec3), typeof(ThingPlaceMode), typeof(Thing), typeof(System.Action<Thing, int>) },
	new[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out, ArgumentType.Normal })]
[HarmonyPriority(Priority.First)]
static class TraceDrop
{
	static void Prefix(Pawn_CarryTracker __instance, IntVec3 __0, ThingPlaceMode __1)
	{
		TestContext t = TestRunner.Current;
		Thing carried = __instance.CarriedThing;
		Pawn pawn = __instance.pawn;
		if (t == null || !t.Tracing || carried == null || pawn?.Map == null) return;
		var storage = StorageItemLimiterMod.Source.Helpers.LimitEngine.StorageAt(__0, pawn.Map);
		if (storage == null || !StorageItemLimiterMod.Source.Helpers.LimitEngine.IsLimited(storage, carried.def)) return;
		Job job = pawn.CurJob;
		t.Info($"DROP {pawn.LabelShort} {carried.def.defName}x{carried.stackCount} mode={__1} -> {storage.SlotYielderLabel()} job={job?.def?.defName} haulMode={job?.haulMode} storageHaul={StorageItemLimiterMod.Source.Helpers.LimitEngine.IsStorageHaul(job)} room={StorageItemLimiterMod.Source.Helpers.LimitEngine.RoomFor(storage, carried.def, pawn)} unloadDef={StorageItemLimiterMod.Source.Patches.PickUpAndHaulCompat.UnloadJob?.defName ?? "null"}");
	}
}
