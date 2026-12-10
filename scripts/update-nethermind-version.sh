#!/usr/bin/env bash
#
# Point the plugin at a Nethermind release.
#
#   upgrade <version>  Move to a newer Nethermind version. The plugin version
#                      restarts at <version>.0.
#   rebuild            Stay on the current Nethermind version, whose release
#                      upstream re-published with different archives. The plugin
#                      revision goes up by one (x.y.z.N -> x.y.z.N+1).
#
# The plugin version only ever moves forward: `upgrade` refuses a version that is
# not newer than the current one, and `rebuild` never touches anything but the
# revision.
#
# Both modes also:
# - record the archives of the release in nethermind-release.sha256, which is
#   what the bundles are built from and checked against;
# - align the dependencies we share with Nethermind to the versions that release
#   was built against. Nethermind's own assemblies are compiled against those
#   (strong-named) versions, so a mismatch fails the build with CS1705 even when
#   our own code needs no changes.
#
# Usage: scripts/update-nethermind-version.sh upgrade <version>
#        scripts/update-nethermind-version.sh rebuild

set -euo pipefail

usage() { echo "usage: $0 upgrade <version> | rebuild" >&2; exit 2; }
die() { echo "ERROR: $*" >&2; exit 1; }

MODE="${1:-}"
case "$MODE" in
  upgrade) [ $# -eq 2 ] || usage ;;
  rebuild) [ $# -eq 1 ] || usage ;;
  *) usage ;;
esac

PROPS="Directory.Packages.props"
CSPROJ="src/Nethermind.EthereumClassic/Nethermind.EthereumClassic.csproj"
PIN="nethermind-release.sha256"
NETHERMIND_REPO="${NETHERMIND_REPO:-NethermindEth/nethermind}"
SCRIPTS=$(cd "$(dirname "$0")" && pwd)

# Packages both Nethermind and the plugin reference, which must stay in lockstep.
# Test-only packages are deliberately excluded: they never meet Nethermind across
# an assembly boundary, so pinning those ourselves is fine.
#
# Only strong-named packages can actually break the build: CS1705 is not raised
# for references without a public key token. Today that means Autofac. Int256 is
# synced for runtime hygiene (so we compile against the Int256 the node loads),
# not to keep the compiler happy — it is not strong-named.
SHARED_PACKAGES=(Autofac Nethermind.Numerics.Int256)

# Package names are matched literally. Names ending in digits (Int256) would
# otherwise let a loose pattern capture part of the name as the version.
pkg_version() { # <file> <package>
  PKG="$2" perl -ne '
    my $pkg = quotemeta($ENV{PKG});
    print "$1\n" and exit if /Include="$pkg" Version="([^"]+)"/;
  ' "$1"
}

set_pkg_version() { # <file> <package> <version>
  PKG="$2" VERSION="$3" perl -pi -e '
    my $pkg = quotemeta($ENV{PKG});
    s/(Include="$pkg" Version=")[^"]+(")/$1$ENV{VERSION}$2/;
  ' "$1"
}

plugin_version() {
  perl -ne 'print "$1\n" and exit if m|<Version>([^<]+)</Version>|' "$CSPROJ"
}

set_plugin_version() { # <version>
  VERSION="$1" perl -pi -e 's|<Version>[^<]+</Version>|<Version>$ENV{VERSION}</Version>|' "$CSPROJ"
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

# Where we are. The plugin version is <Nethermind version>.<revision>; anything
# else means the files drifted from what this script understands.
CURRENT_VERSION=$(pkg_version "$PROPS" "Nethermind.ReferenceAssemblies")
[[ $CURRENT_VERSION =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] \
  || die "cannot read the Nethermind version from $PROPS (got '$CURRENT_VERSION')"
CURRENT_PLUGIN=$(plugin_version)
[[ $CURRENT_PLUGIN =~ ^([0-9]+\.[0-9]+\.[0-9]+)\.([0-9]+)$ ]] \
  || die "cannot read the plugin version from $CSPROJ (got '$CURRENT_PLUGIN')"
REVISION="${BASH_REMATCH[2]}"
[ "${BASH_REMATCH[1]}" = "$CURRENT_VERSION" ] \
  || die "$CSPROJ is at $CURRENT_PLUGIN but $PROPS pins Nethermind $CURRENT_VERSION"

# Where we are going.
case "$MODE" in
  upgrade)
    NEW_VERSION="$2"
    [[ $NEW_VERSION =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || die "'$NEW_VERSION' is not a Nethermind version (x.y.z)"
    version_gt "$NEW_VERSION" "$CURRENT_VERSION" \
      || die "Nethermind $NEW_VERSION is not newer than $CURRENT_VERSION; for a re-published $CURRENT_VERSION use 'rebuild'"
    NEW_PLUGIN="$NEW_VERSION.0"
    ;;
  rebuild)
    NEW_VERSION="$CURRENT_VERSION"
    NEW_PLUGIN="$CURRENT_VERSION.$((10#$REVISION + 1))"
    ;;
esac

echo "Nethermind $CURRENT_VERSION -> $NEW_VERSION, plugin $CURRENT_PLUGIN -> $NEW_PLUGIN"

# Look upstream up before touching anything, so a failed lookup leaves the tree as it was.
MANIFEST=$(gh api "repos/$NETHERMIND_REPO/releases/tags/$NEW_VERSION" | "$SCRIPTS/nethermind-release-manifest.sh")

set_pkg_version "$PROPS" "Nethermind.ReferenceAssemblies" "$NEW_VERSION"
set_plugin_version "$NEW_PLUGIN"
printf '%s\n' "$MANIFEST" > "$PIN"

# Fail loudly rather than silently releasing the old version: a no-op bump means
# the file layout drifted from what the patterns above expect.
got=$(pkg_version "$PROPS" "Nethermind.ReferenceAssemblies")
[ "$got" = "$NEW_VERSION" ] || die "$PROPS still pins Nethermind.ReferenceAssemblies $got after the bump"
got=$(plugin_version)
[ "$got" = "$NEW_PLUGIN" ] || die "$CSPROJ is at $got after the bump, expected $NEW_PLUGIN"

echo "Aligning shared dependencies with Nethermind $NEW_VERSION"
UPSTREAM_PROPS=$(mktemp)
trap 'rm -f "$UPSTREAM_PROPS"' EXIT
URL="https://raw.githubusercontent.com/$NETHERMIND_REPO/$NEW_VERSION/Directory.Packages.props"

if curl -fsSL "$URL" -o "$UPSTREAM_PROPS"; then
  for pkg in "${SHARED_PACKAGES[@]}"; do
    theirs=$(pkg_version "$UPSTREAM_PROPS" "$pkg")
    ours=$(pkg_version "$PROPS" "$pkg")
    if [ -z "$theirs" ]; then
      echo "  $pkg: not declared upstream, left at $ours"
    elif [ "$theirs" = "$ours" ]; then
      echo "  $pkg: already aligned at $ours"
    else
      set_pkg_version "$PROPS" "$pkg" "$theirs"
      echo "  $pkg: $ours -> $theirs"
    fi
  done
else
  # Not fatal: if this leaves a dependency stale the build fails below and the
  # workflow opens a PR, which is the same outcome as before this check existed.
  echo "WARNING: could not fetch $URL — shared dependencies not verified" >&2
fi

echo
echo "Resulting versions:"
grep -E 'PackageVersion Include' "$PROPS"
grep -E '<Version>' "$CSPROJ"
echo
echo "Pinned Nethermind archives ($PIN):"
cat "$PIN"
