#!/bin/bash
set -e
set +x

trap "cd $(pwd -P)" EXIT
cd "$(dirname "$0")"

if [[ ($1 == '--help') || ($1 == '-h') ]]; then
  echo "usage: build.sh <command>"
  echo "commands:"
  echo "  --build-driver        - clone microsoft/playwright into .upstream/ at the commit in"
  echo "                          DRIVER_VERSION, and build the driver from it"
  echo "  --generate            - generate the API and the protocol channels from .upstream/"
  echo "  --roll <ref>          - roll to a microsoft/playwright branch, tag or commit: set DRIVER_VERSION,"
  echo "                          roll Node.js, build the driver and generate"
  echo "  --roll-node           - set NODE_VERSION to the latest Node.js release of the same major"
  echo "                          version, and NODE_SHA256 to the checksums of its downloads"
  echo "  --changes [<from>]    - list the upstream commits to port since <from> (default: DRIVER_VERSION at HEAD)"
  echo "  --help                - show this help"
  echo
  exit 0
fi

if [[ $# == 0 ]]; then
  echo "missing command!"
  echo "try './build.sh --help' for more information"
  exit 1
fi

upstream_url="https://github.com/microsoft/playwright.git"
# The microsoft/playwright clone at DRIVER_VERSION (gitignored). --build-driver manages it.
upstream_repo_path=".upstream"
# The microsoft/playwright commit that the driver is built from.
driver_version_path="DRIVER_VERSION"
# The exact Node.js version that `playwright.ps1 install` downloads to run the driver.
node_version_path="NODE_VERSION"
# The lines of SHASUMS256.txt of that Node.js release for the files that we download.
node_sha256_path="NODE_SHA256"

# The upstream paths that can change the .NET client: the API docs, the JS client that
# the .NET client ports, the code that the JS client shares with the server, the
# assertions, the wire protocol with its serializers and validators, and the script that
# generates the channels.
client_paths=(
  'docs/src/api/'
  'packages/playwright-core/src/client/'
  'packages/isomorphic/'
  'packages/utils/crypto.ts'
  'packages/utils/debug.ts'
  'packages/utils/debugLogger.ts'
  'packages/utils/stackTrace.ts'
  'packages/playwright/src/matchers/'
  'packages/protocol/spec/'
  'packages/protocol/src/serializers.ts'
  'packages/protocol/src/validatorPrimitives.ts'
  'utils/generate_channels.js'
)

# Sets NODE_VERSION to the latest Node.js release of the same major version, and NODE_SHA256
# to the checksums of the files that `playwright.ps1 install` downloads.
function update_node_version() {
  local old_node_version=$(cat "${node_version_path}")
  local node_major_version="${old_node_version%%.*}"
  # The checksum list of the latest release names every file after the release, e.g.
  #   d38bd5e5...  node-v26.13.0-darwin-arm64.tar.gz
  local shasums=$(curl -fsSL "https://nodejs.org/dist/latest-v${node_major_version}.x/SHASUMS256.txt")
  local new_node_version=$(echo "${shasums}" | sed -nE 's/.*node-v([0-9]+\.[0-9]+\.[0-9]+)-.*/\1/p' | head -1)
  if [[ -z "${new_node_version}" ]]; then
    echo "Failed to determine the latest Node.js ${node_major_version}.x version"
    exit 1
  fi
  echo "Rolling Node.js from ${old_node_version} to ${new_node_version}"
  echo "${new_node_version}" > "${node_version_path}"
  echo "${shasums}" | grep -E "  (node-v${new_node_version}-(darwin|linux)-(arm64|x64)\\.tar\\.gz|win-x64/node\\.exe)$" > "${node_sha256_path}" || true
  if [[ $(wc -l < "${node_sha256_path}") -ne 5 ]]; then
    echo "Failed to find the checksums of the five downloads of Node.js ${new_node_version}"
    exit 1
  fi
}

function build_driver() {
  echo "building driver..."
  node utils/build_driver.js
  echo "done"
}

function require_upstream() {
  local driver_version=$(cat "${driver_version_path}")
  if [[ "$(git -C "${upstream_repo_path}" rev-parse HEAD 2>/dev/null)" != "${driver_version}" ]]; then
    echo "${upstream_repo_path}/ is not at ${driver_version}, the commit in ${driver_version_path}. Run: ./build.sh --build-driver"
    exit 1
  fi
}

function generate() {
  # The generators are in utils/. They read the API docs and the protocol of
  # microsoft/playwright with the modules of the same checkout. PW_SRC_DIR names
  # another microsoft/playwright checkout (with `npm ci` done) to generate from, to try
  # a change to the docs or to the protocol. The committed files must come from
  # .upstream/: CI generates them again and fails when they differ.
  local generator_repo_path="${upstream_repo_path}"
  if [[ -n "$PW_SRC_DIR" ]]; then
    generator_repo_path="$PW_SRC_DIR"
    echo "Generating from ${generator_repo_path}, not from ${upstream_repo_path}/"
  else
    require_upstream
  fi
  echo "Generating API..."
  rm -rf src/Playwright/API/Generated/
  node utils/generateDotnetApi.js "$generator_repo_path" "src/Playwright"
  echo "Generating protocol channels..."
  rm -rf "src/Playwright/Impl/Protocol/Generated/"
  node utils/generate_dotnet_channels.js "$generator_repo_path" "src/Playwright"
  echo "Formatting source code..."
  dotnet format src/Playwright
  echo "done"
}

# Prints the commit of a microsoft/playwright branch, tag or commit.
function resolve_ref() {
  local ref="$1"
  if [[ "${ref}" =~ ^[0-9a-f]{40}$ ]]; then
    echo "${ref}"
    return
  fi
  # "^{}" is the commit that an annotated tag points to.
  local names=("refs/tags/${ref}^{}" "refs/tags/${ref}" "refs/heads/${ref}")
  local refs=$(git ls-remote "${upstream_url}" "${names[@]}")
  local name
  for name in "${names[@]}"; do
    local commit=$(echo "${refs}" | awk -v name="${name}" '$2 == name { print $1 }')
    if [[ -n "${commit}" ]]; then
      echo "${commit}"
      return
    fi
  done
  echo "${ref} is not a branch, a tag or a full commit of ${upstream_url}" >&2
  return 1
}

function roll() {
  if [[ -z "$1" ]]; then
    echo "missing <ref>: a microsoft/playwright branch (main, release-1.66), tag (v1.66.0) or commit"
    exit 1
  fi
  local old_driver_version=$(cat "${driver_version_path}")
  local new_driver_version
  new_driver_version=$(resolve_ref "$1")
  echo "Rolling from microsoft/playwright ${old_driver_version} to ${new_driver_version}..."

  echo "${new_driver_version}" > "${driver_version_path}"
  update_node_version

  # The channels generator loads the protocol with the dependencies that the driver build installs.
  build_driver
  generate

  local upstream_package_version=$(node -e "console.log(require('./${upstream_repo_path}/packages/playwright-core/package.json').version)")
  echo "Rolled to microsoft/playwright ${new_driver_version}; the driver reports version ${upstream_package_version}"
}

function changes() {
  require_upstream
  local new_driver_version=$(cat "${driver_version_path}")
  local old_driver_version="$1"
  if [[ -z "${old_driver_version}" ]]; then
    old_driver_version=$(git show "HEAD:${driver_version_path}")
  fi
  if [[ "${old_driver_version}" == "${new_driver_version}" ]]; then
    echo "DRIVER_VERSION is ${new_driver_version} at HEAD too; pass the commit to compare with."
    exit 1
  fi
  # A commit that no branch or tag reaches any more, for example on a deleted branch.
  git -C "${upstream_repo_path}" cat-file -e "${old_driver_version}^{commit}" 2>/dev/null \
    || git -C "${upstream_repo_path}" fetch --quiet origin "${old_driver_version}"
  git -C "${upstream_repo_path}" --no-pager log --oneline --reverse "${old_driver_version}..${new_driver_version}" -- "${client_paths[@]}"
}

CMD="$1"
if [[ ("$CMD" == "--roll") ]]; then
  roll "$2"
elif [[ ("$CMD" == "--roll-node") ]]; then
  update_node_version
elif [[ ("$CMD" == "--build-driver") ]]; then
  build_driver
elif [[ ("$CMD" == "--generate") ]]; then
  generate
elif [[ ("$CMD" == "--changes") ]]; then
  changes "$2"
else
  echo "ERROR: unknown command - $CMD"
  echo "Pass --help for supported commands"
  exit 1
fi
