# MoveToTogether

Oxygen Not Included mod. Vanilla "Move To" on debris assigns at most one duplicant.
This mod lets multiple duplicants work on the same order in parallel, like storage fetching.

- No upper limit on the number of duplicants.
- No settings.
- Works on ONI U59 and U60 (a U59 build is bundled in `archived_versions/U59/` and picked automatically by the game).

## Build

Copy `Local.Build.props.example` to `Local.Build.props`, set your game/mod paths, then build.
The mod is deployed to the local mods folder after each build.

## Changelog

- 1.1.2 — Fixed an error when a move order was cancelled or completed. Fixed severe lag and inflated priority ranks in the Errands tab: a destination now keeps only one unassigned errand instead of one per item.
- 1.1.1 — Works on both U59 and U60: a U59 build (744825) is bundled in `archived_versions/U59/` and picked automatically. No change in behavior.
- 1.1.0 — U60 support. U60 build (763796+) at the root plus a bundled U59 build (744825) in `archived_versions/U59/`. Verified against U60 (build 26770249). Internal refactor, `mod.yaml` no longer duplicates `mod_info.yaml` fields, uses `ScheduleNextGameTick`. In-game harness tests added (Debug only).
- 1.0.0 — Initial release.
