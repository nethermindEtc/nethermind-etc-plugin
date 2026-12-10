#!/usr/bin/env bash
#
# Decide what the auto-update workflow should do about the latest Nethermind release.
#
#   upgrade  upstream published a newer version than Directory.Packages.props pins
#   rebuild  same version, but upstream re-published it: its release archives no
#            longer match nethermind-release.sha256
#   none     nothing to do: up to date, already proposed, or not ready yet
#
# The decision goes to stdout as key=value lines for $GITHUB_OUTPUT, the reasoning
# to stderr. Whatever cannot be established (a failed API call, an unexpected
# response, a missing pin) is fatal: a failed lookup must never be mistaken for
# "upstream changed".
#
# Usage: scripts/check-nethermind-update.sh >> "$GITHUB_OUTPUT"
#   NETHERMIND_RELEASE_JSON  read the upstream release from this file instead of
#                            the API, to exercise the decision offline
#   SIMULATE_REPUBLISH=true  treat an up-to-date pin as re-published (dry runs)

set -euo pipefail

PROPS="Directory.Packages.props"
PIN="nethermind-release.sha256"
NETHERMIND_REPO="${NETHERMIND_REPO:-NethermindEth/nethermind}"
SCRIPTS=$(cd "$(dirname "$0")" && pwd)

die() { echo "ERROR: $*" >&2; exit 1; }
log() { echo "$*" >&2; }

sha256() {
  if command -v sha256sum >/dev/null; then sha256sum; else shasum -a 256; fi | cut -d' ' -f1
}

version_gt() { # <a> <b>: a > b, both x.y.z
  local a b i
  IFS=. read -r -a a <<<"$1"
  IFS=. read -r -a b <<<"$2"
  for i in 0 1 2; do
    if ((10#${a[i]} > 10#${b[i]})); then return 0; fi
    if ((10#${a[i]} < 10#${b[i]})); then return 1; fi
  done
  return 1
}

# One observation of upstream for the whole decision: version, commit and
# archives all come from the same response.
RELEASE=$(mktemp)
trap 'rm -f "$RELEASE"' EXIT
if [ -n "${NETHERMIND_RELEASE_JSON:-}" ]; then
  cat "$NETHERMIND_RELEASE_JSON" > "$RELEASE"
else
  gh api "repos/$NETHERMIND_REPO/releases/latest" > "$RELEASE"
fi

# The tag doubles as the version everywhere downstream (NuGet package, release
# downloads), so it has to be a plain x.y.z.
latest=$(jq -er '.tag_name' "$RELEASE") || die "no tag_name in the latest $NETHERMIND_REPO release"
[[ $latest =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || die "unexpected latest $NETHERMIND_REPO release tag '$latest'"

manifest=$("$SCRIPTS/nethermind-release-manifest.sh" < "$RELEASE")
manifest_id=$(printf '%s\n' "$manifest" | sha256)

# Only for humans (release notes, pull request text). target_commitish is the
# commit upstream's release workflow ran on, unless the release was cut by hand,
# in which case it can be a branch name and the tag is the reference.
commit=$(jq -r '.target_commitish // ""' "$RELEASE")
if ! [[ $commit =~ ^[0-9a-f]{40}$ ]]; then
  commit=$(gh api "repos/$NETHERMIND_REPO/commits/tags/$latest" --jq '.sha')
  [[ $commit =~ ^[0-9a-f]{40}$ ]] || die "cannot resolve tag $latest of $NETHERMIND_REPO to a commit"
fi

current=$(perl -ne 'print "$1\n" and exit if /Include="Nethermind\.ReferenceAssemblies" Version="([^"]+)"/' "$PROPS")
[[ $current =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || die "cannot read the Nethermind version from $PROPS (got '$current')"
[ -f "$PIN" ] || die "$PIN is missing; create it with scripts/nethermind-release-manifest.sh"

log "Latest Nethermind release: $latest @ ${commit:0:8}"
log "Version in the repo: $current"

action=none
branch=
if [ "$latest" = "$current" ]; then
  if [ "${SIMULATE_REPUBLISH:-}" = true ]; then
    action=rebuild
    # Never pushed: the workflow opens no pull request for a simulation.
    branch="auto-update/nethermind-$latest-rebuild-simulated"
    log "Simulating a re-published Nethermind $latest."
  elif [ "$manifest" = "$(<"$PIN")" ]; then
    log "Up to date: the archives of Nethermind $latest match $PIN."
  else
    action=rebuild
    # Named after the archives (their manifest hash, not a commit), so each
    # upstream state is proposed exactly once.
    branch="auto-update/nethermind-$latest-rebuild-${manifest_id:0:8}"
    log "Nethermind $latest was re-published: its archives no longer match $PIN."
    diff <(cat "$PIN") <(printf '%s\n' "$manifest") >&2 || true
  fi
elif version_gt "$latest" "$current"; then
  action=upgrade
  # Also named after the archives: if upstream re-publishes the new version while
  # its pull request is still open, the next run proposes the new archives.
  branch="auto-update/nethermind-$latest-${manifest_id:0:8}"
  log "Nethermind $latest is newer than $current."
  if [ "${SIMULATE_REPUBLISH:-}" = true ]; then
    echo "::warning::simulate_republish ignored: Nethermind $latest is a new version, so this run is an upgrade." >&2
  fi
else
  # Upstream sometimes demotes a release to pre-release after we moved to it.
  # /releases/latest then falls back to the previous stable.
  log "Latest stable is $latest but the repo is on $current (upstream demoted a release?). Not downgrading."
fi

if [ "$action" != none ] && [ "${SIMULATE_REPUBLISH:-}" != true ]; then
  # A previous run already pushed this update as a branch, and the branch may now
  # carry manual fixes or a decision not to merge it.
  existing=$(git ls-remote --heads origin "refs/heads/$branch")
  if [ -n "$existing" ]; then
    log "Branch $branch already exists, so this update was already proposed. Delete the branch to retry."
    action=none
  fi
fi

if [ "$action" = upgrade ]; then
  # The plugin compiles against the reference assemblies, published separately.
  nupkg="https://api.nuget.org/v3-flatcontainer/nethermind.referenceassemblies/$latest/nethermind.referenceassemblies.$latest.nupkg"
  status=$(curl -sS -o /dev/null -w '%{http_code}' --retry 3 "$nupkg")
  case "$status" in
    200) ;;
    404)
      log "Nethermind.ReferenceAssemblies $latest is not on NuGet yet. Waiting for it."
      action=none
      ;;
    *) die "NuGet answered HTTP $status for $nupkg" ;;
  esac
fi

log "Decision: $action"
echo "action=$action"
echo "branch=$branch"
echo "new_version=$latest"
echo "current_version=$current"
echo "nethermind_sha=${commit:0:8}"
echo "manifest_id=$manifest_id"
