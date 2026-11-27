#!/bin/bash
# Switch the Steam install of RimWorld to another game version, without clicking through Steam.
#
#   Tests/switch-rimworld-version.sh 1.5    -> Steam branch "version-1.5"
#   Tests/switch-rimworld-version.sh 1.6    -> Steam branch "version-1.6"
#   Tests/switch-rimworld-version.sh 1.7    -> Steam branch "unstable" (1.7 is only on unstable for now)
#
# How: closes Steam, writes the branch into RimWorld's appmanifest (UserConfig/BetaKey, the same value the
# "Game Versions & Betas" page sets), starts Steam again and waits until it has downloaded that version.
# Then run Tests/run-tests.sh: it picks up the installed version by itself.
set -u
case "${1:-}" in
  1.5) KEY=version-1.5 ;;
  1.6) KEY=version-1.6 ;;
  1.7) KEY=unstable ;;
  *) echo "usage: $0 1.5|1.6|1.7"; exit 2 ;;
esac
LIB="${STEAM_LIBRARY:-/r/SteamLibrary}"
ACF="$LIB/steamapps/appmanifest_294100.acf"
STEAM_WIN='C:\Program Files (x86)\Steam\steam.exe'
STEAM="$(cygpath -u "$STEAM_WIN")"
[ -f "$ACF" ] || { echo "!! $ACF not found (set STEAM_LIBRARY)"; exit 1; }
grep -q '"BetaKey"' "$ACF" || { echo "!! no BetaKey in $ACF: pick any branch once in Steam first"; exit 1; }
running() { tasklist //FI "IMAGENAME eq steam.exe" 2>/dev/null | grep -qi steam.exe; }

echo "[$(date +%T)] closing Steam"
"$STEAM" -shutdown >/dev/null 2>&1 &
for i in $(seq 1 120); do running || break; sleep 1; done
running && { echo "!! Steam did not close"; exit 1; }
sleep 3

# only the UserConfig block (what the player picked); MountedConfig says what is installed now
awk -v key="$KEY" '/"UserConfig"/{u=1} /"MountedConfig"/{u=0} u && /"BetaKey"/{sub(/"BetaKey"[ \t]*"[^"]*"/, "\"BetaKey\"\t\t\"" key "\"")} {print}' "$ACF" > "$ACF.tmp" && mv "$ACF.tmp" "$ACF"

echo "[$(date +%T)] starting Steam, branch $KEY"
# Detach Steam from our stdout/stderr. Steam keeps running, so if it inherited a pipe
# (e.g. `switch-rimworld-version.sh 1.6 | tail`), the reader would never see EOF and hang forever.
cmd //c start "" "$STEAM_WIN" -silent </dev/null >/dev/null 2>&1
for i in $(seq 1 180); do
  sleep 20
  mounted=$(awk '/"MountedConfig"/{m=1} m && /"BetaKey"/{gsub(/"/,""); print $2; exit}' "$ACF")
  flags=$(awk -F'"' '/"StateFlags"/{print $4; exit}' "$ACF")
  if [ "$mounted" = "$KEY" ] && [ "$flags" = "4" ]; then
    echo "[$(date +%T)] installed: $(tr -d '\r' < "$LIB/steamapps/common/RimWorld/Version.txt")"
    exit 0
  fi
done
echo "!! Steam did not finish downloading within an hour"; exit 1
