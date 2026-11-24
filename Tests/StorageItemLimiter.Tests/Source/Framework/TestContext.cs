using System;
using System.Collections.Generic;
using Verse;

namespace StorageItemLimiterTests.Framework;

public class TestContext
{
	public readonly TestCase Case;
	public readonly List<string> Failures = new();
	public readonly List<string> Notes = new();
	/// <summary>Errors the game logged while this test ran (Log.Error). Any of them makes the test ERROR.</summary>
	public readonly List<string> GameErrors = new();
	/// <summary>Known errors of other mods (or of a test-built game object) this test tolerates (text fragments). Matching errors are counted and
	/// reported as a note instead of failing the test. Never use this for errors of Storage Item Limiter.</summary>
	public readonly List<string> ToleratedErrors = new();
	public int ToleratedErrorCount;
	private readonly int startTick;
	private readonly List<(string name, Func<int> fn, int last)> trackers = new();

	/// <summary>While true, haul job starts/ends and tracked counts are written to results.txt.</summary>
	public bool Tracing { get; private set; }
	/// <summary>Also log non-haul jobs of the haulers (to see what they do instead of hauling).</summary>
	public bool TraceAllJobs;

	public TestContext(TestCase c)
	{
		Case = c;
		startTick = Find.TickManager?.TicksGame ?? 0;
	}

	public int TicksElapsed => (Find.TickManager?.TicksGame ?? 0) - startTick;

	// ---------- assertions (record + keep going) ----------
	public void Fail(string msg) => Failures.Add(msg);

	public bool Expect(bool condition, string msg)
	{
		if (!condition) Fail(msg);
		return condition;
	}

	public bool ExpectEq(int expected, int actual, string what) =>
		Expect(expected == actual, $"{what}: expected {Fmt(expected)}, got {Fmt(actual)}");

	public bool ExpectAtMost(int max, int actual, string what) =>
		Expect(actual <= max, $"{what}: expected at most {Fmt(max)}, got {Fmt(actual)}");

	/// <summary>Fail and stop this test right now (for broken preconditions).</summary>
	public void Require(bool condition, string msg)
	{
		if (condition) return;
		Fail(msg);
		throw new AssertAbort(msg);
	}

	public void Skip(string reason) => throw new SkipException(reason);

	public void Note(string msg) => Notes.Add(msg);

	public void Info(string msg)
	{
		TestRunner.Write($"    [t+{TicksElapsed}] {msg}");
	}

	private static string Fmt(int v) => v == int.MaxValue ? "∞" : v.ToString();

	// ---------- tracing for repro ----------
	public void StartTrace() { Tracing = true; Info("trace on"); }
	public void StopTrace() { Tracing = false; trackers.Clear(); }

	/// <summary>Log whenever the value changes (checked every tick while tracing).</summary>
	public void Track(string name, Func<int> fn)
	{
		int v = fn();
		trackers.Add((name, fn, v));
		Info($"{name} = {Fmt(v)}");
	}

	public void SampleTrackers()
	{
		if (!Tracing) return;
		for (int i = 0; i < trackers.Count; i++)
		{
			var (name, fn, last) = trackers[i];
			int v;
			try { v = fn(); } catch { continue; }
			if (v == last) continue;
			trackers[i] = (name, fn, v);
			Info($"{name}: {Fmt(last)} -> {Fmt(v)}");
		}
	}
}
