#!/usr/bin/env bash
#
# Print the manifest of a Nethermind GitHub release: its runtime archives, one
# per line in sha256sum format, sorted by name.
#
# The manifest identifies the upstream binaries our bundles are built from. It is
# committed as nethermind-release.sha256, so an upstream release re-published
# under the same version shows up as a difference against that file, and every
# archive that goes into a bundle is checked against it.
#
# The digests are the ones GitHub computes for each release asset. The release's
# target_commitish is deliberately not part of this: it may hold a branch name
# (Nethermind 1.35.8 has "release/1.35.8"), and it says nothing about the assets.
#
# Usage: gh api repos/NethermindEth/nethermind/releases/tags/<tag> \
#          | scripts/nethermind-release-manifest.sh
#   Reads a release, as the GitHub REST API returns it, on stdin. Fails without
#   printing anything unless every archive has a name and a digest it can vouch for.

set -euo pipefail

jq -er '
  [ .assets[]
    | select(.name | endswith(".zip"))
    # Attached to some releases (2.1.0, 2.2.0). Not a runtime archive.
    | select(.name | endswith("-ref-assemblies.zip") | not) ]
  # A release whose upload is incomplete must not pass for a re-published one.
  | . as $zips
  | ([ "linux-arm64", "linux-x64", "macos-arm64", "macos-x64", "windows-x64" ][]
      | . as $arch
      | if ([ $zips[] | select(.name | endswith("-\($arch).zip")) ] | length) != 1
        then error("the release does not have exactly one \($arch) archive") else empty end),
    $zips
  | sort_by(.name)
  | map(
      if .state != "uploaded" then
        error("asset \(.name) is still being uploaded")
      elif (.name | test("^[A-Za-z0-9._+-]+$") | not) then
        error("unexpected asset name \(.name)")
      elif ((.digest // "") | test("^sha256:[0-9a-f]{64}$") | not) then
        error("asset \(.name) has no sha256 digest")
      else
        "\(.digest | ltrimstr("sha256:"))  \(.name)"
      end)
  | .[]
'
