#!/usr/bin/env bash
# Regenerates the packaged manifests. Usage: tools/generate_manifests.sh <OpenJK source> <NicJK source> [NicJK build label]
set -euo pipefail
OPENJK="$1"; NICJK="$2"; LABEL="${3:-NicJK}"
OUT=src/JA_ServerForge.Core/Metadata/Packaged
G="dotnet run --project tools/JA_ServerForge.ManifestGen --"
$G --source "$OPENJK" --id openjk --name "OpenJK" --build "OpenJK $(git -C "$OPENJK" rev-parse --short HEAD 2>/dev/null || echo source)" --out $OUT/openjk.manifest.json
$G --source "$NICJK" --id nicjk --name "NicJK" --build "$LABEL" --upstream "$OPENJK/codemp/game/g_xcvar.h" --curated tools/metadata/nicjk.curated.json --out $OUT/nicjk.manifest.json
