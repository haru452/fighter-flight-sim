# 段階 2（オートパイロット）実装計画

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 計算コアに G を指示する内側の層と方位・高度・速度の外側の層からなるオートパイロットを作り、headless のステップ応答で性能を示し、Unity の別のシーン `AutopilotTest.unity` で飛ばせるようにする。最後に手動のシーンへ簡単な人の体のモデル（G による視野の暗さと気絶）を足す。

**Architecture:** オートパイロットは `Assets/FlightCore/Autopilot/`（純 C#）に置き、`FlightSession` と `ScenarioRunner` の両方から 0.01 s ごとに呼ぶ。出力（舵とスロットル）に SAS が足される。Unity 側は手動とオートパイロットで別の runner と別のシーンにし、機体の設定は 1 つの ScriptableObject で共有する。ステップ応答の指標とグラフは Python（`validation/`）で CSV から作る。

**Tech Stack:** Unity 6（6000.6.11f1）、C# 9、.NET 8、xUnit、NUnit（EditMode）、Python 3.14（`validation/.venv`）、numpy、pandas、matplotlib、pytest

**Spec:** `docs/superpowers/specs/2026-12-04-stage2-autopilot-design.md`（全体の設計は `docs/superpowers/specs/2026-12-02-fighter-flight-sim-design.md` 6.9 節）

## Global Constraints

- `FlightCore` は `UnityEngine` を使わない（asmdef の `noEngineReferences: true`）。計算はすべて `double`
- C# の版は **9** まで（file-scoped namespace、record struct などは使わない）
- 1 ファイル 600 行以内
- 物理モデル（`F16Aero`、`F16Engine`、`EquationsOfMotion`）は変えない。上限は**オートパイロットの仕様**としてオートパイロットの中に置き、コードのコメントと README に書く
- 舵の符号は本の約束: エレベーター + で機首下げ、エルロン + で左ロール、ラダー + で左ヨー
- 上限の最初の値: G の指示 +7G / −2G、迎え角 25°、ロール角の指示 60°、上昇率の指示 ±50 m/s、速度の指示 CAS 150 kt 以上・マッハ 0.6 以下。すべて変えられる
- 速度の目標は TAS。方位はオイラー角 ψ（真北から時計回り）
- オートパイロットのシーンでは SAS は常にオン
- AI の機体とオートパイロットのシーンには人の体のモデルを当てない（AI の機体は無人機として扱う）
- ブランチは `feat/stage2-autopilot`。`main` と `develop` に直接コミットしない
- コミットメッセージは `feat:` / `fix:` / `docs:` / `refactor:` ＋英語の説明

## Review Focus

1. **方位が 359° と 1° をまたぐ指示**: 2° だけ右に回る（358° 左に回らない）。目標との差がちょうど 180° のときも毎回同じ向きに回る → Task 3 の `Heading_error_wraps_the_short_way`
2. **目標の速度がマッハ 0.6 より上、または CAS 150 kt より下**: 目標そのものが上限に削られ、印が立つ → Task 3 の `Speed_target_is_clamped_to_the_limits`
3. **G の指示に機体が付いていけない低速（150 m/s で 7G）**: 迎え角が 25° を大きく超えず（26° 以内）、STALL に入らない → Task 2 の `Alpha_protection_holds_below_limit_on_full_g_command`
4. **再生中に Inspector でゲインや目標を書き換える／Backspace でやり直す**: 積分の値が持ち越されて舵が跳ねない（Reset で積分を 0 に戻す。ゲイン変更は次のステップから効くだけ） → Task 2 の `Reset_clears_integrators`、Task 8 の手動確認
5. **大きく傾いた・背面に近い姿勢での高度の層**: 旋回中の 1/cos(ロール角) の補正が 90° 近くで発散しない（補正は上限 1/cos(60°) = 2 で頭打ち） → Task 3 の `Bank_compensation_is_capped`

---

## ファイル構成

| ファイル | 役割 |
|---|---|
| `Assets/FlightCore/Autopilot/Pid.cs` | 出力制限と積分停止（アンチワインドアップ）つきの PI(D) |
| `Assets/FlightCore/Autopilot/AutopilotLimits.cs` | 上限の値（仕様） |
| `Assets/FlightCore/Autopilot/AutopilotGains.cs` | ゲインの値（調整結果と理由はコメントに残す） |
| `Assets/FlightCore/Autopilot/AutopilotCommand.cs` | 指示（外側: 方位・高度・速度 / 内側: G・ロール角・速度） |
| `Assets/FlightCore/Autopilot/Autopilot.cs` | 層の組み立て、上限、状態（削った印） |
| `Assets/FlightCore/Scenario/*` | シナリオの `autopilot` と `sas`、CSV の目標の列 |
| `scenarios/autopilot/*.json` | ステップ応答のシナリオ |
| `validation/step_response.py`、`validation/tests/test_step_response.py` | 指標・グラフ・目安の確認 |
| `docs/validation/autopilot.md` | 結果 |
| `Assets/FlightSim/AircraftConfig.cs`、`Assets/FlightSim/Config/F16.asset` | 共有する機体の設定 |
| `Assets/FlightSim/FlightRunnerBase.cs` | 両方の runner に共通の部分（セッション・記録・カメラ・配置） |
| `Assets/FlightSim/AutopilotRunner.cs`、`AutopilotInput.cs` | オートパイロットのシーン |
| `Assets/FlightSim/Pilot/GTolerance.cs` | 人の体のモデル（手動のシーンだけ） |
| `headless/FlightCore.UnitTests/Autopilot*Tests.cs`、`AutopilotHarness.cs` | headless のテスト |

---

### Task 1: PI 制御器と上限・ゲインの型

**Files:**
- Create: `Assets/FlightCore/Autopilot/Pid.cs`、`AutopilotLimits.cs`、`AutopilotGains.cs`
- Test: `headless/FlightCore.UnitTests/PidTests.cs`

**Interfaces:**
- Produces:
  - `sealed class Pid { Pid(double kp, double ki, double kd, double outMin, double outMax); double Kp, Ki, Kd { get; set; }; double Update(double error, double dt); double Update(double error, double errorRate, double dt); void Reset(); bool Saturated { get; } }`。`errorRate` を渡す形は微分を状態（角速度など）から取るとき用。ゲインは再生中に変えられる（Review Focus 4）
  - `sealed class AutopilotLimits { double MaxNz = 7, MinNz = -2, MaxAlphaRad = 25°, MaxBankRad = 60°, MaxClimbMps = 50, MinCasMps = 150 kt, MaxMach = 0.6 }`（public フィールド、単位は SI とラジアン）
  - `sealed class AutopilotGains`（各層のゲインの public フィールド。値は Task 2・3 で決める）

- [ ] **Step 1: 失敗するテストを書く**（`PidTests.cs`）
  - `Proportional_only_output_is_kp_times_error`: `new Pid(2, 0, 0, -10, 10).Update(1.5, 0.01) == 3.0`
  - `Output_is_clamped_and_reports_saturation`: `new Pid(100, 0, 0, -1, 1).Update(1, 0.01) == 1.0`、`Saturated == true`
  - `Integrator_stops_while_saturated`: `Pid(0, 10, 0, -1, 1)` に誤差 1 を 10 秒入れたあと、誤差 −0.01 を 1 回入れると出力が 1 未満に下がる（積分が 1 を大きく超えて溜まっていない）
  - `Reset_clears_integrators`: 積分を溜めたあと `Reset()` すると、誤差 0 で出力 0
  - `Gain_change_takes_effect_on_next_update`: `Kp` を 2→4 にすると次の出力が倍になり、それより前の出力は変わらない
- [ ] **Step 2:** `dotnet test headless/FlightCore.Headless.sln --filter PidTests` → コンパイルエラーで失敗
- [ ] **Step 3:** `Pid` と 2 つの型を実装する。アンチワインドアップは「出力が制限に張り付いていて、誤差が同じ向きに押しているときは積分しない」
- [ ] **Step 4:** 同じコマンドで PASS、全体 `dotnet test headless/FlightCore.Headless.sln` も PASS
- [ ] **Step 5:** コミット `feat: add PI controller and autopilot limit types`

---

### Task 2: 内側の層（G・ロール角・横滑り）と迎え角の保護

**Files:**
- Create: `Assets/FlightCore/Autopilot/AutopilotCommand.cs`、`Assets/FlightCore/Autopilot/Autopilot.cs`
- Test: `headless/FlightCore.UnitTests/AutopilotHarness.cs`、`AutopilotInnerTests.cs`

**Interfaces:**
- Consumes: `Pid`、`AutopilotLimits`、`AutopilotGains`（Task 1）、`SimpleSas`、`Simulation`、`FlightOutputs`、`TrimSolver`
- Produces:
  - `enum AutopilotMode { Outer, Inner }`
  - `struct AutopilotCommand { AutopilotMode Mode; double HeadingRad, AltitudeM, TasMps; double Nz, BankRad; static AutopilotCommand Hold(double headingRad, double altitudeM, double tasMps); static AutopilotCommand InnerLoop(double nz, double bankRad, double tasMps); }`
  - `struct AutopilotStatus { bool NzLimited, AlphaLimited, BankLimited, ClimbLimited, SpeedLimited; double NzCommand, BankCommandRad, ClimbCommandMps, TasCommandMps; }`
  - `sealed class Autopilot { Autopilot(AutopilotGains gains, AutopilotLimits limits, ControlInputs trim); AutopilotGains Gains { get; } AutopilotLimits Limits { get; } ControlInputs Update(in AutopilotCommand cmd, in AircraftState s, in FlightOutputs o, double dt); AutopilotStatus Status { get; } void Reset(ControlInputs trim); }`。出力は SAS を足す前の舵とスロットル（SAS は呼ぶ側が足す）
  - テスト用 `AutopilotHarness.Fly(double xcg, Func<double, AutopilotCommand> commandAt, double seconds, Action<Simulation, Autopilot> eachStep)`: 150 m/s・3000 m で釣り合わせ、SAS（既定のゲイン）を下に入れて閉ループで飛ばす

- [ ] **Step 1: 失敗するテストを書く**（`AutopilotInnerTests.cs`、重心 0.30 と 0.35 の両方を `[Theory]` で）
  - `Holds_one_g_level_hands_off_for_180_s`: `InnerLoop(1, 0, 150)` で 180 秒、|nz − 1| < 0.05（最初の 2 秒を除く）、|ロール角| < 1°
  - `Tracks_three_g_step_within_2_s`: 1 秒後に 3G を指示、指示から 2 秒後以降 |nz − 3| < 0.15
  - `Tracks_45_deg_bank`: 45° を指示、5 秒後以降 |φ − 45°| < 2°、|β| < 1°
  - `Alpha_protection_holds_below_limit_on_full_g_command`: 150 m/s で 7G を指示、10 秒間 α ≤ 26°、`Status.AlphaLimited` が立つ、STALL の角度 37° に届かない
  - `Nz_command_is_clamped`: 10G を指示すると `Status.NzCommand == 7`、`NzLimited == true`。−5G で −2
  - `Reset_clears_integrators`（Review Focus 4）: 3G を 5 秒飛ばしてから `Reset(trim)` した直後の出力が trim と一致
- [ ] **Step 2:** `dotnet test ... --filter AutopilotInnerTests` → 失敗
- [ ] **Step 3:** 内側の層を実装する。G → エレベーター は PI（積分が自動トリムになる）、ロール角 → エルロン、横滑り角 → ラダー。迎え角の保護は G の指示を削る形（例: α が上限に近づいたら G の指示の上限を下げる）。ゲインは headless で回しながら決め、`AutopilotGains` に理由をコメントで残す
- [ ] **Step 4:** PASS、全体も PASS
- [ ] **Step 5:** コミット `feat: add autopilot inner loops with g and alpha limits`

---

### Task 3: 外側の層（方位・高度・速度）

**Files:**
- Modify: `Assets/FlightCore/Autopilot/Autopilot.cs`、`AutopilotGains.cs`
- Test: `headless/FlightCore.UnitTests/AutopilotOuterTests.cs`

**Interfaces:**
- Consumes: Task 2 の `Autopilot`、`AutopilotCommand.Hold`、`AutopilotHarness`
- Produces: `AutopilotMode.Outer` の動作。外側の層は G の指示とロール角の指示を作り、内側の層に渡す。`static double Autopilot.HeadingError(double targetRad, double currentRad)`（−π〜π、ちょうど π は +π）

- [ ] **Step 1: 失敗するテストを書く**（重心 0.30 と 0.35）
  - `Holds_heading_altitude_speed_hands_off_for_180_s`: 開始の状態を `Hold` して 180 秒、|Δ高度| < 5 m、|Δ方位| < 0.5°、|ΔTAS| < 1 m/s
  - `Altitude_step_300_m`: 5 秒後に +300 m、60 秒以内に目標の ±15 m に入ってそのまま、行き過ぎ 30 m 以下、G は +7 / −2 の中
  - `Heading_step_30_deg`: 5 秒後に +30°、40 秒以内に ±1.5° に入ってそのまま、行き過ぎ 5° 以下、旋回中の高度の変化 ±30 m 以内
  - `Speed_step_20_kt`: 5 秒後に +20 kt、60 秒以内に ±0.5 m/s、行き過ぎ 5 kt 以下
  - `Heading_error_wraps_the_short_way`（Review Focus 1）: `HeadingError(1°, 359°) == +2°`、`HeadingError(359°, 1°) == −2°`、`HeadingError(180°, 0°) == +180°` かつ `HeadingError(0°, 180°) == +180°`
  - `Speed_target_is_clamped_to_the_limits`（Review Focus 2）: 目標 400 m/s（3000 m でマッハ 1.2）で `Status.TasCommandMps` がマッハ 0.6 相当、50 m/s で CAS 150 kt 相当、どちらも `SpeedLimited`
  - `Bank_compensation_is_capped`（Review Focus 5）: ロール角 85° の状態を与えたとき、高度の層が出す G の指示が有限で、+7 を超えない
- [ ] **Step 2:** 失敗を確かめる
- [ ] **Step 3:** 実装する。高度 → 上昇率（上限 ±50 m/s）→ G の指示、旋回中は G の指示に 1/cos(φ)（上限 2）を掛けた 1G 分を足す。方位の誤差 → ロール角の指示（上限 60°）。速度 → スロットル（PI、trim のスロットルが基準、0〜1）。上の数値の目安で合わなければゲインを直し、目安そのものを変えるときは理由を `AutopilotGains` のコメントと Task 5 の文書に残す
- [ ] **Step 4:** PASS、全体も PASS
- [ ] **Step 5:** コミット `feat: add autopilot heading, altitude and speed loops`

---

### Task 4: シナリオと CSV でオートパイロットを回す

**Files:**
- Modify: `Assets/FlightCore/Scenario/Scenario.cs`、`ScenarioRunner.cs`、`CsvLog.cs`
- Test: `headless/FlightCore.UnitTests/ScenarioTests.cs`（足す）

**Interfaces:**
- Consumes: `Autopilot`、`AutopilotCommand`、`SimpleSas`
- Produces:
  - JSON: トップに `"sas": true|false`（省略時 false）、`"autopilot": [ { "t": 0, "headingDeg": 0, "altitudeM": 3000, "tasMps": 150 }, { "t": 5, "altitudeM": 3300 }, { "t": 1, "nz": 3, "bankDeg": 0 } ]`。省略した項目は前の値のまま。`nz` か `bankDeg` を含む行で内側の指示に、`headingDeg`・`altitudeM` を含む行で外側の指示に切り替わる。`tasMps` はどちらでも使う。最初の行の前は開始の状態を `Hold`。`autopilot` があるときは `inputs` を書けない（両方あれば FormatException）
  - `ScenarioAutopilot` クラス（`T`、`double? HeadingDeg, AltitudeM, TasMps, Nz, BankDeg`）、`Scenario.Sas`、`Scenario.Autopilot`（List、T で整列）
  - CSV: オートパイロットのシナリオだけ、今の列の後ろに `cmd_heading,cmd_altitude,cmd_tas,cmd_nz,cmd_bank,ap_limits` を足す（`ap_limits` は NzLimited=1, AlphaLimited=2, BankLimited=4, ClimbLimited=8, SpeedLimited=16 のビット）。今のシナリオのヘッダーと中身は 1 文字も変えない（JSBSim の比較を壊さない）
  - SAS も舵の列に入る（実際に使った指示）

- [ ] **Step 1: 失敗するテストを書く**
  - `Parses_autopilot_and_sas`: 上の JSON の例が読め、行が T で並ぶ
  - `Rejects_inputs_together_with_autopilot`、`Rejects_unknown_autopilot_key`
  - `Old_scenarios_produce_identical_csv`: `scenarios/elevator_step.json` の CSV が、このタスクの前に保存した `headless/FlightCore.UnitTests/Data/elevator_step_baseline.csv`（Step 0 で今のコードから作って入れる）と一致する
  - `Autopilot_scenario_csv_has_command_columns`: ヘッダーの末尾が `cmd_heading,...,ap_limits`、5 秒の行から `cmd_altitude` が変わる
- [ ] **Step 0:** 変更前に `dotnet run --project headless/FlightCore.Cli -- scenarios/elevator_step.json headless/FlightCore.UnitTests/Data/elevator_step_baseline.csv` で基準の CSV を作る（テストのプロジェクトにコピーされるよう csproj に足す）
- [ ] **Step 2:** 失敗を確かめる
- [ ] **Step 3:** 実装する。`ScenarioRunner` は 1 ステップごとに `Autopilot.Update` → `SimpleSas.Apply`（`sas` が true のとき）→ `Sim.Step`
- [ ] **Step 4:** headless 全体が PASS、`validation/.venv/Scripts/python.exe -m pytest validation/tests` も PASS（JSBSim の比較が壊れていない）
- [ ] **Step 5:** コミット `feat: run autopilot scenarios headless with command columns in csv`

---

### Task 5: ステップ応答の指標・グラフ・文書

**Files:**
- Create: `scenarios/autopilot/{altitude_step,heading_step,speed_step,nz_step,bank_step}_xcg{030,035}.json`（10 個、`sas: true`、5 秒後にステップ、60 秒）
- Create: `validation/step_response.py`、`validation/tests/test_step_response.py`、`docs/validation/autopilot.md`、`docs/validation/img/ap_*.png`

**Interfaces:**
- Consumes: Task 4 の CSV の列
- Produces: `step_response.py metrics <csv> --signal <列> --command <列>` が JSON で `overshoot_pct, overshoot_abs, settling_time_s (±5% of step), rise_time_s (10→90%), max_nz, min_nz, max_alpha_deg, limits_mask` を出す。`plot <out_dir> <png>` で 1 枚に並べたグラフ

- [ ] **Step 1: 失敗するテストを書く**（`test_step_response.py`）
  - 合成した一次遅れ（時定数 2 s）で、行き過ぎ 0、立ち上がり 2·ln 9 ≈ 4.39 s、整定 2·ln 20 ≈ 5.99 s（±0.02 s）
  - 合成した減衰振動（行き過ぎ 20%）で `overshoot_pct` が 20 ±0.5
  - 10 個のシナリオを CLI で回し、設計書 5.7 の目安を満たす: 高度 行き過ぎ 10% 以下・整定 30 s 以内、方位 行き過ぎ 5° 以下・整定 20 s 以内、速度 行き過ぎ 5 kt 以下・整定 30 s 以内、G 1→3 整定 2 s 以内、どれも α ≤ 25°（+1° の余裕）・G は +7 / −2 の中
- [ ] **Step 2:** `validation/.venv/Scripts/python.exe -m pytest validation/tests/test_step_response.py` → 失敗
- [ ] **Step 3:** `step_response.py` を実装し、シナリオを作る。目安を満たさないときはゲインを直す（Task 2・3 のテストも通ったままにする）。どうしても合わない目安は、理由を書いて目安を変える（設計書は目安を「結果を見て決め直す」としている）
- [ ] **Step 4:** PASS。`docs/validation/autopilot.md` に、グラフ、指標の表（重心 0.30 と 0.35）、ゲインと上限の値と理由、上限はオートパイロットの仕様であること、を書く。検証していないことは書かない
- [ ] **Step 5:** コミット `feat: add autopilot step response metrics and validation report`

---

### Task 6: 機体の設定を 1 つのファイルで共有する

**Files:**
- Create: `Assets/FlightSim/AircraftConfig.cs`、`Assets/FlightSim/Config/F16.asset`
- Modify: `Assets/FlightSim/FlightSession.cs`、`FlightSimRunner.cs`、`Assets/FlightSim/Editor/FlightTestSceneBuilder.cs`
- Test: `Assets/FlightCore.Tests/FlightSessionTests.cs`（足す）

**Interfaces:**
- Produces:
  - `[CreateAssetMenu] class AircraftConfig : ScriptableObject { double xcg = 0.30; double startTasMps = 150; double startAltitudeM = 3000; double sasKAlpha, sasKq, sasKp, sasKr（既定は SimpleSas.Default*）; }`（public プロパティで読む）
  - `FlightSession(F16Data data, IAtmosphere atm, double xcg, double tasMps, double altitudeM, double sasKAlpha, double sasKq, double sasKp, double sasKr)`。今のコンストラクターは既定のゲインでこれを呼ぶ
  - `FlightSimRunner` の `xcg`・`startTasMps`・`startAltitudeM` を `[SerializeField] AircraftConfig config` に置き換える。`sasOnAtStart` と舵の効き方は手動のシーン側に残す

- [ ] **Step 1: 失敗するテストを書く**: `Sas_gains_from_constructor_are_used`（kq だけ 0 にしたセッションと既定のセッションで、引き起こしたあとの q の減り方が違う）
- [ ] **Step 2:** Unity の Test Runner（EditMode）で失敗を確かめる（コンパイルエラー）
- [ ] **Step 3:** 実装する。`FlightTestSceneBuilder` は `Config/F16.asset` が無ければ作り、runner に割り当てる
- [ ] **Step 4:** EditMode を全部 PASS。メニュー FlightSim → Build FlightTest Scene でシーンを作り直し、再生して前と同じに飛ぶことを本人が確かめる
- [ ] **Step 5:** コミット `feat: share aircraft settings between scenes with an AircraftConfig asset`

---

### Task 7: 両方の runner に共通の部分を分ける（動きは変えない）

**Files:**
- Create: `Assets/FlightSim/FlightRunnerBase.cs`
- Modify: `Assets/FlightSim/FlightSimRunner.cs`、`DebugOverlay.cs`

**Interfaces:**
- Produces: `abstract class FlightRunnerBase : MonoBehaviour`。持つもの: `config`・`aircraft`・2 つのカメラの参照、`FlightSession Session`、`FlightOutputs Outputs`、記録（`IsRecording`、`RecordedSeconds`、`LastSavedPath`、`ToggleRecording()`）、`CockpitView`、`StartError`、`ResetFlight()`（virtual）、`PlaceAircraft()`。派生が実装するもの: `protected abstract void ApplyControls(double dt)`（毎フレーム、Advance の前）、`public virtual void AppendStatusLines(System.Text.StringBuilder sb)`、`public virtual string KeyHelp { get; }`
- `DebugOverlay` は `FlightRunnerBase` を参照し、手動だけの行（トリム、Stick raw、Devices）は `FlightSimRunner.AppendStatusLines` に移す

- [ ] **Step 1:** EditMode を全部回して PASS を記録する（変更前の基準）
- [ ] **Step 2:** 分ける。シーンの参照が切れないよう、`FlightSimRunner` のシリアライズされたフィールド名は変えない（`FormerlySerializedAs` が要るなら付ける）
- [ ] **Step 3:** EditMode を全部 PASS。`FlightTest.unity` を再生し、表示と操作が変わっていないことを本人が確かめる
- [ ] **Step 4:** コミット `refactor: extract shared flight runner base for manual and autopilot scenes`

---

### Task 8: オートパイロットのシーン

**Files:**
- Create: `Assets/FlightSim/AutopilotRunner.cs`、`Assets/FlightSim/AutopilotInput.cs`
- Modify: `Assets/FlightSim/FlightSession.cs`（オートパイロットを持てるようにする）、`Input/FlightControls.inputactions`（`Autopilot` の map）、`Assets/FlightSim/Editor/FlightTestSceneBuilder.cs`（メニュー FlightSim → Build AutopilotTest Scene）
- Create（生成）: `Assets/Scenes/AutopilotTest.unity`
- Test: `Assets/FlightCore.Tests/FlightSessionTests.cs`、`AutopilotTargetsTests.cs`

**Interfaces:**
- Consumes: `Autopilot`、`AutopilotCommand`、`AutopilotStatus`、`FlightRunnerBase`、`AircraftConfig`
- Produces:
  - `FlightSession.Autopilot`（null なら手動）と `FlightSession.Command`（`AutopilotCommand`）。`StepOnce` は Autopilot があれば `Controls = Autopilot.Update(Command, Sim.State, Sim.Outputs(), Simulation.Dt)`、そのあと SAS。`Reset()` は `Autopilot.Reset(Trim.Controls)` も呼ぶ
  - `sealed class AutopilotTargets { AutopilotTargets(double headingRad, double altitudeM, double tasMps); void StepHeading(int sign); void StepAltitude(int sign); void StepSpeed(int sign); AutopilotCommand ToCommand(); }`（方位 ±30°、高度 ±300 m、速度 ±20 kt。方位は 0〜360° に丸める）。純 C# で `FlightSim` に置く
  - `AutopilotRunner : FlightRunnerBase`: Inspector に目標（方位 deg・高度 m・速度 kt）、`AutopilotGains` と `AutopilotLimits` の値。再生中の Inspector の変更は次のフレームで `Autopilot` に入る。開始時は SAS オン、目標は開始の状態
  - `AutopilotInput`: `Autopilot` の map（`HeadingStep` ←→、`AltitudeStep` ↑↓、`SpeedStep` Shift/Ctrl、`ToggleRecord` R、`SwitchCamera` C、`ResetFlight` Backspace）。押した瞬間だけ true
  - HUD: 左上に `AP  HDG 090 → 120  ALT 3000 → 3300  SPD 292 → 312 kt`、上限で削っているときはその項目を橙色。キーの説明は `KeyHelp`

- [ ] **Step 1: 失敗するテストを書く**
  - `AutopilotTargetsTests`: `StepHeading(+1)` を 12 回で 0° に戻る、`StepHeading(-1)` で 0°→330°、`StepAltitude(+1)` で +300 m、`StepSpeed(+1)` で +20 kt（m/s で 10.28889）
  - `FlightSessionTests.Autopilot_session_holds_level_flight_for_60_s`: 重心 0.30、オートパイロットありのセッションで `Advance(0.1)` を 600 回、|Δ高度| < 5 m
  - `FlightSessionTests.Reset_also_resets_the_autopilot`
- [ ] **Step 2:** EditMode で失敗を確かめる
- [ ] **Step 3:** 実装する。シーンはメニューから作る（手動のシーンと同じ地面・カメラ・HUD・機体）
- [ ] **Step 4:** EditMode を全部 PASS。本人が `AutopilotTest.unity` を再生して確かめる: 手を離して水平を保つ、←→↑↓ と Shift/Ctrl で目標が変わり追いかける、Inspector の目標とゲインを再生中に変えるとすぐ効く、Backspace で舵が跳ねない（Review Focus 4）
- [ ] **Step 5:** コミット `feat: add AutopilotTest scene with keyboard and inspector targets`

---

### Task 9: 人の体のモデル（手動のシーンだけ）

**Files:**
- Create: `Assets/FlightSim/Pilot/GTolerance.cs`、`Assets/FlightCore.Tests/GToleranceTests.cs`
- Modify: `FlightSimRunner.cs`（気絶中は操縦桿を中立にする。トリムとスロットルはそのまま）、`DebugOverlay.cs`（画面を暗くする）

**Interfaces:**
- Produces: `sealed class GTolerance { GTolerance(double toleranceG); void Update(double nz, double dt); double Dimming { get; }（0 = 普通、1 = 真っ暗） GStage Stage { get; } void Reset(); }`、`enum GStage { Normal, GreyOut, BlackOut, GLoc }`。純 C#、`FlightSim` に置く（計算コアには入れない）。Inspector の `toleranceG` の既定は 9（耐 G スーツと呼吸法あり）

- [ ] **Step 1: 失敗するテストを書く**（数値の出典と、本物の人の再現ではないことをクラスのコメントに書く）
  - `One_g_stays_normal`: 1G を 10 分、`Normal`、`Dimming == 0`
  - `Eight_g_for_60_s_does_not_black_out`: `Stage` が `BlackOut` にならない
  - `Ten_g_sustained_greys_out_then_loses_consciousness`: 10G を保つと 5 秒以内に `GreyOut`、15 秒以内に `GLoc`
  - `Faster_onset_dims_sooner`: 1→10G を 0.5 秒で上げたときのほうが 5 秒で上げたときより早く `GreyOut`
  - `Gloc_lasts_at_least_12_s_then_recovers`: 気絶したあと 1G に戻しても 12 秒は `GLoc`、60 秒以内に `Normal`
  - `Reset_returns_to_normal`
- [ ] **Step 2:** EditMode で失敗を確かめる
- [ ] **Step 3:** 実装する（「G の疲れ」の数 1 つ。耐えられる G を超えると増え、下がると戻る。増え方は G の上がる速さでも大きくなる）
- [ ] **Step 4:** EditMode を全部 PASS。本人が手動のシーンで大きく引いて、画面が暗くなり、気絶すると操縦が効かなくなり、回復することを確かめる
- [ ] **Step 5:** コミット `feat: add simple g tolerance model with grey-out and g-loc to the manual scene`

---

### Task 10: 段階 2 のまとめと仕上げ

**Files:**
- Modify: `README.md`（段階 2 の節）、`docs/notes/next-steps.md`、`docs/notes/flight-test-manual.md`（オートパイロットのシーンと人の体のモデル）

- [ ] **Step 1:** README に段階 2 の節: 何を作ったか（2 層のオートパイロット、別のシーン、人の体のモデル）、どう確かめたか（`docs/validation/autopilot.md` の数字だけ）、上限はオートパイロットの仕様で物理モデルには入れていないこと、AI の機体は無人機として扱い人の体のモデルを当てないこと
- [ ] **Step 2:** headless・pytest・EditMode を全部回し、数を next-steps.md に書く
- [ ] **Step 3:** コミット `docs: add stage 2 autopilot summary to README`
- [ ] **Step 4:** superpowers:finishing-a-development-branch で `develop` にマージする（`main` にはマージしない）
