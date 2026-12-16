#!/bin/bash
# Runs the whole test suite once per other-mod set (Pick Up And Haul, stack mods, Recycling, Deep Storage,
# more Adaptive Storage modules) on the installed RimWorld version. Every test then also runs with that mod,
# and the modcompat.* tests check the mod itself. The mods must be subscribed on Steam.
#
#   Tests/run-compat.sh            every set this game version has
#   Tests/run-compat.sh puah       one set (names below)
#
# Results: Tests/Profile*/SILTests/compat-<set>.txt and a summary at the end.
set -u
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
GAME_DIR="${RIMWORLD_DIR:-/r/SteamLibrary/steamapps/common/RimWorld}"
GV="$(head -c 3 "$GAME_DIR/Version.txt")"
if [ "$GV" = 1.7 ]; then OUT="$ROOT/Tests/Profile/SILTests"; else OUT="$ROOT/Tests/Profile-$GV/SILTests"; fi

# name|packageIds (load order)|versions
SETS="
puah|memegoddess.pickupandhaul|1.7
puah|mehni.pickupandhaul|1.5 1.6
ogrestack|ogre.ogrestack|1.5 1.6 1.7
increasedstack|taveron.increasedstack|1.5 1.6
recycling|oskarpotocki.vanillafactionsexpanded.core,vanillaexpanded.recycling|1.5 1.6 1.7
deepstorage|lwm.deepstorage|1.5
adaptive-modules|asf.deepstorage,adaptive.simplestorage|1.5 1.6 1.7
"

ONLY="${1:-}"
SUMMARY=""
while IFS='|' read -r name mods versions; do
  [ -z "$name" ] && continue
  [ -n "$ONLY" ] && [ "$name" != "$ONLY" ] && continue
  case " $versions " in *" $GV "*) ;; *) continue ;; esac
  echo; echo "######## $name ($mods) on $GV"
  out=$("$ROOT/Tests/run-tests.sh" --mods "$mods" 2>&1); code=$?
  echo "$out" | sed -n '/=== SUMMARY/,$p'
  cp "$OUT/run1.txt" "$OUT/compat-$name.txt" 2>/dev/null
  cp "$OUT/run1.game-errors.txt" "$OUT/compat-$name.game-errors.txt" 2>/dev/null
  counts=$(echo "$out" | grep -E "^(PASS|FAIL|ERROR|SKIP):" | tr '\n' ' ')
  newf=$(echo "$out" | sed -n '/NEW FAILURES/,/^==/p' | grep -E "^ +(FAIL|ERROR)" | tr -s ' ' | tr '\n' ';')
  SUMMARY+="$name: $counts exit=$code ${newf:+NEW: $newf}"$'\n'
done <<< "$SETS"

echo; echo "======== compat summary ($GV)"; echo "$SUMMARY"
