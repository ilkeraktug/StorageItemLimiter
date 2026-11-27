#!/bin/bash
# Build the mod for every supported RimWorld version from the one shared source.
#   ./build.sh          -> 1.5/Assemblies, 1.6/Assemblies and 1.7/Assemblies
#   ./build.sh 1.7      -> only 1.7
# Version-specific code goes behind #if RW_1_5 / #if RW_1_6 / #if RW_1_7.
set -e
ROOT="$(cd "$(dirname "$0")" && pwd)"
VERSIONS="${*:-1.5 1.6 1.7}"
for v in $VERSIONS; do
  echo "== RimWorld $v"
  dotnet build -c Release -v q -nologo -p:GameVersion="$v" "$ROOT/Source/StorageItemLimiter/StorageItemLimiter.csproj" | grep -E "error|Warn|Build succeeded"
done
