# Build, test and release

[English docs](README.md) · [简体中文](../zh/BUILD.md)

## Build and install

Use the [Mono game with its required dependencies](README.md#install-or-update), PowerShell 7 and .NET SDK 8 or later. Run commands at the root of a **source checkout**. The installation ZIP includes documentation, not the linked scripts, source files or workflows.

```powershell
# Compile, run regression tests and stage the folder and ZIP
pwsh -File ./scripts/Build.ps1

# Close the game before installing the staged folder
pwsh -File ./scripts/Install.ps1
```

[Build.ps1](../../scripts/Build.ps1) and [Install.ps1](../../scripts/Install.ps1) assume the game root is two directories above the project. Pass `-GameRoot 'D:\Games\Casualties Unknown'` to override it. The installer preserves existing language files. Alternatively, drag `dist/NotEnoughItems/` into `BepInEx/plugins/`, or close the game and use `pwsh -File ./scripts/Install.ps1 -Build` to build, test and install in one step.

## Package a release

[Release.ps1](../../scripts/Release.ps1) needs Git history. Prepare the [version and release notes](#versions-and-changelogs) first. **Choose one command** for the intended operation; do not run the list in sequence.

```powershell
# Routine prerelease: patch for small changes, minor for larger changes
pwsh -File ./scripts/Release.ps1 -Bump patch

# Same operation when the checkout is outside the game's mods directory
pwsh -File ./scripts/Release.ps1 -Bump patch -GameRoot 'D:\Games\Casualties Unknown'

# Rebuild an already synchronized version without bumping it
pwsh -File ./scripts/Release.ps1

# Only with explicit user authorization for a stable release
pwsh -File ./scripts/Release.ps1 -Stable
```

The script builds in Release configuration, runs regression tests and uses the DLL product version from [Directory.Build.props](../../src/Directory.Build.props), the sole version source. It writes `dist/NotEnoughItems-<version>.zip` with just one top-level `NotEnoughItems/` folder, prints its SHA-256 and writes a `.zip.sha256` sidecar. It replaces local artifacts for the same version without installing or uploading them. A no-bump rerun requires a clean committed version or a properly bumped working tree with matching notes. For unversioned local edits or a checkout without history, use `Build.ps1` instead.

## Versions and changelogs

**Documentation-only edits need no bump.** For source, build configuration, workflow, asset, localization, script or test changes, bump once per batch using the largest applicable change. Routine releases are `x.y.z-dev`, including explicitly supplied numeric versions. Use `-Bump patch` for small changes and `-Bump minor` for larger ones, resetting the patch to zero. Changing the major number requires separate explicit approval and `-AllowMajor` with `-Bump major` or an authorized new major version starting at `x.0.0`.

1. Add Chinese bullets under `## 未发布` at the top of the [project changelog](../CHANGELOG.md).
2. Add real bullets under `### English` and `### 中文` within `## 未发布` in the [Nexus changelog](../release/nexus/CHANGELOG_NEXUS.md). Update the [plain changelog](../release/nexus/CHANGELOG_NEXUS_PLAIN.txt) with exactly two nonempty lines, English then Chinese. No Markdown, BBCode, bullets or quote prefixes.
3. Package the version. The bump replaces both unreleased headings and synchronizes the version source and [Nexus metadata](../release/nexus/NEXUS_METADATA.md). The script checks for regressions, missing entries and mismatches before building. Commit the version source, three logs and metadata together with the changes, excluding build output.

Only an explicit stable-release request authorizes removing `-dev` and setting Latest. A stable release takes **one** bump from the previous stable for the entire cycle. For example, after `1.0.0`, two patch prereleases `1.0.1-dev` and `1.0.2-dev` roll up to `1.0.1`; a larger change makes it `1.1.0`. Retain old prereleases and skip used tags. `-Stable` merges this cycle's notes. If there are extra changes, add unreleased notes and the corresponding `-Bump` too. The two plain lines must cover the entire cycle. The GitHub workflow publishes stable only when a person manually chooses the `stable` input and the protected `release-stable` environment approves it; push-triggered and default `preview` runs cannot publish Latest.

## GitHub Actions

Follow the [project rules](../../AGENTS.md). A stable commit requires `Release-Latest: x.y.z` on its own body line. A major change separately requires `Release-Major: <full version>`. Substitute actual authorized versions. Preview queued versions with `pwsh -File ./scripts/Push-NextRelease.ps1 -Preview`, then push one at a time without `-Preview`. Verify each version before continuing. Never pass `-AllowStable` outside the explicitly approved stable workflow.

The [workflow](../../.github/workflows/release.yml) runs on version-source changes on `master`, or manually for a version commit there. The [publisher](../../scripts/Publish-GitHubRelease.ps1) uses `v<version>`, title `Not Enough Items <version>`, and the matching project changelog section. Product versions retain the suffix; Windows file versions and BepInEx registrations use numbers only. Reruns do not move tags or change release type.

1. Configure a self-hosted x64 Windows runner labeled `nei-release`, with the installed game assemblies, BepInEx, CUCoreLib, PowerShell 7, .NET SDK 8+ and GitHub CLI available to the runner. Hosted runners lack the game files.
2. Set the repository Actions variable `NEI_GAME_ROOT` to the folder containing `CasualtiesUnknown_Data` and `BepInEx`. The workflow publishes with the repository's `GITHUB_TOKEN`. For a local check, `pwsh -File ./scripts/Publish-GitHubRelease.ps1 -PrepareOnly` checks the release inputs. Authorized manual publishing uses `GH_TOKEN`, `GH_REPO` and `-Target <commit SHA>` without `-PrepareOnly`.
3. Check the successful run for the intended SHA, matching tag, public release page and nonempty ZIP and checksum. Verify that a prerelease did not replace Latest, or that an explicitly authorized stable release is Latest.

## Nexus Mods

See the [publishing checklist](../release/nexus/README.md), [page fields](../release/nexus/NEXUS_METADATA.md) and [artwork credits](../release/nexus/NEXUS_ASSET_CREDITS.md). The ZIP contains the publishing copy under `NotEnoughItems/docs/release/nexus/`, not the promotional images or local short summary. Confirm licensing and attribution before uploading.

## Source map

- [Api](../../src/NotEnoughItems/Api) exposes integrations; [Catalog](../../src/NotEnoughItems/Catalog) handles sorting, search and recipe methods.
- [Bookmarks](../../src/NotEnoughItems/Bookmarks) handles groups and chains; [Integrations](../../src/NotEnoughItems/Integrations) connects BepInEx, the game and Together.
- [Input](../../src/NotEnoughItems/Input) handles input policy and native tooltips. [UI](../../src/NotEnoughItems/UI) contains screens, [layout](../../src/NotEnoughItems/UI/Layout) and [styling](../../src/NotEnoughItems/UI/Styling). The namespace remains `NotEnoughItems`. For the native tooltip ordering, `VisualLease` and removal of camera capture, see [historical notes for 1.2.9 through 1.2.4](../CHANGELOG.md#129).

## In-game checks

- Open the inventory and terminal separately. Check both sidebars, search, recipes, uses and clicks outside the panels. Open a carried container, narrow the window and close each host screen. The terminal defaults to `F7`; rebind a conflicting Combined Cheat Mod shortcut if needed.
- On a campfire recipe, check rotating flammable candidates. Hold `Shift`, inspect one candidate and release to resume normal hover. Compare the tree and allocation with and without a preferred material in inventory.
- In a private Together room with cheats off, have host and client make a chain with intermediates, then top up with `Ctrl+Shift+C`. Compare deductions and outputs. With a host without NEI, check fallback to the vanilla menu and unchanged inventory before crafting starts. Test shortage, closing the inventory and disconnecting: no subsequent batch should start, though a submitted batch may finish.
- Test spawning in a separate private session. Check denial before authorization, self-only delivery after `neiadmin add`, revocation with `neiadmin remove` and loss of permission on reconnect. Return to single-player and verify the command is absent.
