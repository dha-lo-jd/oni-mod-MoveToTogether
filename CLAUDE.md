# CLAUDE.md

Oxygen Not Included の Mod。バニラの Move To（デブリ移動）を複数の複製人間で並行して行えるようにする。共通規約は HQ の `CLAUDE.md` / `CONVENTIONS.md`。

- 構成: `MoveChoreRegistry`（チョアの登録と再構築）、`MovePickupablePatches`（Harmony パッチ）、`ClearReservationsPatcher`（状態機械のラムダ内の `ClearReservations` 呼び出しを探してスキップ。バニラの内部構造に依存するので、ゲームの版が変わったら最初に疑う）。
- 実機検証: `python GravitasTestHarness/Gravitas.TestProbe/probe.py run --project MoveToTogether --tests '{"tags":["movetotogether"]}'`（`HarnessTests.cs`。パッチの適用確認のみで、複数人の運搬そのものは未自動化）。
- Workshop には未公開（`Workshop/` なし）。
