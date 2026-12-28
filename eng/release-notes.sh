#!/usr/bin/env bash
# release-notes.sh <tag>: prints what CHANGELOG.md says about a version. Fails if the tag, the project and the change log do
# not agree, so that nothing is published under a wrong number.
set -euo pipefail
cd "$(dirname "$0")/.."
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
if [ "$1" != "v$version" ]; then
  echo "The tag is $1, but Directory.Build.props has the version $version." >&2
  exit 1
fi
notes=$(tr -d '\r' < CHANGELOG.md | awk -v title="## $version" '$0 == title || index($0, title " ") == 1 { found = 1; next } /^## / { found = 0 } found')
if [ -z "${notes//[[:space:]]/}" ]; then
  echo "CHANGELOG.md has nothing about version $version. Add the heading '## $version' with the changes." >&2
  exit 1
fi
if grep -q "^## $version (not published" CHANGELOG.md; then
  echo "CHANGELOG.md says that version $version is not published yet. Write the date there." >&2
  exit 1
fi
printf '%s\n' "$notes"
