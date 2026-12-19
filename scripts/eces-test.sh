#!/usr/bin/env bash
set -euo pipefail

# Runs the Ethereum Classic execution spec (ECES) fixtures against the plugin.
# Usage: ./scripts/eces-test.sh [test application options...]
#
# The fixture release is the one eces-fixtures.sha256 pins: its line names the
# release tag and the SHA-256 of the release's fixtures.tar.gz. The blockchain
# and difficulty fixtures run; every state fixture is also filled as a
# blockchain fixture (blockchain_test_from_state_test), which runs through the
# plugin's node.
#
# The test project builds against the Nethermind source of the version the
# plugin targets (Directory.Packages.props), or of NETHERMIND_VERSION if set.
# NETHERMIND_SOURCE names an existing checkout instead of cloning one.
# Downloads and checkouts go to ECES_CACHE (default: .eces/ in the repository).
# Options are passed to the test application, e.g. --filter.

ROOT=$(cd "$(dirname "$0")/.." && pwd)
CACHE=${ECES_CACHE:-$ROOT/.eces}
PROJECT=$ROOT/test/Nethermind.EthereumClassic.Eces.Test
ECES_REPO=classix-dev/ethereum-classic-execution-specs

read -r FIXTURES_SHA256 FIXTURES_PATH < "$ROOT/eces-fixtures.sha256"
TAG=${FIXTURES_PATH%/fixtures.tar.gz}
if ! [[ $FIXTURES_SHA256 =~ ^[0-9a-f]{64}$ && $TAG =~ ^tests(-[a-z]+)?@v[0-9]+\.[0-9]+\.[0-9]+$ && $FIXTURES_PATH == "$TAG/fixtures.tar.gz" ]]; then
    echo "eces-fixtures.sha256 must hold one line: <sha256>  tests[-<name>]@v<version>/fixtures.tar.gz" >&2
    exit 1
fi

FIXTURES=$CACHE/$TAG/fixtures
if [ ! -d "$FIXTURES" ]; then
    mkdir -p "$CACHE/$TAG"
    echo "Downloading the ECES fixtures $TAG..."
    curl -fsSL --retry 3 -o "$CACHE/$FIXTURES_PATH" \
        "https://github.com/$ECES_REPO/releases/download/${TAG/@/%40}/fixtures.tar.gz"
    ACTUAL=$(shasum -a 256 "$CACHE/$FIXTURES_PATH" | cut -d' ' -f1)
    if [ "$ACTUAL" != "$FIXTURES_SHA256" ]; then
        echo "$FIXTURES_PATH has SHA-256 $ACTUAL, eces-fixtures.sha256 pins $FIXTURES_SHA256" >&2
        rm "$CACHE/$FIXTURES_PATH"
        exit 1
    fi
    tar -xzf "$CACHE/$FIXTURES_PATH" -C "$CACHE/$TAG" fixtures/blockchain_tests fixtures/state_tests fixtures/difficulty_tests
    rm "$CACHE/$FIXTURES_PATH"
fi

if [ -z "${NETHERMIND_SOURCE:-}" ]; then
    VERSION=${NETHERMIND_VERSION:-$(sed -n 's/.*Include="Nethermind.ReferenceAssemblies" Version="\([^"]*\)".*/\1/p' "$ROOT/Directory.Packages.props")}
    NETHERMIND_SOURCE=$CACHE/nethermind-$VERSION
    if [ ! -d "$NETHERMIND_SOURCE" ]; then
        echo "Cloning Nethermind $VERSION..."
        git clone --quiet --depth 1 --branch "$VERSION" "https://github.com/NethermindEth/nethermind.git" "$NETHERMIND_SOURCE"
    fi
fi
export NETHERMIND_SOURCE

# NuGet audit is off: it reports advisories published after a Nethermind release
# against that release's dependencies, which this run cannot change.
dotnet build "$PROJECT" --configuration Release -p:NuGetAudit=false

ECES_FIXTURES=$FIXTURES dotnet "$PROJECT/artifacts/bin/Nethermind.EthereumClassic.Eces.Test/release/Nethermind.EthereumClassic.Eces.Test.dll" \
    --progress off "$@"
