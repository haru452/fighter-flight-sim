# フレアの見分け（遅くなるものを無視）とばらつき 実装計画

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** フレアが効きすぎる問題を直す。シーカーが急に遅くなる源を無視し、フレアに 1 発ごとのばらつきを入れて、設計書の目標の外れの割合（表）に近づける。

**Architecture:** `IrSource` と `Flare` に識別番号とばらつきの倍率を足す。`FlareDispenser` はシード付き乱数でばらつきを決める。`Missile` のシーカーは追っている点の速さを覚え、それより遅い源を一定時間で数えなくする。`EvasionDrill` の統計で調整する。

**Tech Stack:** C# 9、.NET 8、xUnit、NUnit、Python（pytest）

**Spec:** `docs/superpowers/specs/2026-12-04-flares-seeker-noise-design.md` の「追加（2026-12-04 の 2 回目）」

## Global Constraints
- 前の計画（`2026-12-04-flares-seeker-noise.md`）の Global Constraints はそのまま
- 目標の外れの割合（200 シード、当たる 1.5 秒前に 4G で急旋回）: 後ろ 1 秒前 約 5 割・正面 1 秒前 約 7〜8 割、2〜3 秒前 後ろ 2 割くらい・正面 4 割くらい、4 秒以上前 後ろ 1 割以下・正面 2 割以下、急旋回だけ ほぼ 0
- 機体（`IsTarget` の源）は、遅くならないので無視されない（特別扱いはしない）

## Review Focus
1. フレアに引っ張られて追う点の速さの記憶が遅くなっても、機体が無視されない → Task 1 の `Target_is_never_rejected_while_decoyed`
2. 同じシードなら同じばらつき・同じ結果 → Task 1 の `Same_seed_same_flares`、Task 2 の `Same_seed_same_outcome_with_flares`
3. Backspace（Reset）のあと、無視した源の記録が残って次のフレアに効かない、ということがない（ミサイルは作り直されるので残らないが、識別番号が Reset で 0 に戻ること） → Task 1 の `Reset_refills_and_clears`
4. ばらつきで明るさや燃える時間が 0 以下・NaN にならない → Task 1 の `Variation_stays_in_bounds`

---

### Task 1: ばらつきと、遅くなる源を無視するシーカー
**Files:** Modify `Assets/FlightCore/Combat/{IrConfig,Infrared,FlareDispenser,Missile,MissileConfig}.cs`、Test `headless/FlightCore.UnitTests/{FlareTests,SeekerTests}.cs`

**Interfaces:**
- `IrSource` に `int Id`（0 は id なし＝無視の記録をしない）。`Flare` に `int Id`（撒く装置の通し番号、1 から）、`double IntensityScale`、`double BurnScale`
- `IrConfig` に `FlareIntensitySd = 0.15`（0.5〜1.5 に切る）、`FlareBurnSd = 0.10`（0.7〜1.3 に切る）、`FlareEjectSd = 0.30`（0〜2 に切る）、`FlareEjectDirSdRad = 0.2`
- `FlareDispenser(IrConfig c, ulong seed = 1)`。`Infrared.FlareIntensity(IrConfig c, in Flare f)`（時間の区切りを `BurnScale` 倍、明るさを `IntensityScale` 倍）。燃え尽きの判定も `BurnScale` 倍
- `MissileConfig` に `SeekerSpeedTauS = 0.3`、`SeekerRejectDeltaMps = 40`、`SeekerRejectDelayS = 0.15`。`Missile` は視野の中の `Id != 0` の源について「覚えている速さ − 源の速さ > ΔV」が続いた時間を数え、Delay を越えたら以後数えない
- [ ] Step 1: 失敗するテスト: `Flares_vary_in_brightness_and_burn`（同じ組の 2 発の倍率が違う）、`Same_seed_same_flares`、`Variation_stays_in_bounds`（1000 発で倍率が範囲内）、`Slow_source_is_rejected_after_the_delay`（遅い源は Delay の前は重心に入り、後は入らない）、`Target_is_never_rejected_while_decoyed`、既存の `FlareTests` はばらつき 0 の設定で値をそのまま
- [ ] Step 2: 失敗を確かめる → Step 3: 実装 → Step 4: `dotnet test headless/FlightCore.Headless.sln` 全部 PASS → Step 5: コミット `feat: add flare variation and seeker rejection of slowing sources`

### Task 2: 目標の割合に調整する
**Files:** Modify `Assets/FlightCore/Combat/EvasionDrill.cs`（撒く装置のシード = ミサイルのシード）、`IrConfig.cs`・`MissileConfig.cs` の値、Test `headless/FlightCore.UnitTests/EvasionTests.cs`
- [ ] Step 1: テストを表に書き換える（200 シード）: 後ろ 1 秒前 0.3〜0.7、正面 1 秒前 ≥ 0.6、後ろ 2.5 秒前 ≤ 0.4、正面 2.5 秒前 ≤ 0.6、後ろ 5 秒前 ≤ 0.1、正面 5 秒前 ≤ 0.2、急旋回だけ ≤ 0.1、正面 ≥ 後ろ（1 秒前）、同じシードで同じ結果
- [ ] Step 2: 測る → Step 3: Delay・ΔV・ばらつきを調整（範囲: Delay 0.05〜0.4 s、ΔV 20〜80 m/s、明るさ 1.5〜3 倍）。届かなければ止めて本人に相談 → Step 4: 全部 PASS → Step 5: コミット `feat: tune flare rejection toward the target miss rates`

### Task 3: シーンとグラフと文書
**Files:** `Assets/FlightSim/WeaponsRange.cs`（撒く装置のシード、`IrSource.Id`）、`WeaponsRangeView.cs`（`FlareIntensity(c, f)`）、`headless/FlightCore.Cli/WeaponsReport.cs`、`validation/tests/test_weapons_report.py`、`docs/validation/weapons.md`、`docs/notes/flight-test-manual.md`、`README.md`、`docs/notes/next-steps.md`
- [ ] Step 1: Unity のテストを直す（`Flares_can_decoy_a_missile` は 20 シードで 1 回以上、のまま）。pytest の `late["miss_rear"] > break_only + 0.3` を表に合わせる（1 秒前で 0.3 以上）
- [ ] Step 2: 実装 → Step 3: scratch の NUnit・Unity の DLL でコンパイル・pytest・headless 全部 PASS → Step 4: グラフと文書（新しい割合、A と B の説明、ばらつきはゲームの値であること） → Step 5: コミット `feat: update flare scene, report and docs for rejection and variation`
