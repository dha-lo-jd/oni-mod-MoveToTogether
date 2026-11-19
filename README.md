# MoveToTogether

Oxygen Not Included mod. Vanilla "Move To" on debris assigns at most one duplicant.
This mod lets multiple duplicants work on the same order in parallel, like storage fetching.

- No upper limit on the number of duplicants.
- No settings.
- Requires ONI U60 or later.

## Build

Copy `Local.Build.props.example` to `Local.Build.props`, set your game/mod paths, then build.
The mod is deployed to the local mods folder after each build.

## Changelog

- 1.1.0 — U60 support. Requires game build 763796 (U60) or later. Verified against U60 (build 26770249). Internal refactor, `mod.yaml` no longer duplicates `mod_info.yaml` fields, uses `ScheduleNextGameTick`. In-game harness tests added (Debug only).
- 1.0.0 — Initial release.
