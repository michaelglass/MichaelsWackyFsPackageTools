#!/usr/bin/env bash
# Put a pinned jj on a GitHub runner's PATH, for the JjWorkspaceTidy tests, which run
# against real jj repositories. CI runs this before the build (`pre-build-cmd`).
set -euo pipefail

version=0.47.1

case "$RUNNER_OS-$RUNNER_ARCH" in
  Linux-X64)
    asset="jj-v$version-x86_64-unknown-linux-musl.tar.gz"
    sha256=d4b657f622ee50929c8916466dfa3d6a6c17a0a32b50e7b2c793707ec9ebcad7 ;;
  macOS-ARM64)
    asset="jj-v$version-aarch64-apple-darwin.tar.gz"
    sha256=50129b527f7cd6aef82aebd4bb2b670bb56766adc509ef3279c4327aa3592255 ;;
  Windows-X64)
    asset="jj-v$version-x86_64-pc-windows-msvc.zip"
    sha256=72f9f80bc99d07a7f48d5f219cf5bab91f7e906e4b53f6c827948e646cd1152f ;;
  *)
    echo "No pinned jj for $RUNNER_OS-$RUNNER_ARCH: add its asset and digest to $0" >&2
    exit 1 ;;
esac

# Relative paths: on Windows, RUNNER_TEMP is a `D:\` path that sha256sum and tar misread.
directory=.jj-bin
mkdir -p "$directory"
cd "$directory"
curl --fail --silent --show-error --location --retry 3 --output "$asset" \
  "https://github.com/jj-vcs/jj/releases/download/v$version/$asset"
# Windows runners have no shasum, and the sha256sum of macOS has no --check.
if command -v shasum > /dev/null; then digest=(shasum --algorithm 256); else digest=(sha256sum); fi
echo "$sha256  $asset" | "${digest[@]}" --check

case "$asset" in
  # The runner's bash has no unzip; the tar of Windows itself reads zip files.
  *.zip) /c/Windows/System32/tar.exe -xf "$asset" ;;
  *) tar -xzf "$asset" ;;
esac

if [ "$RUNNER_OS" = Windows ]; then cygpath --windows "$PWD"; else pwd; fi >> "$GITHUB_PATH"
./jj --version
