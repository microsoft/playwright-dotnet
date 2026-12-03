#!/bin/bash
# Checks that a build copies only the Node.js that the platform needs.
# The packages must be in ./nupkg, see .github/workflows/nuget-package-tests.yml.
set -eo pipefail

cd "$(dirname "$0")"
out="${RUNNER_TEMP:-${TMPDIR:-/tmp}}/playwright-node-folders"

check() {
  expected="$1"; shift
  rm -rf "$out"
  dotnet build -o "$out" "$@"
  actual=$(ls "$out/.playwright/node" | grep -v LICENSE | xargs)
  if [ "$actual" != "$expected" ]; then
    echo "Expected '$expected' for '$*', got '$actual'"
    exit 1
  fi
}

check win32_x64 -p:PlaywrightPlatform=win-arm64
check win32_x64 -p:PlaywrightPlatform=win-x86
check linux-x64 -p:PlaywrightPlatform=linux-musl-x64
check darwin-arm64 -p:PlaywrightPlatform=osx.13-arm64
# An SDK of another architecture than the OS.
check darwin-x64 -p:NETCoreSdkRuntimeIdentifier=osx-x64 -p:UseAppHost=false
