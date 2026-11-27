#!/usr/bin/env bash
# Puts the full mod (1.5, 1.6 and 1.7) into <RimWorld>/Mods/StorageItemLimiter, ready for the in-game
# "Upload to Steam Workshop" button. Tests/run-tests.sh leaves only the installed game's version there,
# so run this again after any test run, right before uploading.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
GAME_DIR="${RIMWORLD_DIR:-R:/SteamLibrary/steamapps/common/RimWorld}"
MOD="$GAME_DIR/Mods/StorageItemLimiter"

for v in 1.5 1.6 1.7; do
  [ -f "$ROOT/$v/Assemblies/StorageItemLimiterMod.dll" ] || { echo "missing $v build, run ./build.sh"; exit 1; }
done

rm -rf "$MOD"; mkdir -p "$MOD"
cp -r "$ROOT/About" "$ROOT/Languages" "$ROOT/Textures" "$ROOT/1.5" "$ROOT/1.6" "$ROOT/1.7" "$ROOT/LICENSE" "$MOD/"
echo "ready: $MOD"
echo "Workshop id: $(cat "$MOD/About/PublishedFileId.txt")"
