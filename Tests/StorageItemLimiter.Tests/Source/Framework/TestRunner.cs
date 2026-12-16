using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace StorageItemLimiterTests.Framework;

/// <summary>Marks a static method `IEnumerable&lt;object&gt; Name(TestContext t)` as an in-game test.</summary>
[AttributeUsage(AttributeTargets.Method)]
public class SilTestAttribute : Attribute
{
	public readonly string Name;
	/// <summary>Why this test exists / what bug it guards. Printed on failure.</summary>
	public string About;
	/// <summary>True if the test checks vanilla behaviour that must hold even with the limiter's patches removed
	/// (control run). All other tests are expected to FAIL in a control run, otherwise they test nothing.</summary>
	public bool PassesWithoutMod;
	public SilTestAttribute(string name) { Name = name; }
}

public class TestCase
{
	public string Name;
	public string About;
	public bool PassesWithoutMod;
	public MethodInfo Method;
}

/// <summary>
/// Drives the test coroutines from GameComponentUpdate. Launch the game with:
///   -quicktest -siltest            run everything
///   -siltest=stockpile.            run tests whose name starts with "stockpile."
///   -siltestkeepopen               do not quit when finished
///   -siltesttrace                  trace every test (hauling jobs, all jobs of the haulers)
///   -siltestcontrol                remove the limiter's Harmony patches first (tests must then fail)
///   -siltestreverse                run tests in reverse order (finds order dependencies)
///   -siltestseed=N                 base random seed (default 1); each test seeds Rand from it + its name
/// </summary>
public static class TestRunner
{
	public static bool Enabled => GenCommandLine.CommandLineArgPassed("siltest") || GenCommandLine.TryGetCommandLineArg("siltest", out _);

	public static float SpeedMultiplier = 60f;
	public const int CaseTimeoutSeconds = 180;

	private enum Phase { WaitingForMap, Running, Finished, Quitting }

	private static Phase phase = Phase.WaitingForMap;
	private static int framesInPhase;
	private static List<TestCase> cases;
	private static int caseIndex = -1;
	private static TestContext ctx;
	private static IEnumerator<object> routine;
	private static Wait currentWait;
	private static Stopwatch caseTimer;
	private static Stopwatch totalTimer;
	private static StreamWriter results;
	private static readonly List<(string name, string status, string detail)> summary = new();
	private static int baseSeed = 1;

	// Rand.Seed's setter logs an error outside PushState, and pushed states are cleared every tick,
	// so set the generator state directly: same seed + same ticks => same pawn decisions.
	private static readonly FieldInfo randSeed = AccessTools.Field(typeof(Rand), "seed");
	private static readonly FieldInfo randIterations = AccessTools.Field(typeof(Rand), "iterations");
	private static void SeedRand(int seed)
	{
		randSeed.SetValue(null, Convert.ChangeType(unchecked((uint)seed), randSeed.FieldType));
		randIterations.SetValue(null, Convert.ChangeType(0, randIterations.FieldType));
	}

	/// <summary>Stable across runs and processes (string.GetHashCode is randomized in .NET).</summary>
	private static int StableHash(string s)
	{
		unchecked
		{
			int h = (int)2166136261;
			foreach (char ch in s) h = (h ^ ch) * 16777619;
			return h;
		}
	}

	public static string OutputDir => Path.Combine(GenFilePaths.SaveDataFolderPath, "SILTests");
	public static TestContext Current => ctx;

	public static void Tick()
	{
		if (phase != Phase.Running) return;
		Arena.KeepPawnsHappy();
		ctx?.SampleTrackers();
		// Test steps run inside the game tick, so every action happens at an exact tick (repeatable runs),
		// independent of how many ticks a rendered frame happens to contain.
		if (currentWait is not Wait.UpdateOnly)
		{
			try { Step(); }
			catch (Exception e) { Log.Error("[SILTest] Runner crashed: " + e); Write("RUNNER CRASH: " + e); Finish(); }
		}
	}

	public static bool Control => GenCommandLine.CommandLineArgPassed("siltestcontrol");

	public static void Update()
	{
		if (!Enabled) return;
		framesInPhase++;
		try
		{
			switch (phase)
			{
				case Phase.WaitingForMap:
					if (Verse.Current.ProgramState != ProgramState.Playing || Find.CurrentMap == null) { framesInPhase = 0; return; }
					if (framesInPhase < 30) return;
					Start();
					break;
				case Phase.Running:
					Arena.KeepGameRunning();
					// Only waits that span a game reload (no ticks happen meanwhile) are driven from frames.
					if (currentWait is Wait.UpdateOnly) Step();
					// Watchdog: a game stuck in a modal state (e.g. a landing screen waiting for a click) stops ticking.
					else if (routine != null && caseTimer != null && caseTimer.Elapsed.TotalSeconds > CaseTimeoutSeconds)
						EndCase(new Exception($"test ran longer than {CaseTimeoutSeconds}s real time (game stuck or paused? waiting for: {currentWait?.Describe ?? "-"})"));
					break;
				case Phase.Finished:
					if (GenCommandLine.CommandLineArgPassed("siltestkeepopen")) return;
					if (framesInPhase > 30) { phase = Phase.Quitting; Root.Shutdown(); }
					break;
			}
		}
		catch (Exception e)
		{
			Log.Error("[SILTest] Runner crashed: " + e);
			Write("RUNNER CRASH: " + e);
			Finish();
		}
	}

	private static void Start()
	{
		Directory.CreateDirectory(OutputDir);
		results = new StreamWriter(Path.Combine(OutputDir, "results.txt"), false) { AutoFlush = true };
		string filter = null;
		GenCommandLine.TryGetCommandLineArg("siltest", out filter);
		if (filter == "true" || filter == "1") filter = null;

		cases = typeof(TestRunner).Assembly.GetTypes()
			.SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
			.Select(m => (m, a: m.GetCustomAttribute<SilTestAttribute>()))
			.Where(x => x.a != null)
			.Select(x => new TestCase { Name = x.a.Name, About = x.a.About, PassesWithoutMod = x.a.PassesWithoutMod, Method = x.m })
			.OrderBy(c => c.Name, StringComparer.Ordinal)
			.Where(c => filter.NullOrEmpty() || filter.Split(',').Any(f => c.Name.StartsWith(f, StringComparison.OrdinalIgnoreCase)))
			// "fixture." tests write reference saves; they only run when the filter names them explicitly
			.Where(c => !c.Name.StartsWith("fixture.") || (!filter.NullOrEmpty() && filter.Split(',').Any(f => f.StartsWith("fixture."))))
			// "demo." scenes are for looking at the mod by hand (Tests/open-demo.bat); same rule
			.Where(c => !c.Name.StartsWith("demo.") || (!filter.NullOrEmpty() && filter.Split(',').Any(f => f.StartsWith("demo."))))
			.ToList();

		if (GenCommandLine.CommandLineArgPassed("siltestreverse")) cases.Reverse();
		if (GenCommandLine.TryGetCommandLineArg("siltestseed", out string seedArg) && int.TryParse(seedArg, out int seed)) baseSeed = seed;

		Write($"Storage Item Limiter in-game tests — RimWorld {VersionControl.CurrentVersionStringWithRev}");
		if (Control)
		{
			int before = Harmony.GetAllPatchedMethods().Count();
			new Harmony("ilkeraktug.StorageItemLimiterMod.Tests.control").UnpatchAll("ilkeraktug.StorageItemLimiterMod");
			Write($"CONTROL RUN: Storage Item Limiter patches removed ({before} -> {Harmony.GetAllPatchedMethods().Count()} patched methods). Every test not marked PassesWithoutMod must FAIL.");
		}
		Write($"Order: {(GenCommandLine.CommandLineArgPassed("siltestreverse") ? "reverse" : "normal")}, base seed {baseSeed}");
		Write($"Started {DateTime.Now:yyyy-MM-dd HH:mm:ss}, filter='{filter ?? "*"}', {cases.Count} test(s)");
		Write("Active mods: " + string.Join(", ", LoadedModManager.RunningModsListForReading.Select(m => m.PackageId)));
		Write("");

		Arena.GlobalSetup();
		totalTimer = Stopwatch.StartNew();
		phase = Phase.Running;
		framesInPhase = 0;
		NextCase();
	}

	private static void NextCase()
	{
		caseIndex++;
		routine = null;
		currentWait = null;
		if (caseIndex >= cases.Count) { Finish(); return; }

		TestCase c = cases[caseIndex];
		ctx = new TestContext(c);
		if (GenCommandLine.CommandLineArgPassed("siltesttrace")) { ctx.StartTrace(); ctx.TraceAllJobs = true; }
		caseTimer = Stopwatch.StartNew();
		Write($"=== [{caseIndex + 1}/{cases.Count}] {c.Name}");
		Log.Message($"[SILTest] START {c.Name}");
		try
		{
			SeedRand(baseSeed ^ StableHash(c.Name));
			Arena.Reset();
			routine = ((IEnumerable<object>)c.Method.Invoke(null, new object[] { ctx })).GetEnumerator();
		}
		catch (Exception e)
		{
			EndCase(e is TargetInvocationException tie ? tie.InnerException : e);
		}
	}

	private static void Step()
	{
		if (routine == null) return;
		// Run as many synchronous steps as possible this frame.
		for (int guard = 0; guard < 1000; guard++)
		{
			if (currentWait != null)
			{
				if (!currentWait.IsDone(ctx)) return;
				if (currentWait.TimedOut) ctx.Fail($"Timed out after {currentWait.TimeoutTicks} ticks waiting for: {currentWait.Describe}");
				currentWait = null;
			}

			bool hasNext;
			try { hasNext = routine.MoveNext(); }
			catch (Exception e) { EndCase(e); return; }

			if (!hasNext) { EndCase(null); return; }
			currentWait = routine.Current as Wait ?? Wait.Frames(1);
			currentWait.Begin();
		}
	}

	private static void EndCase(Exception e)
	{
		string status;
		if (ctx.GameErrors.Count > 0 && e == null)
			e = new Exception($"game logged {ctx.GameErrors.Count} error(s) during the test; first: {ctx.GameErrors[0]}");
		if (e is SkipException skip) { status = "SKIP"; ctx.Note("skipped: " + skip.Message); }
		else if (e != null && e is not AssertAbort) { status = "ERROR"; ctx.Note("exception: " + e); }
		else status = ctx.Failures.Count > 0 ? "FAIL" : "PASS";

		foreach (string f in ctx.Failures) Write("    FAIL: " + f);
		foreach (string n in ctx.Notes) Write("    note: " + n);
		if (status != "PASS" && !ctx.Case.About.NullOrEmpty()) Write("    about: " + ctx.Case.About);
		Write($"  -> {status} ({caseTimer.Elapsed.TotalSeconds:F1}s, {ctx.TicksElapsed} ticks)");
		Write("");
		Log.Message($"[SILTest] {status} {ctx.Case.Name}");
		summary.Add((ctx.Case.Name, status, ctx.Failures.FirstOrDefault() ?? (status == "SKIP" || status == "ERROR" ? ctx.Notes.LastOrDefault() : null)));
		ctx.StopTrace();
		try { routine?.Dispose(); } catch (Exception de) { Write("    (cleanup failed: " + de.Message + ")"); } // runs the test's finally blocks
		routine = null;
		NextCase();
	}

	private static void Finish()
	{
		phase = Phase.Finished;
		framesInPhase = 0;
		Write("=== SUMMARY");
		foreach (string s in new[] { "PASS", "FAIL", "ERROR", "SKIP" })
			Write($"{s}: {summary.Count(x => x.status == s)}");
		Write("");
		foreach (var x in summary)
			Write($"{x.status,-5} {x.name}{(x.detail == null || x.status == "PASS" ? "" : "  — " + Trim(x.detail))}");
		if (Control)
		{
			var suspects = summary.Where(x => x.status == "PASS" && !cases.First(c => c.Name == x.name).PassesWithoutMod).ToList();
			Write("");
			Write($"CONTROL CHECK: {suspects.Count} test(s) passed without the mod's patches (they may test nothing):");
			foreach (var x in suspects) Write("CONTROL-SUSPECT " + x.name);
		}
		Write($"Total time {totalTimer?.Elapsed.TotalSeconds:F0}s");
		Write("SILTEST-DONE");
		// Game stays open (--keep-open): hand it back at normal speed.
		if (GenCommandLine.CommandLineArgPassed("siltestkeepopen") && Find.TickManager != null)
			Find.TickManager.CurTimeSpeed = TimeSpeed.Normal;
		results?.Flush();
		results?.Dispose();
		results = null;
		Log.Message("[SILTest] All tests finished");
	}

	private static string Trim(string s)
	{
		s = s.Replace('\n', ' ').Replace('\r', ' ');
		return s.Length > 160 ? s.Substring(0, 160) + "…" : s;
	}

	public static void Write(string line)
	{
		results?.WriteLine(line);
	}
}

public class SkipException : Exception { public SkipException(string m) : base(m) { } }
public class AssertAbort : Exception { public AssertAbort(string m) : base(m) { } }
