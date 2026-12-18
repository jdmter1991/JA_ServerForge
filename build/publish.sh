#!/usr/bin/env bash
# Builds self-contained JA_ServerForge packages (no .NET install needed on the user's machine).
#   build/publish.sh [version] [runtimes...]      e.g. build/publish.sh 0.1.0 win-x64 linux-x64
# Output: artifacts/JA_ServerForge-<version>-<rid>.zip (portable) and artifacts/publish/<rid>/ (files).
set -euo pipefail
cd "$(dirname "$0")/.."
VERSION="${1:-0.1.0}"; shift || true
RIDS=("$@"); [ ${#RIDS[@]} -eq 0 ] && RIDS=(win-x64 linux-x64)
dotnet test --project tests/JA_ServerForge.Tests -c Release
for RID in "${RIDS[@]}"; do
  OUT="artifacts/publish/$RID"
  rm -rf "$OUT"
  dotnet publish src/JA_ServerForge.App -c Release -r "$RID" --self-contained true \
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none \
    -p:Version="$VERSION" -o "$OUT"
  rm -f "$OUT"/*.pdb
  cp README.md LICENSE THIRD_PARTY_NOTICES.md CHANGELOG.md "$OUT/"
  mkdir -p "$OUT/docs" && cp docs/*.md "$OUT/docs/"
  python3 - "$OUT" "artifacts/JA_ServerForge-$VERSION-$RID.zip" <<'PY' || python - "$OUT" "artifacts/JA_ServerForge-$VERSION-$RID.zip" <<'PY2'
import sys, os, zipfile
src, dst = sys.argv[1], sys.argv[2]
with zipfile.ZipFile(dst, 'w', zipfile.ZIP_DEFLATED) as z:
    for root, _, files in os.walk(src):
        for f in files:
            p = os.path.join(root, f)
            info = zipfile.ZipInfo.from_file(p, os.path.join('JA_ServerForge', os.path.relpath(p, src)))
            if f == 'JA_ServerForge': info.external_attr = 0o755 << 16
            with open(p, 'rb') as fh: z.writestr(info, fh.read(), zipfile.ZIP_DEFLATED)
print('wrote', dst)
PY
import sys, os, zipfile
src, dst = sys.argv[1], sys.argv[2]
with zipfile.ZipFile(dst, 'w', zipfile.ZIP_DEFLATED) as z:
    for root, _, files in os.walk(src):
        for f in files:
            p = os.path.join(root, f)
            info = zipfile.ZipInfo.from_file(p, os.path.join('JA_ServerForge', os.path.relpath(p, src)))
            if f == 'JA_ServerForge': info.external_attr = 0o755 << 16
            with open(p, 'rb') as fh: z.writestr(info, fh.read(), zipfile.ZIP_DEFLATED)
print('wrote', dst)
PY2
done
