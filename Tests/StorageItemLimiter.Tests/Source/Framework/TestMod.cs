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
		if (t == null || !t.Tracing || newJob == null) return;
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
