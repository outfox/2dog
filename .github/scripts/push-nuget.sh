#!/usr/bin/env bash
# Keep upload concurrency bounded and fail deployment if any package cannot be pushed.
# Usage: push-nuget.sh [dir] [feed index URL]
set -euo pipefail
export NUGET_SOURCE="${2:-https://api.nuget.org/v3/index.json}"
# NuGet's first run migrates its folders; parallel first runs race on that (NuGet-Migrations, ENOENT).
dotnet nuget locals all --list > /dev/null
already_published() {
  local name=${2##*/} status
  [[ -n ${NUGET_CDN:-} ]] || return 1
  status=$(curl --silent --show-error --head --max-time 10 --output /dev/null \
    --write-out '%{http_code}' "$NUGET_CDN/$1/${name,,}") || return 1
  [[ $status == 200 ]] || return 1
  echo "Skipping $name (already published)"
}
export -f already_published
find "${1:-packages}" -maxdepth 1 -type f -name '*.nupkg' -print0 |
  xargs -0 -r -P 4 -I '{}' bash -c '
    if already_published packages "$1"; then
      set -- "${1%.nupkg}.snupkg"
      [[ -f $1 ]] || exit 0
      already_published symbol-packages "$1" && exit 0
    fi
    echo "Pushing $1 to $NUGET_SOURCE..."
    dotnet nuget push "$1" --source "$NUGET_SOURCE" --api-key "$NUGET_API_KEY" --skip-duplicate
  ' _ '{}'
