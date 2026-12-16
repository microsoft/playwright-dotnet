---
name: playwright-dotnet-release
description: Prepare a Playwright .NET release after the rolling PR has merged — mark the version, cut the release branch, add .NET-specific changes to the release notes, draft the GitHub release, and tick the .NET boxes in the internal checklist.
---

Use this skill once the roll PR has merged into `main` and the upstream JS `v1.X.0` is published. The rolling work itself is covered by the [[playwright-roll]] skill.

Throughout this doc, replace `X` with the minor version (e.g. `64` for `1.64.0`) and `<user>` with the fork owner (`gh api user --jq .login`).

Check that the driver is rolled. The `DRIVER_VERSION` file on `main` must have a commit of the upstream `release-1.X` branch: the tag `v1.X.0`, or the tip of the branch, as the user says. The driver reports the version of `playwright-core` at that commit, so it must be `1.X.0`:

```bash
./build.sh --build-driver
pin=$(git -C .upstream rev-parse HEAD)
git -C .upstream fetch origin release-1.X
git -C .upstream merge-base --is-ancestor "$pin" FETCH_HEAD && echo "on release-1.X"
git -C .upstream show "$pin":packages/playwright-core/package.json | grep '"version"'
```

If it is not, roll first (`./build.sh --roll v1.X.0`, or `--roll release-1.X`).

The full release checklist lives in the private `microsoft/playwright-internal` repo as the `v1.X release checklist` issue. Find its number once:

```bash
unset GITHUB_TOKEN
ISSUE=$(gh search issues --repo microsoft/playwright-internal "v1.X release checklist" --json number --jq '.[0].number')
```

Tick each .NET box incrementally (one PATCH per item) so the issue reflects accurate state if the flow is interrupted. The PR links in a new checklist are copied from the previous release, so replace them as you go:

```bash
gh api repos/microsoft/playwright-internal/issues/$ISSUE --jq '.body' > /tmp/body.md
# edit /tmp/body.md to flip "- [ ]" → "- [x]" on the relevant .NET item
gh api repos/microsoft/playwright-internal/issues/$ISSUE -X PATCH --field body=@/tmp/body.md
```

## 1. Mark the version on `main`

Set `AssemblyVersion` in `src/Common/Version.props` to `1.X.0`, dropping any suffix. `PackageVersion` stays `$(AssemblyVersion)`. Then PR it to `main`:

```bash
git fetch upstream main
git checkout -b mark-v1.X.0 upstream/main
# edit src/Common/Version.props: <AssemblyVersion>1.X.0</AssemblyVersion>
git commit -am "chore: mark v1.X.0"
git push -u origin mark-v1.X.0
gh pr create --repo microsoft/playwright-dotnet --head <user>:mark-v1.X.0 --base main \
  --title "chore: mark v1.X.0" \
  --body "Updates \`AssemblyVersion\` to \`1.X.0\` for the v1.X release."
```

The diff is exactly one line in `Version.props` (e.g. microsoft/playwright-dotnet#3382). Anything else is a red flag.

## 2. Cut the release branch

Once the mark PR has merged, push `release-1.X` from `upstream/main`, then confirm it carries the new version:

```bash
git fetch upstream main
git push upstream upstream/main:refs/heads/release-1.X
git show upstream/release-1.X:src/Common/Version.props | grep AssemblyVersion
```

## 3. Release notes

The .NET notes in `docs/src/release-notes-csharp.md` are written upstream together with the Node.js notes, following the `playwright-release-notes` skill (`.claude/skills/playwright-release-notes/SKILL.md` on `main` of `microsoft/playwright`). Assume the `## Version 1.X` section is already on `release-1.X`, and only add what's missing: significant changes that only the .NET port has, such as a new NUnit, MSTest or xUnit integration feature or a .NET-only API. Leave out minor bug fixes. To find candidates, list this repo's changes since the previous release branch was cut:

```bash
git log --oneline --no-merges $(git merge-base upstream/release-1.<X-1> upstream/main)..upstream/main | grep -E '^\w+ (feat|fix)'
```

Ask the user before adding anything. Send the update upstream as `docs: release notes for v1.X .NET`, covering both upstream and .NET-specific changes, and cherry-pick it to `release-1.X`.

Write the GitHub release body from the section as step 3 of the upstream skill describes, and save it as `/tmp/v1.X.0-release-notes.md`. Create the draft directly against `release-1.X`. Drafting against `main` and retargeting later is fragile, because every `gh release edit` rotates the `untagged-<hash>` ID:

```bash
gh release create v1.X.0 --repo microsoft/playwright-dotnet --draft \
  --title "v1.X.0" --notes-file /tmp/v1.X.0-release-notes.md --target release-1.X
```

## 4. Publish

The user publishes the draft release manually. Publishing creates the `v1.X.0` tag, which triggers the Azure DevOps pipelines:
- `.azure-pipelines/publish.yml` pushes the packages to NuGet. It pushes the `Microsoft.Playwright.Node` packages only when nuget.org does not have the version in `NODE_VERSION`.
- `.azure-pipelines/publish-docker.yml` pushes the Docker images.

The checklist links both pipelines. Tick its boxes once they succeed.
