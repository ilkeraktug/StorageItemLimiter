#!/bin/bash
# Build the mod + test mod, deploy to the installed RimWorld, run the in-game tests, compare with the baseline.
# Works on whatever version Steam has installed (1.5, 1.6 or 1.7: read from the game's Version.txt).
#
#   Tests/run-tests.sh                      all tests, compared with Tests/known-failures.txt
#   Tests/run-tests.sh dynamic.             only tests whose name starts with "dynamic."  (a.,b. = several)
#   Tests/run-tests.sh --repeat 3           run 3 times (2nd run in reverse order) and list flaky tests
#   Tests/run-tests.sh --control            remove the limiter's patches: every test must fail (finds tests that test nothing)
#   Tests/run-tests.sh --update-baseline    accept the current failures as the new baseline
#   Tests/run-tests.sh --keep-open x.       leave the game running afterwards (look at the map)
#   Tests/run-tests.sh --seed 7             different random seed
#   Tests/run-tests.sh --make-fixtures      write reference saves (fixture.* tests) into Tests/Fixtures
#   Tests/run-tests.sh --mods a.b,c.d       also load these Workshop mods (packageIds), see run-compat.sh
#   Tests/run-tests.sh --trace x.           log every haul job of every test (long output)
#
# Exit code: 0 = no new failures (and nothing flaky / no control suspects), 1 = something needs attention.
set -u
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
GAME_DIR="${RIMWORLD_DIR:-/r/SteamLibrary/steamapps/common/RimWorld}"
GAME_VERSION_FULL="$(tr -d '\r\n' < "$GAME_DIR/Version.txt")"   # e.g. "1.6.4871 rev590"
GV="${GAME_VERSION_FULL:0:3}"                                    # e.g. "1.6"
case "$GV" in 1.5|1.6|1.7) ;; *) echo "!! unsupported game version '$GAME_VERSION_FULL'"; exit 2 ;; esac
LOGDIR="$(cygpath -u "$USERPROFILE")/AppData/LocalLow/Ludeon Studios/RimWorld by Ludeon Studios"
# 1.7 (Waylith) writes Logs/Player.log; 1.5/1.6 (Unity) write Player.log next to it
if [ "$GV" = 1.7 ]; then LOG="$LOGDIR/Logs/Player.log"; else LOG="$LOGDIR/Player.log"; fi
# 1.7 ships RimWorld.exe; 1.5/1.6 ship the Unity player RimWorldWin64.exe
if [ "$GV" = 1.7 ]; then GAME_EXE=RimWorld.exe; else GAME_EXE=RimWorldWin64.exe; fi
# each game version gets its own profile: an older game must not read a newer game's prefs/saves
if [ "$GV" = 1.7 ]; then PROFILE="$ROOT/Tests/Profile"; else PROFILE="$ROOT/Tests/Profile-$GV"; fi
OUT="$PROFILE/SILTests"
RESULTS="$OUT/results.txt"
BASELINE="$ROOT/Tests/known-failures.txt"
[ "$GV" != 1.7 ] && [ -f "$ROOT/Tests/known-failures-$GV.txt" ] && BASELINE="$ROOT/Tests/known-failures-$GV.txt"
echo "== RimWorld $GAME_VERSION_FULL (profile: ${PROFILE#$ROOT/})"
TIMEOUT="${TIMEOUT:-1800}"
# Tests start from the mod's default settings: drop whatever the demo map saved into the shared test profile.
rm -f "$PROFILE"/Config/Mod_StorageItemLimiter_*.xml

FILTER=""; REPEAT=1; CONTROL=0; UPDATE_BASELINE=0; KEEP_OPEN=0; SEED=1; MAKE_FIXTURES=0; EXTRA_MODS=""; TRACE=0
FIXTURES="$ROOT/Tests/Fixtures"
while [ $# -gt 0 ]; do
  case "$1" in
    --repeat) REPEAT="$2"; shift ;;
    --control) CONTROL=1 ;;
    --update-baseline) UPDATE_BASELINE=1 ;;
    --keep-open) KEEP_OPEN=1 ;;
    --seed) SEED="$2"; shift ;;
    --make-fixtures) MAKE_FIXTURES=1 ;;
    --mods) EXTRA_MODS="$2"; shift ;;
    --trace) TRACE=1 ;;
    -*) echo "unknown option $1"; exit 2 ;;
    *) FILTER="$1" ;;
  esac
  shift
done

echo "== build"
# 1.5/1.6 compile against NuGet references, so they always build; 1.7 compiles against the installed game,
# so it only builds while 1.7 is installed.
BUILD_VERSIONS="1.5 1.6"; [ "$GV" = 1.7 ] && BUILD_VERSIONS="1.5 1.6 1.7"
build_out=$("$ROOT/build.sh" $BUILD_VERSIONS 2>&1); echo "$build_out"
echo "$build_out" | grep -q " error " && { echo "!! mod build failed"; exit 1; }
test_out=$(dotnet build -c Release -v q -nologo -p:GameVersion="$GV" "$ROOT/Tests/StorageItemLimiter.Tests/Source" 2>&1 | grep -E "error|Warn|Build succeeded"); echo "$test_out"
echo "$test_out" | grep -q " error " && { echo "!! test mod build failed"; exit 1; }

echo "== deploy"
MOD="$GAME_DIR/Mods/StorageItemLimiter"; TMOD="$GAME_DIR/Mods/StorageItemLimiterTests"
rm -rf "$MOD" "$TMOD"; mkdir -p "$MOD" "$TMOD"
cp -r "$ROOT/About" "$ROOT/Languages" "$ROOT/Textures" "$ROOT/$GV" "$MOD/"
cp -r "$ROOT/Tests/StorageItemLimiter.Tests/About" "$ROOT/Tests/StorageItemLimiter.Tests/$GV" "$TMOD/"

# Test-friendly prefs: keep running when unfocused, small window, no cutscenes/autosaves/auto-pause
P="$PROFILE/Config/Prefs.xml"
if [ ! -f "$P" ]; then
  # first run of this profile: the game fills in everything not listed
  mkdir -p "$PROFILE/Config"
  printf '<?xml version="1.0" encoding="utf-8"?>\n<PrefsData>\n  <runInBackground>True</runInBackground>\n  <fullscreen>False</fullscreen>\n  <screenWidth>1280</screenWidth>\n  <screenHeight>720</screenHeight>\n  <autosaveIntervalDays>1000</autosaveIntervalDays>\n  <resetModsConfigOnCrash>False</resetModsConfigOnCrash>\n  <pauseOnLoad>False</pauseOnLoad>\n  <automaticPauseMode>Never</automaticPauseMode>\n</PrefsData>\n' > "$P"
fi
if [ -f "$P" ]; then
  sed -i -E "s#<runInBackground>[^<]*#<runInBackground>True#; s#<fullscreen>[^<]*#<fullscreen>False#; s#<screenWidth>[^<]*#<screenWidth>1280#; s#<screenHeight>[^<]*#<screenHeight>720#; s#<gravshipCutscenes>[^<]*#<gravshipCutscenes>False#; s#<autosaveIntervalDays>[^<]*#<autosaveIntervalDays>1000#; s#<resetModsConfigOnCrash>[^<]*#<resetModsConfigOnCrash>False#; s#<pauseOnLoad>[^<]*#<pauseOnLoad>False#; s#<automaticPauseMode>[^<]*#<automaticPauseMode>Never#" "$P"
fi
mkdir -p "$PROFILE/Config"
sed "s#<version>[^<]*</version>#<version>$GAME_VERSION_FULL</version>#" "$ROOT/Tests/ModsConfig.test.xml" > "$PROFILE/Config/ModsConfig.xml"
# Odyssey came with 1.6. Steam keeps its Data folder on the 1.5 branch, and 1.5 hangs trying to load it.
# Only take it out of activeMods: if it were missing from knownExpansions too, the game would treat it as newly
# installed and switch it back on.
[ "$GV" = 1.5 ] && sed -i '/<activeMods>/,/<\/activeMods>/{/ludeon.rimworld.odyssey/d}' "$PROFILE/Config/ModsConfig.xml"
# Extra Workshop mods for a compatibility run: loaded before this mod, in the order given.
if [ -n "$EXTRA_MODS" ]; then
  echo "== extra mods: $EXTRA_MODS"
  for m in $(echo "$EXTRA_MODS" | tr ',' ' ' | tr 'A-Z' 'a-z'); do
    sed -i "s#^\(\s*\)<li>ilkeraktug.storageitemlimitermod</li>#\1<li>$m</li>\n&#" "$PROFILE/Config/ModsConfig.xml"
  done
fi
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
  taskkill //F //IM "$GAME_EXE" >/dev/null 2>&1
  mkdir -p "$OUT"; rm -f "$RESULTS"
  local args=(-quicktest "-savedatafolder=$(cygpath -m "$PROFILE")" "-siltestseed=$SEED" "$@")
  if [ -n "$FILTER" ]; then args+=("-siltest=$FILTER"); else args+=(-siltest); fi
  [ "$KEEP_OPEN" = 1 ] && args+=(-siltestkeepopen)
  [ "$TRACE" = 1 ] && args+=(-siltesttrace)
  "$GAME_DIR/$GAME_EXE" "${args[@]}" >/dev/null 2>&1 &
  local start=$(date +%s) ok=0
  while true; do
    sleep 5
    if grep -q "SILTEST-DONE" "$RESULTS" 2>/dev/null; then ok=1; [ "$KEEP_OPEN" = 1 ] || sleep 3; break; fi
    if grep -qE "Error while instantiating a mod|Could not load type 'HarmonyLib" "$LOG" 2>/dev/null; then
      echo "!! a mod failed to load (see Player.log)"; grep -m3 -E "Error while instantiating a mod|Could not load type" "$LOG" | cut -c1-300; break
    fi
    if ! tasklist //FI "IMAGENAME eq $GAME_EXE" 2>/dev/null | grep -qi rimworld; then echo "!! game exited before tests finished (crash? see Crashes folder)"; break; fi
    if (( $(date +%s) - start > TIMEOUT )); then echo "!! timeout after ${TIMEOUT}s"; break; fi
  done
  [ "$KEEP_OPEN" = 1 ] && [ "$ok" = 1 ] || taskkill //F //IM "$GAME_EXE" >/dev/null 2>&1
  cp "$RESULTS" "$OUT/$label.txt" 2>/dev/null
  if grep -q "RUNNER CRASH" "$RESULTS" 2>/dev/null; then echo "!! test runner crashed:"; grep -A3 "RUNNER CRASH" "$RESULTS" | cut -c1-200; ok=0; fi
  if [ "$GV" = 1.7 ]; then
    grep -E "^[0-9-]+ [0-9:.]+ +(ERROR)" "$LOG" | grep -vE "\[Vulkan|\[GraphicsDevice" | cut -c25-300 | sort | uniq -c | sort -rn | head -10 > "$OUT/$label.game-errors.txt"
  else
    # Unity's Player.log has no levels: count exception lines instead
    grep -aE "Exception|^Error |Could not " "$LOG" | grep -avE "^ *at |^\(Filename|SILTest" | cut -c1-280 | sort | uniq -c | sort -rn | head -10 > "$OUT/$label.game-errors.txt"
  fi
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
