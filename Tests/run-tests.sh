#!/bin/bash
# Build the mod + test mod, deploy to RimWorld 1.7, run the in-game tests, compare with the baseline.
#
#   Tests/run-tests.sh                      all tests, compared with Tests/known-failures.txt
#   Tests/run-tests.sh dynamic.             only tests whose name starts with "dynamic."  (a.,b. = several)
#   Tests/run-tests.sh --repeat 3           run 3 times (2nd run in reverse order) and list flaky tests
#   Tests/run-tests.sh --control            remove the limiter's patches: every test must fail (finds tests that test nothing)
#   Tests/run-tests.sh --update-baseline    accept the current failures as the new baseline
#   Tests/run-tests.sh --keep-open x.       leave the game running afterwards (look at the map)
#   Tests/run-tests.sh --seed 7             different random seed
#   Tests/run-tests.sh --make-fixtures      write reference saves (fixture.* tests) into Tests/Fixtures
#
# Exit code: 0 = no new failures (and nothing flaky / no control suspects), 1 = something needs attention.
set -u
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
GAME_DIR="${RIMWORLD_DIR:-/r/SteamLibrary/steamapps/common/RimWorld}"
LOG="$(cygpath -u "$USERPROFILE")/AppData/LocalLow/Ludeon Studios/RimWorld by Ludeon Studios/Logs/Player.log"
PROFILE="$ROOT/Tests/Profile"
OUT="$PROFILE/SILTests"
RESULTS="$OUT/results.txt"
BASELINE="$ROOT/Tests/known-failures.txt"
TIMEOUT="${TIMEOUT:-1800}"
# Tests start from the mod's default settings: drop whatever the demo map saved into the shared test profile.
rm -f "$PROFILE"/Config/Mod_StorageItemLimiter_*.xml

FILTER=""; REPEAT=1; CONTROL=0; UPDATE_BASELINE=0; KEEP_OPEN=0; SEED=1; MAKE_FIXTURES=0
FIXTURES="$ROOT/Tests/Fixtures"
while [ $# -gt 0 ]; do
  case "$1" in
    --repeat) REPEAT="$2"; shift ;;
    --control) CONTROL=1 ;;
    --update-baseline) UPDATE_BASELINE=1 ;;
    --keep-open) KEEP_OPEN=1 ;;
    --seed) SEED="$2"; shift ;;
    --make-fixtures) MAKE_FIXTURES=1 ;;
    -*) echo "unknown option $1"; exit 2 ;;
    *) FILTER="$1" ;;
  esac
  shift
done

echo "== build"
"$ROOT/build.sh" 1.6 1.7 || exit 1   # both versions must compile; tests run on 1.7
dotnet build -c Release -v q -nologo "$ROOT/Tests/StorageItemLimiter.Tests/Source" | grep -E "error|Warn|Build succeeded" || exit 1

echo "== deploy"
MOD="$GAME_DIR/Mods/StorageItemLimiter"; TMOD="$GAME_DIR/Mods/StorageItemLimiterTests"
rm -rf "$MOD" "$TMOD"; mkdir -p "$MOD" "$TMOD"
cp -r "$ROOT/About" "$ROOT/Languages" "$ROOT/Textures" "$ROOT/1.7" "$MOD/"
cp -r "$ROOT/Tests/StorageItemLimiter.Tests/About" "$ROOT/Tests/StorageItemLimiter.Tests/1.7" "$TMOD/"

# Test-friendly prefs: keep running when unfocused, small window, no cutscenes/autosaves/auto-pause
P="$PROFILE/Config/Prefs.xml"
if [ -f "$P" ]; then
  sed -i -E "s#<runInBackground>[^<]*#<runInBackground>True#; s#<fullscreen>[^<]*#<fullscreen>False#; s#<screenWidth>[^<]*#<screenWidth>1280#; s#<screenHeight>[^<]*#<screenHeight>720#; s#<gravshipCutscenes>[^<]*#<gravshipCutscenes>False#; s#<autosaveIntervalDays>[^<]*#<autosaveIntervalDays>1000#; s#<resetModsConfigOnCrash>[^<]*#<resetModsConfigOnCrash>False#; s#<pauseOnLoad>[^<]*#<pauseOnLoad>False#; s#<automaticPauseMode>[^<]*#<automaticPauseMode>Never#" "$P"
fi
mkdir -p "$PROFILE/Config"; cp "$ROOT/Tests/ModsConfig.test.xml" "$PROFILE/Config/ModsConfig.xml"
# reference saves the persistence tests load
mkdir -p "$PROFILE/Saves"; for f in "$FIXTURES"/*.rws.gz; do [ -f "$f" ] && gunzip -c "$f" > "$PROFILE/Saves/$(basename "$f" .gz)"; done

if ! tasklist //FI "IMAGENAME eq steam.exe" 2>/dev/null | grep -qi steam.exe; then
  echo "!! Steam is not running. Workshop mods (Harmony, Adaptive Storage) only load through Steam. Start Steam and run again."
  exit 1
fi

# run_once <label> <extra game args...>   -> leaves results in $OUT/<label>.txt ; returns 1 if the run did not finish
run_once() {
  local label="$1"; shift
  echo "== run $label (filter='${FILTER:-*}')"
  taskkill //F //IM RimWorld.exe >/dev/null 2>&1
  mkdir -p "$OUT"; rm -f "$RESULTS"
  local args=(-quicktest "-savedatafolder=$(cygpath -m "$PROFILE")" "-siltestseed=$SEED" "$@")
  if [ -n "$FILTER" ]; then args+=("-siltest=$FILTER"); else args+=(-siltest); fi
  [ "$KEEP_OPEN" = 1 ] && args+=(-siltestkeepopen)
  "$GAME_DIR/RimWorld.exe" "${args[@]}" >/dev/null 2>&1 &
  local start=$(date +%s) ok=0
  while true; do
    sleep 5
    if grep -q "SILTEST-DONE" "$RESULTS" 2>/dev/null; then ok=1; [ "$KEEP_OPEN" = 1 ] || sleep 3; break; fi
    if grep -qE "Error while instantiating a mod|Could not load type 'HarmonyLib" "$LOG" 2>/dev/null; then
      echo "!! a mod failed to load (see Player.log)"; grep -m3 -E "Error while instantiating a mod|Could not load type" "$LOG" | cut -c1-300; break
    fi
    if ! tasklist //FI "IMAGENAME eq RimWorld.exe" 2>/dev/null | grep -qi rimworld; then echo "!! game exited before tests finished (crash? see Crashes folder)"; break; fi
    if (( $(date +%s) - start > TIMEOUT )); then echo "!! timeout after ${TIMEOUT}s"; break; fi
  done
  [ "$KEEP_OPEN" = 1 ] && [ "$ok" = 1 ] || taskkill //F //IM RimWorld.exe >/dev/null 2>&1
  cp "$RESULTS" "$OUT/$label.txt" 2>/dev/null
  if grep -q "RUNNER CRASH" "$RESULTS" 2>/dev/null; then echo "!! test runner crashed:"; grep -A3 "RUNNER CRASH" "$RESULTS" | cut -c1-200; ok=0; fi
  grep -E "^[0-9-]+ [0-9:.]+ +(ERROR)" "$LOG" | grep -vE "\[Vulkan|\[GraphicsDevice" | cut -c25-300 | sort | uniq -c | sort -rn | head -10 > "$OUT/$label.game-errors.txt"
  [ "$ok" = 1 ]
}

# "STATUS name" lines from a results file
statuses() { sed -n '/^=== SUMMARY/,$p' "$1" | grep -E "^(PASS|FAIL|ERROR|SKIP) " | awk '{print $1, $2}'; }

ATTENTION=0

if [ "$MAKE_FIXTURES" = 1 ]; then
  FILTER="fixture."
  run_once fixtures || exit 1
  sed -n '/^=== \[/,/^=== SUMMARY/p' "$OUT/fixtures.txt"
  mkdir -p "$FIXTURES"
  for f in "$PROFILE"/Saves/siltest_fixture_*.rws; do gzip -9c "$f" > "$FIXTURES/$(basename "$f").gz" && echo "== fixture: Tests/Fixtures/$(basename "$f").gz"; done
  exit 0
fi

if [ "$CONTROL" = 1 ]; then
  run_once control -siltestcontrol || exit 1
  sed -n '/^CONTROL CHECK/,/^Total/p' "$OUT/control.txt" | grep -v "^Total"
  grep -q "^CONTROL-SUSPECT" "$OUT/control.txt" && exit 1 || exit 0
fi

for i in $(seq 1 "$REPEAT"); do
  extra=()
  (( i % 2 == 0 )) && extra+=(-siltestreverse)
  run_once "run$i" "${extra[@]}" || { echo "!! run $i did not finish"; exit 1; }
done

LAST="$OUT/run$REPEAT.txt"
counts=$(for i in $(seq 1 "$REPEAT"); do statuses "$OUT/run$i.txt" | wc -l; done | sort -u | tr '
' ' ')
echo "== tests per run: $counts"
[ "$(echo $counts | wc -w)" -gt 1 ] && { echo "!! runs executed a different number of tests"; ATTENTION=1; }
echo
sed -n '/^=== SUMMARY/,/^SKIP:/p' "$LAST"
if [ -s "$OUT/run$REPEAT.game-errors.txt" ]; then echo "-- game errors in log:"; cat "$OUT/run$REPEAT.game-errors.txt"; fi

# flaky: a test whose status differs between runs
if [ "$REPEAT" -gt 1 ]; then
  for i in $(seq 1 "$REPEAT"); do statuses "$OUT/run$i.txt"; done | sort -u | awk '{print $2}' | sort | uniq -d > "$OUT/flaky.txt"
  if [ -s "$OUT/flaky.txt" ]; then
    ATTENTION=1; echo; echo "!! FLAKY (different result between runs):"
    while read -r name; do printf "   %-55s" "$name"; for i in $(seq 1 "$REPEAT"); do printf " %s" "$(statuses "$OUT/run$i.txt" | awk -v n="$name" '$2==n{print $1}')"; done; echo; done < "$OUT/flaky.txt"
  else
    echo; echo "== stable: all $REPEAT runs gave identical results"
  fi
fi

# baseline comparison (only meaningful for a full run)
statuses "$LAST" | awk '$1!="PASS" && $1!="SKIP"{print $2}' | sort > "$OUT/failing.txt"
if [ "$UPDATE_BASELINE" = 1 ]; then
  { echo "# Tests expected to fail until the bug they describe is fixed. Update with: Tests/run-tests.sh --update-baseline"; cat "$OUT/failing.txt"; } > "$BASELINE"
  echo "== baseline updated: $(wc -l < "$OUT/failing.txt") known failure(s)"
elif [ -f "$BASELINE" ]; then
  grep -v "^#" "$BASELINE" | sort > "$OUT/baseline.txt"
  ran=$(statuses "$LAST" | awk '{print $2}' | sort)
  new=$(comm -23 "$OUT/failing.txt" "$OUT/baseline.txt")
  fixed=$(comm -13 "$OUT/failing.txt" "$OUT/baseline.txt" | grep -xF -f <(echo "$ran") || true)
  echo
  if [ -n "$new" ]; then ATTENTION=1; echo "!! NEW FAILURES (not in known-failures.txt):"; echo "$new" | sed 's/^/   /'
  else echo "== no new failures"; fi
  [ -n "$fixed" ] && { echo "++ NOW PASSING (remove from known-failures.txt or --update-baseline):"; echo "$fixed" | sed 's/^/   /'; }
  echo "   still failing as known: $(comm -12 "$OUT/failing.txt" "$OUT/baseline.txt" | wc -l)"
fi
echo "   details: $LAST"
exit $ATTENTION
