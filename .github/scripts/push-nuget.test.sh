#!/usr/bin/env bash
set -euo pipefail
script=$(cd "$(dirname "$0")" && pwd)/push-nuget.sh
scratch=$(mktemp -d)
trap 'rm -f "$scratch/bin/"* "$scratch/feed/"* "$scratch/calls/"*; rmdir "$scratch/bin" "$scratch/feed" "$scratch/calls" "$scratch"' EXIT
mkdir "$scratch/bin" "$scratch/feed" "$scratch/calls"
export PATH="$scratch/bin:$PATH" NUGET_API_KEY=test-key CALLS="$scratch/calls"
cat > "$scratch/bin/dotnet" <<'MOCK'
#!/usr/bin/env bash
[[ "$1" == nuget && "$2" == locals ]] && exit 0
[[ "$1" == nuget && "$2" == push && "$4" == --source && "$5" == "$EXPECTED_SOURCE" ]] || exit 1
printf '%s\n' "$3" > "$CALLS/started.$BASHPID"
# A serial publisher cannot release the first four workers.
for attempt in $(seq 1 100); do
  [ "$(find "$CALLS" -type f | wc -l)" -ge 4 ] && break
  sleep 0.02
done
[ "$(find "$CALLS" -type f | wc -l)" -ge 4 ] || exit 1
[[ "$3" != *broken* ]]
MOCK
cat > "$scratch/bin/curl" <<'MOCK'
#!/usr/bin/env bash
[[ " $* " == *' --head '* ]] || exit 1
url=${!#}
case "${url#https://globalcdn.int.nugettest.org/}" in
  packages/one.nupkg|packages/two.nupkg|packages/three.nupkg|symbol-packages/two.snupkg) echo 200 ;;
  */four.nupkg) echo 503 ;;
  *'with space.nupkg') exit 28 ;;
  *) echo 404 ;;
esac
MOCK
chmod +x "$scratch/bin/"*
for name in One two three four 'with space' five; do touch "$scratch/feed/$name.nupkg"; done
touch "$scratch/feed/One.snupkg" "$scratch/feed/two.snupkg"
export EXPECTED_SOURCE=https://api.nuget.org/v3/index.json
bash "$script" "$scratch/feed"
[ "$(find "$CALLS" -type f | wc -l)" -eq 6 ] || { echo 'Wrong packages pushed'; exit 1; }
rm "$CALLS"/*
EXPECTED_SOURCE=https://apiint.nugettest.org/v3/index.json
export NUGET_CDN=https://globalcdn.int.nugettest.org
bash "$script" "$scratch/feed" "$EXPECTED_SOURCE"
[ "$(find "$CALLS" -type f | wc -l)" -eq 4 ] || { echo 'Wrong packages pushed to the test feed'; exit 1; }
for name in One.snupkg four.nupkg 'with space.nupkg' five.nupkg; do
  grep -Fxq "$scratch/feed/$name" "$CALLS"/* || { echo "Missing push for $name"; exit 1; }
done
touch "$scratch/feed/broken.nupkg"
if bash "$script" "$scratch/feed" "$EXPECTED_SOURCE"; then echo 'Ignored a failed package push'; exit 1; fi
echo 'PASS: concurrent NuGet publishing preserves paths and propagates failures'
