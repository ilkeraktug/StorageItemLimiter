#!/bin/bash
# Launch RimWorld 1.7 with the isolated test profile, wait, then close it.
GAME="R:/SteamLibrary/steamapps/common/RimWorld/RimWorld.exe"
PROFILE="$(cd "$(dirname "$0")" && pwd -W)/Profile"
WAIT=${1:-120}
"$GAME" -quicktest "-savedatafolder=$PROFILE" &
PID=$!
sleep "$WAIT"
taskkill //F //IM RimWorld.exe >/dev/null 2>&1 || kill $PID 2>/dev/null
echo "done after ${WAIT}s"
