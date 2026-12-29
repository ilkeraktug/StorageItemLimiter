# In-game tests (RimWorld 1.5, 1.6, 1.7)

`StorageItemLimiter.Tests` is a dev-only mod that plays the real game and checks the limiter.
Never publish it.

## Run

```bash
Tests/run-tests.sh                      # everything (~1.5 min incl. game start), compared with known-failures.txt
Tests/run-tests.sh dynamic.             # tests whose name starts with "dynamic."  (a.,b. = several)
Tests/run-tests.sh --repeat 3           # 3 runs (2nd in reverse order) -> lists FLAKY tests
Tests/run-tests.sh --control            # limiter patches removed -> every test must fail (lists CONTROL-SUSPECTs)
Tests/run-tests.sh --update-baseline    # accept current failures as Tests/known-failures.txt
Tests/run-tests.sh --keep-open items.   # leave the game open afterwards to look at the map
```

Needs Steam running (Workshop mods only load through Steam). The script builds both mods, copies them
to `<RimWorld>/Mods`, and starts the game with its own profile in `Tests/Profile` (your saves and mod
list are never touched). Results: `Tests/Profile/SILTests/run1.txt` (one per run).

### Other game versions

The tests run on whatever version Steam has installed (read from the game's `Version.txt`). To switch:

```bash
Tests/switch-rimworld-version.sh 1.5    # closes Steam, picks branch version-1.5, waits for the download
Tests/run-tests.sh
Tests/switch-rimworld-version.sh 1.7    # back to "unstable"
```

- 1.5 and 1.6 get their own profile (`Tests/Profile-1.5`, `Tests/Profile-1.6`): an older game must not read
  a newer game's prefs or saves. Results are in `Tests/Profile-<version>/SILTests/`.
- 1.7 builds against the installed game, so it only builds while 1.7 is installed; 1.5/1.6 always build.
- On 1.5: Odyssey is switched off (it came with 1.6, and 1.5 hangs on its leftover Data folder), the gravship
  tests aren't compiled, and the two tests that load the 1.7 reference save are skipped.
- A failed check logs what each hauler was doing and what job it would pick right now (`hauler …` lines).

The script ends with **NEW FAILURES** (not in `known-failures.txt`) and **NOW PASSING** lists; exit code 1
when something needs attention. After fixing a bug, its test moves from the baseline to "now passing".

## Why the results can be trusted

- **Repeatable:** test steps run inside the game tick and every test seeds the random generator from its
  name, so a test plays out the same way every run. Verified: 3 runs (normal, reverse, normal) give identical results.
- **Every test fails without the mod:** the control run removes the limiter's Harmony patches; tests that
  still pass are reported. Tests that *should* pass without the mod (e.g. "unlimited" must not block) are
  marked `PassesWithoutMod = true`.
- **Game errors fail the test:** any `Log.Error` during a test makes it ERROR with the message.
- **Stored numbers aren't enough:** tests that check a limit survives something (gravship, reinstall,
  resize…) also spawn items and check colonists respect it (`Scenario.ExpectEnforced`).
- **"Done hauling" is checked, not guessed:** a test waits until no colonist carries anything, nothing
  changed for 1500 ticks, and no loose item in the arena still has a storage destination.
- **Races only where they are the point:** tests use one hauler unless they test several haulers
  (`*.concurrent_haulers`, `multi.*`, `dynamic.midhaul_*`), which overshoot every run before the fix.

## How a test looks

```csharp
[SilTest("stockpile.limit10", About = "why this test exists")]
static IEnumerable<object> X(TestContext t)
{
    var zone = Arena.Stockpile(Arena.R(22, 22, 4, 4), StoragePriority.Important, ThingDefOf.Steel);
    Limits.Set(zone, ThingDefOf.Steel, 10);          // same path as the limit window
    Arena.SpawnRow(ThingDefOf.Steel, 1, 75, 2, 8);
    yield return Wait.Settle(() => Arena.Count(zone, ThingDefOf.Steel));
    t.ExpectEq(10, Arena.Count(zone, ThingDefOf.Steel), "steel in stockpile");
}
```

- Every test starts in a cleared 40×40 arena with one haul-only colonist (`Arena.UseHaulers(n)` for more).
- Setup problems use `t.Require(...)` ("test setup: …") so a broken setup can never look like a mod bug or a pass.
- Tests describe the **correct** behaviour, so known bugs stay red until fixed.
- `t.StartTrace()` + `t.Track(...)` write a tick-by-tick job/count timeline into results.txt (used by the mid-haul repro).

## Groups

| prefix | what |
|---|---|
| `stockpile.` `dumping.` `shelf.` `smallshelf.` | each storage type × limit 0 / 1 / 10 / -1 / above total, small stacks, several haulers |
| `items.` | quality, stuff, meat types, meals, corpses, the count in the limit window |
| `dynamic.` | limit lowered mid-haul (author's bug), haul extra out, raise limit, priority moves |
| `linked.` | storage groups: shared counting, share/keep settings, unlink, selection side effects |
| `stacks.` | limits set in stacks: hauling, stack-size changes, save/load, copy/link, the windows |
| `languages.` | every translation loads and its texts fit (`demo.languages` saves screenshots of each) |
| `lifecycle.` `zone.` `clear_limits.` | delete, resize, cut, reinstall, copy/paste, clear button |
| `persistence.` | save → load keeps limits, no leak between saves, linked groups, copy toggle |
| `api.` | vanilla storage APIs other mods call (compat) |
| `labels.` | limits keyed by translated label |
| `compat.` | Odyssey gravship (shelf, stockpile, linked shelves), Adaptive Storage |
| `perf.` | store-cell search cost with 30 limited stockpiles |
