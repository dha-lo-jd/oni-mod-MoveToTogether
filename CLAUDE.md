# CLAUDE.md

Oxygen Not Included の Mod。バニラの Move To（デブリ移動）を複数の複製人間で並行して行えるようにする。共通規約は HQ の `CLAUDE.md` / `CONVENTIONS.md`。

- チョアは「作業中のもの + 担当者のいない予備 1 個」（荷物と生き物で別々に 1 個）。荷物の数だけ作らない（用事タブが毎フレーム全件を描き直す）。`CancellableMove.fetchChore` は null に戻さない（ゲームの `OnCancel` が取り消し直後に参照する）。
- 構成: `MoveChoreRegistry`（チョアの登録と再構築）、`MovePickupablePatches`（Harmony パッチ）、`ClearReservationsPatcher`（状態機械のラムダ内の `ClearReservations` 呼び出しを探してスキップ。バニラの内部構造に依存するので、ゲームの版が変わったら最初に疑う）。
- 実機検証: `python GravitasTestHarness/Gravitas.TestProbe/probe.py run --project MoveToTogether --tests '{"tags":["movetotogether"]}'`（`HarnessTests.cs`。パッチの適用、取り消し、1 個と多数の運搬、大きな山、届かない荷物、運搬中の取り消し）。移動指示は実際の操作と同じく 1 フレームに 1 件ずつ出すこと（同じフレームだと移動先が指示ごとに分かれる）。
- Workshop に公開済み（ID 3826901295）。素材は `Workshop/`。
- `archived_versions/U59/` の DLL は、現行コードの `ScheduleNextGameTick` を `ScheduleNextFrame` に置き換えただけで U59 のゲーム DLL に対してビルドしたもの（1.1.2 で再ビルド。`u59` ブランチは更新していない）。テストは `OnClickCancel` のような U59 に無い API を使わないこと。
