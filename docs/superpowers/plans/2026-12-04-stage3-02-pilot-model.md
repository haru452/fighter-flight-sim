# 段階 3-2: 機体の部品と人の体のモデルを計算コアへ 実装計画

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 1 機の部品（`FlightSession`）と G のモデル（`GTolerance`）を headless で使える計算コアに移し、G のモデルを 9G・A-LOC・見える範囲つきに作り直し、試合用のオートパイロットの上限（9G・ロール角 85°）を用意する。

**Architecture:** Unity に頼っていない 3 つのファイル（`FlightSession`、`CsvRecorder`、`GTolerance`）を `Assets/FlightCore/` に移す（`git mv` で `.meta` も一緒に）。G のモデルは設定（`GToleranceConfig`）とシードを受け取り、段階・暗さ・操縦できるか・見える角度を出す。手動のシーンは新しいモデルをそのまま使う。

**Tech Stack:** C# 9、.NET 8、xUnit（headless）、NUnit（Unity EditMode）

**Spec:** `docs/superpowers/specs/2026-12-04-stage3-combat-design.md` の 6.1・6.2・6.3（AI の G の上限）

## Global Constraints
- `FlightCore` は `UnityEngine` を使わない、double、C# 9 まで、1 ファイル 600 行以内、NED / FRD・SI・ラジアン。
- 移すだけの Task 1 では、動きを変えない（headless の 202 個と pytest が今までどおり通る）。
- G の目安（本人の了承）: 7G 以下を続けても暗くならない。9G を続けると約 10 秒でグレーアウト、約 20 秒で A-LOC、約 25 秒で気絶。10G では約 4 秒でグレーアウト。急に G を上げると早く溜まる。A-LOC は 1〜3 秒（シードで決まる）。気絶は 15 秒。
- 見える角度: 通常は 180°（全部）、グレーアウトで 180° から 20° まで狭くなり、ブラックアウト・A-LOC・気絶は 0（何も見えない）。
- ブランチは `refactor/core-session`（Task 1）、`feat/pilot-g-model`（Task 2・3）。それぞれ `develop` から切り、終わったら `develop` にマージする。
- Unity の EditMode のテストはこの環境で回せない。Unity 側のコンパイルは `dotnet build FlightSim.csproj` で確かめ、EditMode の Run All は本人に頼む。

## Review Focus
1. 9G を続けたまま A-LOC が終わったとき、すぐ次の A-LOC が始まって操縦できない状態が続く → 疲れがブラックアウトの値より下がるまで、次の A-LOC は起きない（Task 2 の `Aloc_does_not_retrigger_until_strain_falls_below_black_out`）。
2. 1 ステップで疲れが複数の段階を飛び越える（大きな dt）→ いちばん重い段階になる（Task 2 の `A_big_step_goes_straight_to_gloc`）。
3. 相手との相対位置が 0（同じ位置）で見える角度の計算が NaN になる → 見えている扱いにする（Task 2 の `Sees_handles_zero_offset`）。
4. Backspace（Reset）のあと A-LOC の長さが前の試合の続きの乱数になる → Reset でシードからやり直し、同じシードなら同じ長さ（Task 2 の `Reset_restarts_the_random_sequence`）。
5. 9G の指示で、迎え角の上限 25° を越える・9G を大きく越える → 上限が効く（Task 3 の `Combat_limits_reach_9g_low_and_fast` と `Combat_limits_stop_at_alpha_25_higher_up`）。
6. 迎え角の保護を作り直したことで、段階 2 の引き起こし（重心 0.35）で迎え角が行き過ぎる → 段階 2 のテスト `Alpha_protection_holds_below_limit_on_full_g_command` がそのまま通る。

---

### Task 1: FlightSession と CsvRecorder を計算コアへ移す（動きは変えない）
**Files:**
- Move: `Assets/FlightSim/FlightSession.cs`(+`.meta`) → `Assets/FlightCore/Session/FlightSession.cs`、名前空間 `FlightCore.Session`
- Move: `Assets/FlightSim/CsvRecorder.cs`(+`.meta`) → `Assets/FlightCore/Scenario/CsvRecorder.cs`、名前空間 `FlightCore.Scenarios`
- Modify: `using` を足す: `Assets/FlightSim/{AutopilotRunner,DebugOverlay,FlightRunnerBase,FlightSimRunner,WeaponsRange}.cs`、`Assets/FlightCore.Tests/{FlightSessionTests,UnityHeadlessAgreementTests,WeaponsRangeTests}.cs`、そのほか `grep -rln "FlightSession\|CsvRecorder" Assets` で出るもの
- Create: `headless/FlightCore.UnitTests/FlightSessionTests.cs`

**Interfaces:**
- Produces: `FlightCore.Session.FlightSession`（公開の型・メソッドは今と同じ）、`FlightCore.Scenarios.CsvRecorder`（同じ）

- [ ] **Step 1: headless のテストを書く**（`F16Data` は `TableTests` と同じ読み方。共通の読み込みを `headless/FlightCore.UnitTests/TestData.cs` の `TestData.F16()` にまとめてよい）
```csharp
[Fact] public void Starts_trimmed_at_150_mps_and_3000_m()   // Tas 150 ± 1e-6、AltitudeM 3000 ± 1e-6、StepCount 0
[Fact] public void Advance_accumulates_frame_time_into_fixed_steps() // Advance(0.025) → 2 歩、続けて Advance(0.005) → 1 歩、StepCount 3
[Fact] public void Advance_runs_at_most_ten_steps_per_frame_and_drops_the_backlog() // Advance(1.0) → 10、続けて Advance(0.0) → 0
```
- [ ] **Step 2: 失敗を確かめる** Run: `dotnet test headless/FlightCore.Headless.sln --filter FlightSessionTests` Expected: コンパイルエラー（`FlightCore.Session` がない）
- [ ] **Step 3: `git mv` で 4 つのファイル（`.cs` と `.meta`）を移し、名前空間と `using` を直す**
- [ ] **Step 4: 確かめる**
Run: `dotnet test headless/FlightCore.Headless.sln` Expected: 205 個すべて PASS
Run: `dotnet build FlightSim.csproj -o "$TMP/ub2"` Expected: `0 エラー`（Unity の csproj が古くて新しい場所のファイルを含まないときは、本人に Unity を開いてもらってから）
Run: `validation/.venv/Scripts/python.exe -m pytest validation/tests -q` Expected: 48 passed
- [ ] **Step 5: コミット** `refactor: move flight session and CSV recorder into the core`。本人に Unity を開いてもらい、`Assets/FlightCore/Session.meta` ができたら一緒にコミットして、EditMode の Run All を頼む。通ったら `develop` にマージ。

### Task 2: G のモデルを計算コアへ移し、9G の目安・A-LOC・見える角度を足す
**Files:**
- Move: `Assets/FlightSim/Pilot/GTolerance.cs`(+`.meta`) → `Assets/FlightCore/Pilot/GTolerance.cs`、名前空間 `FlightCore.Pilot`
- Create: `Assets/FlightCore/Pilot/GToleranceConfig.cs`
- Delete: `Assets/FlightCore.Tests/GToleranceTests.cs`(+`.meta`)（headless に移す）
- Create: `headless/FlightCore.UnitTests/GToleranceTests.cs`
- Modify: `Assets/FlightSim/FlightSimRunner.cs`（`gToleranceG` の欄をやめる、`ControlLost` で操縦桿を中立に）、`docs/notes/flight-test-manual.md` の「人の体のモデル」

**Interfaces:**
- Produces:
  - `enum GStage { Normal, GreyOut, BlackOut, ALoc, GLoc }`（この順。`>=` で重さを比べる）
  - `sealed class GToleranceConfig`: `StrainStartG = 25.0 / 3.0`（約 8.33）、`StrainPerGSecond = 0.15`、`OnsetStrainPerG = 0.2`、`OnsetFreeGPerSecond = 1.0`、`OnsetMaxGPerSecond = 6.0`、`OnsetBandG = 2.0`（StrainStartG − 2 G より上で急な上げが効く）、`RecoveryPerSecond = 0.5`、`GreyOutStrain = 1.0`、`BlackOutStrain = 1.8`、`AlocStrain = 2.0`、`GlocStrain = 2.5`、`AlocMinS = 1.0`、`AlocMaxS = 3.0`、`GlocSeconds = 15.0`、`MinVisionHalfAngleRad = 20° in rad`
  - `sealed class GTolerance`: `GTolerance(GToleranceConfig config = null, ulong seed = 1)`、`GStage Stage`、`double Strain`、`double Dimming`（気絶 1.0、A-LOC 0.95、それ以外は `min(0.95, Strain / GlocStrain)`）、`bool ControlLost`（A-LOC か気絶）、`double VisionHalfAngleRad`（通常 π、グレーアウトで π から MinVision まで Strain に比例して狭く、それより重いと 0）、`bool Sees(Vec3 noseNed, Vec3 relativeNed)`、`void Update(double nz, double dt)`、`void Reset()`
- 数値の理由（コメントに書く）: 9G で 0.15 × (9 − 8.33) = 0.1 /s → 10 秒で 1.0、18 秒で 1.8、20 秒で 2.0、25 秒で 2.5。10G で 0.25 /s → 4 秒でグレーアウト。

- [ ] **Step 1: 失敗するテストを書く**（今の Unity のテストの `Hold`・`RampThenHold` の考え方をそのまま使う）
```csharp
One_g_stays_normal                       // 600 s で GreyOut にならない、Dimming 0、ControlLost false
Seven_g_never_greys_out                  // 7G を 600 s
Nine_g_follows_the_agreed_timeline       // GreyOut 9.5〜10.5 s、ALoc 19.5〜20.5 s、GLoc 24.5〜25.5 s
Ten_g_greys_out_in_about_4_s             // 3.5〜4.5 s
Faster_onset_dims_sooner                 // 10G へ 0.5 s で上げる方が 5 s で上げるより早く GreyOut
Aloc_takes_control_for_1_to_3_s          // 9G で ALoc に入った時刻から、ControlLost が 1.0〜3.0 s 続き、そのあと（まだ 9G なら）BlackOut で ControlLost false
Aloc_does_not_retrigger_until_strain_falls_below_black_out // ALoc が明けたあと StrainStartG ちょうどで 10 s 保つ（疲れは増えも減りもせず 2.0 以上のまま）→ 次の ALoc は起きず、Stage は BlackOut、ControlLost false。1G に下げて疲れが 1.8 未満に戻ってから再び 9G → また ALoc
Same_seed_same_aloc_duration             // シード 7 の 2 つで同じ長さ、シード 1〜20 で長さが全部同じではない
Reset_restarts_the_random_sequence       // 1 回目の ALoc の長さ = Reset 後の 1 回目の ALoc の長さ
Gloc_lasts_15_s_then_recovers            // GLoc に入って 1G に戻し、14.9 s ではまだ GLoc、60 s 後に Normal・Dimming 0
A_big_step_goes_straight_to_gloc         // Update(15.0, 2.0) 1 回で Stage == GLoc
Vision_narrows_in_grey_out_and_is_lost_in_black_out // 通常で真後ろ（-nose）が Sees true、GreyOut の深いところで 90° 横が false・真正面が true、BlackOut 以上で真正面も false
Sees_handles_zero_offset                 // 相対位置 0 で通常なら true（NaN にならない）
Reset_returns_to_normal                  // 疲れ 0、Normal、Dimming 0、ControlLost false
```
- [ ] **Step 2: 失敗を確かめる** Run: `dotnet test headless/FlightCore.Headless.sln --filter GToleranceTests` Expected: コンパイルエラー
- [ ] **Step 3: 実装**: `git mv` で移し、設定とシードを受け取る形にする。A-LOC は「疲れが AlocStrain を下から越えた瞬間」に始まり、長さは `SeededRandom` で AlocMin〜AlocMax の一様。A-LOC 中も疲れは増減し、GlocStrain に届けば気絶が優先。A-LOC が明けたら疲れで段階を決め直す。次の A-LOC は、疲れが BlackOutStrain 未満に戻るまで起きない。気絶から明けるときは今と同じく、疲れを BlackOutStrain のすぐ上に置く。
- [ ] **Step 4: 手動のシーンを直す**: `FlightSimRunner` は `new GTolerance(new GToleranceConfig(), (ulong)weaponsSeed)`、`awake = !_gTolerance.ControlLost`。`gToleranceG` の欄と Tooltip を消す。左上の「Pilot: ALoc」が出る。`flight-test-manual.md` の表に A-LOC の行を足し、目安を新しい値に直す（Inspector の G Tolerance G の説明を消す）。
- [ ] **Step 5: 確かめる** Run: `dotnet test headless/FlightCore.Headless.sln` Expected: すべて PASS。Run: `dotnet build FlightSim.csproj -o "$TMP/ub2"` Expected: `0 エラー`
- [ ] **Step 6: コミット** `feat: move the pilot G model into the core with A-LOC and vision limits`

### Task 3: 試合用のオートパイロットの上限
> **2026-12-05 に変えた（本人と相談）:** 最初の形（マッハ 0.6 のまま、1000 m・200 m/s で 9G）では 7.2G しか出なかった。迎え角の保護が定常旋回の機首の回りを先読みしていて、迎え角 20° で止まっていたため（速いときは振動もした）。直しても、マッハ 0.6 以下では迎え角 25° で約 8.3G が限界だった。そのため、試合ではマッハの上限を 0.8 にし（表はそのまま使う近似）、迎え角の保護を作り直した。下の内容は変えたあとのもの。

**Files:** Modify `Assets/FlightCore/Autopilot/AutopilotLimits.cs`、`Assets/FlightCore/Autopilot/Autopilot.cs`、`Assets/FlightCore/Autopilot/AutopilotGains.cs`、`Assets/Scenes/AutopilotTest.unity`（ゲインの欄）、`docs/validation/autopilot.md`、Test `headless/FlightCore.UnitTests/AutopilotCombatLimitsTests.cs`

**Interfaces:**
- Produces: `public static AutopilotLimits AutopilotLimits.Combat()`: 既定値と同じで、`MaxNz = 9.0`、`MaxBankRad = 85° in rad`、`MaxMach = 0.8` だけ違う。
- 迎え角の保護: 許す G = 今の G + `AlphaLimitGPerRad`（40）×（上限の迎え角 − 先読みした迎え角）。先読みした迎え角 = 迎え角 + `AlphaLeadS`（0.5 s）×（ピッチ角速度 − 定常旋回の角速度 g(nz − cosθ cosφ)/V）+ `AlphaSteadyLeadS`（0.05 s）× 定常旋回の角速度。`ZeroLiftAlphaRad` はやめる。

- [ ] **Step 1: 失敗するテストを書く**（`FlightSession` に `Autopilot = new Autopilot(new AutopilotGains(), AutopilotLimits.Combat(), s.TrimControls)` を付け、`Command = AutopilotCommand.InnerLoop(9.0, 85° in rad, 速さ)` で 5 秒飛ばす）
```csharp
Combat_limits_reach_9g_low_and_fast       // 高度 1000 m・250 m/s（マッハ 0.74）で始め、2 s 以内に LoadFactorG ≥ 8.7、全体で ≤ 9.3、NaN なし
Combat_limits_stop_at_alpha_25_higher_up  // 高度 3000 m・190 m/s で始め、迎え角が 25.5° を越えない、23.5° までは届く、Status.AlphaLimited が一度は true
Default_limits_are_unchanged              // new AutopilotLimits().MaxNz == 7.0、MaxBankRad == 60°、MaxMach == 0.6
Combat_limits_allow_mach_0_8              // Combat().MaxMach == 0.8、MaxAlphaRad == 25°
// G は SAS を足したあとの操縦（実際にかかっている値）で測る
```
- [ ] **Step 2: 失敗を確かめる** → **Step 3: 実装** → **Step 4: `dotnet test headless/FlightCore.Headless.sln` すべて PASS**（1000 m・200 m/s で 9G に届かないときは、届いた G を記録して止め、本人と相談する）
- [ ] **Step 5: コミット** `feat: add combat autopilot limits for 9 G turns`。本人に Unity で再生してもらい（手動のシーンで 9G 前後を続けて、グレーアウト → A-LOC で操縦が 1〜3 秒効かない → 気絶）、EditMode の Run All を頼む。よければ `develop` にマージ。
