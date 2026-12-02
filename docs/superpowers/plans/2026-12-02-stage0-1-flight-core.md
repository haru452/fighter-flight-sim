# 準備＋段階 1（F-16 の 6 自由度飛行モデルと検証）実装計画

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Unity に依存しない C# の計算コアで F-16 を 6 自由度で飛ばし、教科書（Stevens & Lewis）と JSBSim で数値的に正しさを示し、Unity で手動操縦・デバッグ表示・CSV 記録ができるようにする。

**Architecture:** 計算コア `FlightCore`（純 C#、double、自前のベクトル型）を Unity の asmdef（`noEngineReferences: true`）に置き、同じソースを .NET 8 の headless プロジェクトからも読み込む。テストと CI は headless 側の `dotnet test`。JSBSim との比較は Python で、headless が出した CSV と並べる。Unity 側は表示・入力・記録だけを担当する。

**Tech Stack:** Unity 6（6000.6.11f1。ML-Agents 4.1.0 の対象は 6000.0 以上。Task 1 Step 6 で動作を確かめる）、C# 9、.NET 8 SDK、xUnit、Python 3.11、`jsbsim`（pip）、numpy、pandas、matplotlib、pytest、GitHub Actions

**Spec:** `docs/superpowers/specs/2026-12-02-fighter-flight-sim-design.md`（特に 5 章、6.1〜6.8、6.14）

**実行方法（本人の決定）:** superpowers:subagent-driven-development で進める。

**この計画の範囲:** 設計書の「準備（2026-12〜2027-01）」と「段階 1（2027-01〜03）」だけ。段階 2（オートパイロット）以降の計画は、段階 1 が終わったときに別に書く。

## Global Constraints

- `FlightCore` は `UnityEngine` を使わない（asmdef の `noEngineReferences: true`）。計算はすべて `double`
- C# の版は **9** まで（Unity 6 の制約）。headless の csproj に `<LangVersion>9.0</LangVersion>` を書き、file-scoped namespace やレコード構造体など C# 10 以降の書き方を使わない
- 座標: 地球は NED、機体は FRD、SI 単位、角度はラジアン。Unity との変換は `CoordinateBridge` の 1 か所だけ
- 空力の表は Stevens & Lewis『Aircraft Control and Simulation』の F-16 モデル（迎え角 −10〜45°、横滑り角 ±30°）。表はコードに書かず CSV にする
- 表の範囲の外は端の値を使い、「データ範囲外」の印を立てる（例外は投げない）
- RK4、固定 dt = 0.01 s、四元数は毎ステップ正規化
- JSBSim との比較はマッハ 0.6 以下。合格ラインの目安は「各変数の RMS 誤差が変化幅の 1% 以下」で、Task 11 の結果を見て確定し理由を残す
- 隠した補正（G リミッター、自動で水平に戻すなど）を物理モデルに入れない
- 1 ファイル 600 行以内
- コミットメッセージは `feat:` / `fix:` / `docs:` / `refactor:` ＋英語の説明

## Review Focus

1. **迎え角・横滑り角が表の範囲を超えたとき**（失速、背面）: 例外や NaN にならず、端の値で計算が続き、印が立つこと → Task 4 と Task 5 にテストを足す
2. **速度がほぼ 0 のとき**（ズームで上昇して止まる・初期化の間違い）: 迎え角の計算（atan2）や動圧で NaN にならないこと → Task 6 にテストを足す
3. **長時間の飛行での四元数のずれ**: 1 時間ぶん回しても四元数の長さが 1 から 1e-9 以上ずれないこと → Task 7 にテストを足す
4. **単位の取り違え**（ft と m、度とラジアン、slug と kg）: 表の読み込みで SI に直したあと、教科書の例と一致すること → Task 4〜7 の教科書照合テストで押さえる。照合はすべて教科書の単位に戻して比べる
5. **高度 20 km より上、または地面より下**: 大気モデルが範囲外で NaN を返さず端の値を使い、印が立つこと → Task 3 にテストを足す

---

## ファイル構成

```
ml-aircraft/                                ← git リポジトリ＝Unity プロジェクトのルート（Packages/、ProjectSettings/ もここ）
├─ .github/workflows/test.yml
├─ .gitignore
├─ Assets/
│   ├─ StreamingAssets/FlightData/f16/      ← 空力・推力の CSV（Unity と headless の両方が読む）
│   ├─ FlightCore/
│   │   ├─ FlightCore.asmdef
│   │   ├─ Math/Vec3.cs, Quat.cs
│   │   ├─ Units.cs
│   │   ├─ Atmosphere/IAtmosphere.cs, Isa1976.cs, StevensLewisAtmosphere.cs
│   │   ├─ Tables/Table1D.cs, Table2D.cs, CsvTable.cs
│   │   ├─ Aircraft/F16Data.cs, F16Aero.cs, F16Engine.cs, MassProperties.cs
│   │   ├─ Dynamics/AircraftState.cs, ControlInputs.cs, IForceModel.cs, EquationsOfMotion.cs, Rk4.cs, Simulation.cs
│   │   ├─ Trim/TrimSolver.cs
│   │   └─ Scenario/Scenario.cs, CsvLog.cs
│   ├─ FlightCore.Tests/                    ← Unity の EditMode テスト（座標変換と Unity/headless の一致だけ）
│   └─ FlightSim/                           ← MonoBehaviour 群
├─ headless/
│   ├─ FlightCore.Headless.sln
│   ├─ FlightCore.Lib/FlightCore.Lib.csproj    ← ../../Assets/FlightCore/**/*.cs をリンク
│   ├─ FlightCore.Cli/                          ← シナリオ → CSV
│   └─ FlightCore.UnitTests/                    ← xUnit（ほとんどのテストはここ）
├─ scenarios/*.json
└─ validation/
    ├─ jsbsim/aircraft/f16_sl/f16_sl.xml, jsbsim/engine/f16_sl_engine.xml, jsbsim/systems/power_lag.xml
    ├─ run_jsbsim.py, compare.py
    └─ tests/test_compare.py
```

分け方の理由: 物理の部品ごとに 1 ファイル。テストの大半は Unity なしで速く回る headless 側に置く。

---

### Task 1: リポジトリの土台と CI

**Files:**
- 済み: Unity プロジェクト（`ml-aircraft/`、6000.6.11f1、URP＋Input System のテンプレート）。リポジトリのルートがそのまま Unity プロジェクトのルート
- 済み: `.gitignore`（Unity・.NET・Python の標準のもの）
- Create: `Assets/FlightCore/FlightCore.asmdef`（`"noEngineReferences": true`）
- Create: `headless/FlightCore.Headless.sln`、3 つの csproj（`net8.0`、`LangVersion 9.0`、`Nullable disable`）
- Create: `.github/workflows/test.yml`
- Test: `headless/FlightCore.UnitTests/SmokeTests.cs`

**Interfaces:**
- Produces: `FlightCore.Lib.csproj` に `<Compile Include="../../Assets/FlightCore/**/*.cs" />`。以後のタスクは `Assets/FlightCore/` にファイルを足せば、両方でビルドされる
- Produces: 名前空間 `FlightCore`（下位は `FlightCore.Math` など、フォルダ名どおり）

- [ ] **Step 1:** `SmokeTests.Core_assembly_loads` を書く。`Assert.Equal("FlightCore", typeof(FlightCore.CoreInfo).Namespace)`
- [ ] **Step 2:** `dotnet test headless/FlightCore.Headless.sln` → `CoreInfo` がないので失敗する
- [ ] **Step 3:** `Assets/FlightCore/CoreInfo.cs` に `public static class CoreInfo { public const string Version = "0.1.0"; }`
- [ ] **Step 4:** `dotnet test` → PASS。Unity で開いてコンパイルエラーがないことを確認する
- [ ] **Step 5:** `test.yml` に「ubuntu-latest、`actions/setup-dotnet` で 8.0.x、`dotnet test headless/FlightCore.Headless.sln`」を書く
- [ ] **Step 6:** ML-Agents の確認だけ別にしておく。Python 3.10 の venv に、Unity 6 に合う版の `mlagents` を入れる（手元の `../ml-agents` は 4.1.0）。Unity 側にも同じ版のパッケージを入れ、付属のサンプル 3DBall が学習することを確かめる。結果を `docs/notes/mlagents-check.md` に残す（版、1 秒あたりのステップ数、CPU・GPU）。確認が済んだらパッケージは外してよい
- [ ] **Step 7:** コミット `feat: add repo skeleton with shared FlightCore and CI`。GitHub に新しいリポジトリを作って push し、Actions が緑になることを確認する

### Task 2: ベクトルと四元数

**Files:**
- Create: `FlightCore/Math/Vec3.cs`、`FlightCore/Math/Quat.cs`
- Test: `headless/FlightCore.UnitTests/Math/QuatTests.cs`

**Interfaces:**
- Produces: `readonly struct Vec3(double X, double Y, double Z)`。演算子は `+ - *(double) /(double)`、`Dot`、`Cross`、`Length`
- Produces: `readonly struct Quat(double W, double X, double Y, double Z)`
  - `static Quat FromEuler(double phi, double theta, double psi)`: 3-2-1 の順。機体の向きを地球座標から見た回転
  - `(double phi, double theta, double psi) ToEuler()`
  - `Vec3 RotateBodyToEarth(Vec3 v)`、`Vec3 RotateEarthToBody(Vec3 v)`
  - `Quat Normalized()`
  - `static Quat Derivative(Quat q, Vec3 omegaBody)`: q̇ = ½ q ⊗ (0, ω)

- [ ] **Step 1:** テストを書く
  - `FromEuler_then_ToEuler_roundtrips`: (0.3, −0.2, 1.0) が 1e-12 で戻る
  - `Pitch_up_90deg_rotates_body_x_to_earth_up`: θ=π/2 のとき、機体の (1,0,0) が地球の (0,0,−1) になる（1e-12）
  - `Yaw_90deg_rotates_body_x_to_east`: ψ=π/2 のとき、(1,0,0) が (0,1,0) になる
  - `Derivative_of_constant_roll_rate_matches_axis_angle`: ω=(1,0,0) で dt=1e-6 進めた四元数が、1e-6 rad の x 軸回転と 1e-12 で一致する
- [ ] **Step 2:** `dotnet test --filter QuatTests` → 失敗する
- [ ] **Step 3:** 上の型を実装する
- [ ] **Step 4:** PASS を確認する
- [ ] **Step 5:** コミット `feat: add double-precision Vec3 and Quat`

### Task 3: 大気モデル（ISA 1976 と Stevens & Lewis の大気）

**Files:**
- Create: `FlightCore/Atmosphere/IAtmosphere.cs`、`Isa1976.cs`、`StevensLewisAtmosphere.cs`、`FlightCore/Units.cs`
- Test: `headless/FlightCore.UnitTests/AtmosphereTests.cs`

**Interfaces:**
- Produces: `struct AirData { double Density; double Temperature; double Pressure; double SpeedOfSound; bool OutOfRange; }`（SI）
- Produces: `interface IAtmosphere { AirData At(double altitudeM); }`
- Produces: `Units` に定数 `FtToM = 0.3048`、`SlugToKg = 14.593903`、`LbfToN = 4.4482216`、`SlugFt2ToKgM2 = 1.3558179`、`DegToRad`
- 2 つの大気を持つ理由: 教科書の照合（Task 6、8）は教科書と同じ大気でないと値が合わないため。JSBSim との比較と通常の飛行は `Isa1976` を使う

- [ ] **Step 1:** テストを書く
  - `Isa_sea_level`: ρ=1.225（1e-4）、T=288.15、a=340.294（1e-3）
  - `Isa_11km`: T=216.65、ρ=0.36392（1e-4）
  - `Isa_20km`: ρ=0.088035（1e-5）
  - `Isa_above_20km_clamps_and_flags`: 25,000 m で 20 km と同じ値になり、`OutOfRange` が true
  - `Isa_below_ground_clamps_and_flags`: −100 m で 0 m と同じ値になり、`OutOfRange` が true
  - `StevensLewis_matches_book_formula`: h=10,000 ft のとき、ρ = 2.377e-3·(1−0.703e-5·h)^4.14 slug/ft³ を SI に直した値と 1e-9 で一致する。T = 519·(1−0.703e-5·h) °R（h ≥ 35,000 ft では 390 °R）を K に直した値と一致する。音速は √(1.4·1716.3·T) ft/s を SI に直した値と一致する
- [ ] **Step 2:** 失敗を確認する
- [ ] **Step 3:** 実装する（ISA は 0〜11 km の対流圏と 11〜20 km の等温層だけ）
- [ ] **Step 4:** PASS を確認する
- [ ] **Step 5:** コミット `feat: add ISA 1976 and Stevens-Lewis atmosphere models`

### Task 4: 表の補間と F-16 データの CSV

**Files:**
- Create: `FlightCore/Tables/Table1D.cs`、`Table2D.cs`、`CsvTable.cs`
- Create: `Assets/StreamingAssets/FlightData/f16/*.csv`。教科書の付録の表を 1 表 1 ファイル、元の単位（度・無次元係数・lbf）で書き、先頭行に軸の値を入れる。ファイル名は教科書の関数名に合わせる: `cx.csv`、`cz.csv`、`cm.csv`、`cl.csv`、`cn.csv`、`dlda.csv`、`dldr.csv`、`dnda.csv`、`dndr.csv`、`damp.csv`、`thrust_idle.csv`、`thrust_mil.csv`、`thrust_max.csv`
- Create: `FlightCore/Aircraft/F16Data.cs`
- Test: `headless/FlightCore.UnitTests/TableTests.cs`

**Interfaces:**
- Produces: `class Table1D { Table1D(double[] x, double[] y); double Eval(double x, out bool clamped); }`
- Produces: `class Table2D { Table2D(double[] x, double[] y, double[,] z); double Eval(double x, double y, out bool clamped); }`（双線形）
- Produces: `static class CsvTable { Table1D Parse1D(string text); Table2D Parse2D(string text); }`
- Produces: `class F16Data { static F16Data Load(Func<string, string> readFile); Table2D Cx, Cm, Cl, Cn, Dlda, Dldr, Dnda, Dndr, ThrustIdle, ThrustMil, ThrustMax; Table1D Cz; Table1D[] Damp; }`。`readFile` はファイル名を受け取り中身を返す（Unity と headless で読み方が違うため）。表の軸は教科書のまま（迎え角は度）にし、単位は使う側で直す

- [ ] **Step 1:** テストを書く
  - `Table1D_exact_at_grid` / `Table1D_linear_between`
  - `Table1D_clamps_outside_and_flags`: 範囲の外で端の値を返し、`clamped` が true
  - `Table2D_bilinear_center`: 2×2 の表の真ん中で 4 隅の平均になる
  - `F16Data_loads_all_tables`: 実際の CSV を読み、表の大きさが教科書どおりになる（Cx は迎え角 12 点 × エレベーター 5 点）
  - `F16Data_spot_values`: 教科書の付録の表から 3 か所ずつ値を選び、一致すること（入力ミスの検出。値は表から写す）
- [ ] **Step 2:** 失敗を確認する
- [ ] **Step 3:** 実装し、CSV を入力する
- [ ] **Step 4:** PASS を確認する
- [ ] **Step 5:** コミット `feat: add table interpolation and F-16 data tables`

### Task 5: F-16 の空力モデル

**Files:**
- Create: `FlightCore/Aircraft/F16Aero.cs`、`FlightCore/Dynamics/IForceModel.cs`、`AircraftState.cs`、`ControlInputs.cs`
- Test: `headless/FlightCore.UnitTests/F16AeroTests.cs`

**Interfaces:**
- Produces: `struct AircraftState { Vec3 PositionNed; Quat Attitude; Vec3 VelocityBody; Vec3 OmegaBody; double PowerLevel; }`。`PowerLevel` は 0〜100（教科書と同じ）
- Produces: `struct ControlInputs { double Throttle; double ElevatorRad; double AileronRad; double RudderRad; }`。`Throttle` は 0〜1。舵角の上限は教科書どおり（エレベーター ±25°、エルロン ±21.5°、ラダー ±30°）で、`Clamped()` で切る
- Produces: `struct ForceMoment { Vec3 Force; Vec3 Moment; }`（機体座標、N と N·m）
- Produces: `interface IForceModel { ForceMoment Compute(in AircraftState s, in ControlInputs u, in AirData air, ref FlightFlags flags); }`
- Produces: `struct FlightFlags { bool AeroOutOfRange; bool AtmosphereOutOfRange; }`
- Produces: `class F16Aero : IForceModel`。コンストラクターは `(F16Data data, MassProperties mass)`。重心のずれによるモーメントの補正（教科書の xcg 項）を含める
- 係数の組み立ては教科書の F-16 サブルーチン（CX、CY、CZ、CL、CM、CN、DAMP、舵の効き）の式に従う。式の番号は、使う版のページを `F16Aero.cs` の冒頭に書く

- [ ] **Step 1:** テストを書く
  - `Coefficients_match_book_example`: 教科書の F-16 の例の状態で、各係数が教科書の関数の値と 1e-6 で一致する（値は Task 4 の表と式から手で計算し、コメントに途中の式を残す）
  - `Alpha_beyond_45deg_clamps_and_flags`: 迎え角 60° でも NaN にならず、`AeroOutOfRange` が true（Review Focus 1）
  - `Inverted_flight_beta_beyond_30deg_flags`: 横滑り角 40° で印が立つ
- [ ] **Step 2〜4:** 失敗を確認 → 実装 → PASS を確認する
- [ ] **Step 5:** コミット `feat: add F-16 aerodynamic force model`

### Task 6: エンジン・質量・運動方程式（教科書の微分値との照合）

**Files:**
- Create: `FlightCore/Aircraft/F16Engine.cs`、`MassProperties.cs`、`FlightCore/Dynamics/EquationsOfMotion.cs`
- Test: `headless/FlightCore.UnitTests/EquationsOfMotionTests.cs`、`StevensLewisCheckCase.cs`

**Interfaces:**
- Produces: `class F16Engine : IForceModel`。推力は機体の x 軸方向で、モーメントはなし。パワーレベルの遅れの式は教科書の `PDOT`、`TGEAR`、`RTAU` のとおり
- Produces: `double F16Engine.PowerLevelRate(double powerLevel, double throttle)`
- Produces: `class MassProperties { double MassKg; double Ixx, Iyy, Izz, Ixz; double XcgFraction; double EngineAngularMomentum; static MassProperties F16(double xcgFraction); }`
  - 教科書の値: 重さ 20,500 lbf（質量 637.16 slug）、Jx=9,496、Jy=55,814、Jz=63,100、Jxz=982 slug·ft²、S=300 ft²、b=30 ft、c̄=11.32 ft、基準の重心 0.35c̄、エンジンの角運動量 hx=160 slug·ft²/s
  - すべて SI に直して持つ
- Produces: `class EquationsOfMotion { EquationsOfMotion(MassProperties m, IAtmosphere atm, params IForceModel[] models); StateDerivative Evaluate(in AircraftState s, in ControlInputs u, out FlightFlags flags); }`
- Produces: `struct StateDerivative { Vec3 PositionNedDot; Quat AttitudeDot; Vec3 VelocityBodyDot; Vec3 OmegaBodyDot; double PowerLevelDot; }`
- 重力は `EquationsOfMotion` の中で地球座標の (0,0,g) を機体座標に回して足す（g=9.80665）。回転の式には、慣性テンソルの Ixz とエンジンの角運動量によるジャイロ効果を入れる

- [ ] **Step 1:** テストを書く
  - `Free_fall_without_aero`: 力のモデルなしでは、速度の微分が地球座標で (0,0,9.80665) になる
  - `Torque_free_rotation_conserves_angular_momentum`: 1e-12 の精度で保存される
  - `Zero_airspeed_does_not_produce_NaN`: 機体速度 (0,0,0) でも、すべての微分が有限の値になる（Review Focus 2）
  - `Matches_Stevens_Lewis_check_case`: 教科書の F-16 の確認用の例（第 3 章、状態の微分の表）を使う
    - 入力の状態: VT=500 ft/s、α=0.5 rad、β=−0.2 rad、φ=−1、θ=1、ψ=−1、P=0.7、Q=−0.8、R=0.9 rad/s、高度 10,000 ft、パワー 90
    - 入力の操作: スロットル 0.9、エレベーター 20°、エルロン −15°、ラダー −20°。重心 0.4
    - 大気は `StevensLewisAtmosphere` を使う
    - 期待値（**使う版の本の表と照合してから使う**）: VT'=−75.23724、α'=−0.8813491、β'=−0.4759990、φ'=2.505734、θ'=0.3250820、ψ'=2.145926、P'=12.62679、Q'=0.9649671、R'=0.5809759、ḣ=248.1241、pow'=−58.68999
    - 比べ方: 状態を教科書の変数から自分の変数（四元数、機体速度）に直し、`Evaluate` の結果で 1e-7 秒進めた状態との差から教科書の変数の微分を出す（数値微分。この関数は `StevensLewisCheckCase.cs` にテスト用の道具として置く）。許容は相対 1e-4
- [ ] **Step 2〜4:** 失敗を確認 → 実装 → PASS を確認する。合わないときは、係数（Task 5）、慣性の項、ジャイロ効果の項を、この順で 1 つずつ確認する
- [ ] **Step 5:** コミット `feat: add F-16 engine, mass properties and 6DOF equations of motion`

### Task 7: RK4 と 1 ステップ進める `Simulation`

**Files:**
- Create: `FlightCore/Dynamics/Rk4.cs`、`Simulation.cs`
- Test: `headless/FlightCore.UnitTests/SimulationTests.cs`

**Interfaces:**
- Produces: `static class Rk4 { AircraftState Step(EquationsOfMotion eom, in AircraftState s, in ControlInputs u, double dt, out FlightFlags flags); }`（最後に四元数を正規化する）
- Produces: `class Simulation { const double Dt = 0.01; Simulation(EquationsOfMotion eom, AircraftState initial); AircraftState State; double Time; FlightFlags Flags; void Step(in ControlInputs u); FlightOutputs Outputs(); }`
- Produces: `struct FlightOutputs { double Tas, Cas, Mach, AltitudeM, AlphaRad, BetaRad, LoadFactorG, ThrustN, Phi, Theta, Psi; }`（デバッグ表示と CSV が使う）
- Produces: `static Simulation SimulationFactory.CreateF16(F16Data data, IAtmosphere atm, double xcg, AircraftState initial)`

- [ ] **Step 1:** テストを書く
  - `Rk4_fourth_order_on_ballistic_case`: 空力なしの投げ上げで、dt を半分にすると誤差が約 1/16 になる
  - `Quaternion_norm_stays_unit_for_one_hour`: 360,000 ステップ回して、|q|−1 が 1e-9 未満（Review Focus 3）
  - `Outputs_load_factor_is_1_in_level_flight`: 一定の状態（Task 9 の前なので、力をつり合わせた偽の力のモデルを使う）で G=1
- [ ] **Step 2〜4:** 失敗を確認 → 実装 → PASS を確認する
- [ ] **Step 5:** コミット `feat: add RK4 integrator and fixed-step simulation`

### Task 8: トリムの計算（教科書のトリム表の再現）

**Files:**
- Create: `FlightCore/Trim/TrimSolver.cs`
- Test: `headless/FlightCore.UnitTests/TrimTests.cs`

**Interfaces:**
- Produces: `static TrimResult TrimSolver.SteadyLevel(EquationsOfMotion eom, double tasMps, double altitudeM)`
- Produces: `struct TrimResult { AircraftState State; ControlInputs Controls; double Cost; bool Converged; }`
- 方法: 未知数を（迎え角、エレベーター、スロットル）、コストを（u̇²+ẇ²+q̇²）にして、Nelder–Mead で最小化する。ほかの依存は入れず、自分で書く。初期値は迎え角 5°、エレベーター 0、スロットル 0.3。収束の条件は Cost < 1e-10

- [ ] **Step 1:** テストを書く
  - `Reproduces_book_trim_table`: 教科書の F-16 の水平定常飛行のトリム表から、少なくとも 3 つの条件を選ぶ（例: 502 ft/s、海面、重心 0.35 → スロットル 0.1385、エレベーター −0.7588°、迎え角 2.1215°。**値は使う版の本の表と照合する**）。`StevensLewisAtmosphere` を使い、迎え角とエレベーターは ±0.01°、スロットルは ±0.001 で一致すること
  - `Trimmed_state_holds_for_60s`: トリムした状態で 60 秒回して、高度の変化 < 1 m、速度の変化 < 0.1 m/s
- [ ] **Step 2〜4:** 失敗を確認 → 実装 → PASS を確認する。結果の表を `docs/validation/trim.md` に書く（教科書の値・自分の値・差）
- [ ] **Step 5:** コミット `feat: add steady level trim solver reproducing book trim table`

### Task 9: シナリオと headless の CSV 出力

**Files:**
- Create: `FlightCore/Scenario/Scenario.cs`、`CsvLog.cs`、`headless/FlightCore.Cli/Program.cs`
- Create: `scenarios/elevator_step.json`、`elevator_doublet.json`、`aileron_pulse.json`、`rudder_doublet.json`、`throttle_step.json`
- Test: `headless/FlightCore.UnitTests/ScenarioTests.cs`

**Interfaces:**
- Produces: シナリオの JSON の形
  ```json
  { "name": "elevator_step", "atmosphere": "isa1976", "xcg": 0.35,
    "trim": { "tasMps": 150.0, "altitudeM": 3000.0 },
    "durationS": 30.0,
    "inputs": [ { "t": 1.0, "elevatorDeg": -1.0 } ] }
  ```
  `inputs` はトリムの値からの差。時刻ごとの段々の入力（次の行まで同じ値）
- Produces: `Scenario Scenario.Parse(string json)`（`System.Text.Json` は Unity では使えないため、小さな JSON 読み取りを自分で書くか、Unity の `JsonUtility` と headless で読み方を分ける。どちらにするかは実装者が決め、理由をコメントに残す）
- Produces: CSV の列（Unity と同じ）: `t,n,e,d,u,v,w,p,q,r,phi,theta,psi,tas,mach,alpha,beta,nz,thrust,throttle,elevator,aileron,rudder,power,flags`（SI、ラジアン）
- Produces: CLI `dotnet run --project headless/FlightCore.Cli -- scenarios/elevator_step.json out/elevator_step_core.csv`

- [ ] **Step 1:** テストを書く
  - `Parses_example_scenario`
  - `Csv_has_one_row_per_step`: 30 秒で 3,001 行＋見出し
  - `Same_scenario_twice_gives_identical_csv`: 2 回の出力がバイト単位で同じ（設計書の「再現できない」の防止）
- [ ] **Step 2〜4:** 失敗を確認 → 実装 → PASS を確認する
- [ ] **Step 5:** コミット `feat: add scenario runner and CSV output for headless core`

### Task 10: JSBSim 用の機体ファイル

**Files:**
- Create: `validation/jsbsim/aircraft/f16_sl/f16_sl.xml`、`validation/jsbsim/engine/f16_sl_engine.xml`、`validation/jsbsim/systems/power_lag.xml`
- Create: `validation/requirements.txt`（`jsbsim`、`numpy`、`pandas`、`matplotlib`、`pytest`）
- Test: `validation/tests/test_jsbsim_model.py`

**Interfaces:**
- Produces: JSBSim の機体名 `f16_sl`。Task 4 と同じ表、Task 6 と同じ質量・慣性・重心・寸法を使う
- 舵は FCS なしで、`fcs/elevator-pos-rad` などの位置を直接与える
- 推力: JSBSim のエンジンの形では教科書のパワーレベルの遅れを再現できない。そのため、`power_lag.xml` に教科書の PDOT と同じ一次遅れの system を書き、その出力で推力の表を引く。JSBSim の `<external_reactions>` か direct thruster を使う（どちらかは実装者が決め、理由を XML のコメントに残す）
- 重力は JSBSim の設定で平らな地球と一定の g に近づける。できない部分（JSBSim は地球を丸く扱う）は誤差の原因として README に書く

- [ ] **Step 1:** テストを書く
  - `test_loads_and_trims`: `jsbsim.FGFDMExec(root_dir=validation/jsbsim)` で `f16_sl` を読み、150 m/s・3,000 m でトリムが成功する
  - `test_trim_matches_core`: そのトリムの迎え角・エレベーター・スロットルが、Task 8 の `TrimSolver` に ISA で同じ条件を与えた結果と、迎え角 ±0.05°、スロットル ±0.005 で一致する（core 側の値は CLI に `--trim-only` を足して JSON で出す）
- [ ] **Step 2〜4:** 失敗を確認 → 実装 → PASS を確認する
- [ ] **Step 5:** コミット `feat: add JSBSim aircraft file built from the same F-16 tables`

### Task 11: JSBSim との時系列の比較とグラフ

**Files:**
- Create: `validation/run_jsbsim.py`、`validation/compare.py`
- Test: `validation/tests/test_compare.py`
- Create: `docs/validation/jsbsim.md`（結果と合格ラインの理由）

**Interfaces:**
- Produces: `python validation/run_jsbsim.py scenarios/X.json out/X_jsbsim.csv`。列名と単位は Task 9 と同じ。dt=0.01 s
- Produces: `python validation/compare.py out/X_core.csv out/X_jsbsim.csv --plot out/X.png`。各変数の RMS 誤差と、RMS÷変化幅（%）を表で出す
- Produces: `rms_percent(core: pd.Series, ref: pd.Series) -> float`

- [ ] **Step 1:** テストを書く
  - `test_rms_percent_identical_is_zero`
  - `test_rms_percent_known_offset`: 変化幅 10 の信号に一定の差 0.1 があれば 1%
- [ ] **Step 2〜4:** 失敗を確認 → 実装 → PASS を確認する
- [ ] **Step 5:** Task 9 の 5 つのシナリオをすべて両方で回し、グラフと表を `docs/validation/jsbsim.md` に貼る。合格ライン（目安 1%）を、結果を見て確定し、理由を書く。合わない変数があれば、原因（地球の丸さ、補間の違い、積分の違い）を調べて書く
- [ ] **Step 6:** 参考の比較: JSBSim 付属の `f16` で同じ入力を与え、短周期・フゴイド・ロールの応答の形だけを比べる。違う理由を同じ文書に書く
- [ ] **Step 7:** コミット `feat: add JSBSim time-series comparison and validation report`

### Task 12: Unity 側（表示・入力・デバッグ表示・CSV・カメラ）

**Files:**
- Create: `Assets/FlightSim/CoordinateBridge.cs`、`FlightSimRunner.cs`、`PilotInput.cs`、`DebugOverlay.cs`、`CsvRecorder.cs`、`ChaseCamera.cs`、`CockpitCamera.cs`、`FlightSim.asmdef`
- Create: `Assets/FlightSim/Input/FlightControls.inputactions`
- Create: `Assets/Scenes/FlightTest.unity`
- Test: `Assets/FlightCore.Tests/CoordinateBridgeTests.cs`、`UnityHeadlessAgreementTests.cs`（EditMode）

**Interfaces:**
- Consumes: `SimulationFactory.CreateF16`、`Simulation.Step`、`Simulation.Outputs`、`F16Data.Load`、`TrimSolver.SteadyLevel`
- Produces: `static class CoordinateBridge { Vector3 NedToUnity(Vec3 ned); Quaternion AttitudeToUnity(Quat q); }`。対応は Unity の x=東、y=上、z=北
- Produces: `FlightSimRunner`: `Update` で経過時間を貯め、`Simulation.Dt` ごとに `Step` を回す（1 フレームあたり最大 10 ステップ）。開始は 150 m/s・3,000 m のトリム状態
- 入力: ピッチ・ロール・ヨーの軸、スロットルの上げ下げ、記録の開始と終了、カメラの切り替え。キーボード・ゲームパッド・ジョイスティックの割り当ては実装者が決める
- デバッグ表示: TAS・CAS・マッハ、高度、迎え角、横滑り角、G、推力、スロットル、舵角、姿勢、「データ範囲外」の印（赤色）
- カメラ: 後ろから追う視点とコックピット視点を、キーで切り替える（空戦全体を見る視点は段階 3 で作る）
- `CsvRecorder`: メモリにためて、終了時に `Application.persistentDataPath` に書き出す。列は Task 9 と同じ
- 機体の 3D モデル: New Project2 からコピーし、Unity 6 で開いて見た目を確認する。シェーダーが壊れていたら URP の Lit に置き換える。ライセンスを `docs/notes/assets.md` に書く

- [ ] **Step 1:** EditMode のテストを書く
  - `North_maps_to_unity_forward`、`Down_maps_to_unity_negative_y`、`Pitch_up_attitude_points_unity_forward_up`
  - `Unity_matches_headless_on_trimmed_flight`: `elevator_step.json` のトリム部分（入力なし）を Unity 側で 60 秒回し、headless の CSV（テストの資料として置く）との高度の差 ≤ 0.01 m（設計書 6.14: 安定したシナリオだけ）
- [ ] **Step 2〜4:** 失敗を確認 → 実装 → PASS を確認する（Unity の Test Runner）
- [ ] **Step 5:** 手で確かめる: 離陸の代わりに空中から始め、ピッチ・ロール・ヨーが正しい向きに動くこと。スロットルで速度が変わること。急な引き起こしで迎え角が 45° を超えると印が赤くなること。記録した CSV を `compare.py` で headless の CSV と並べて読めること
- [ ] **Step 6:** コミット `feat: add Unity flight scene with debug overlay and CSV recording`

### Task 13: 手動操縦での安定性の判断と、段階 1 のまとめ

**Files:**
- Create: `FlightCore/Aircraft/SimpleSas.cs`（必要なときだけ）
- Create: `docs/validation/stage1-summary.md`、README の段階 1 の節
- Test: `headless/FlightCore.UnitTests/SasTests.cs`（SAS を作ったときだけ）

**Interfaces:**
- Produces（作ったとき）: `class SimpleSas { SimpleSas(double kq, double kp, double kr); ControlInputs Apply(in ControlInputs pilot, in AircraftState s); bool Enabled; }`。角速度に比例した舵を足すだけ。物理モデルの中ではなく、操縦の入力側に置く

- [ ] **Step 1:** 重心 0.35 で手動で飛ばし、飛ばしにくいかを確かめる。飛ばせるなら SAS は作らずに Step 5 へ進む
- [ ] **Step 2:** 作るときは、テスト `Sas_damps_pitch_rate_step` を書く。ピッチ角速度の初期値 0.2 rad/s からの減衰が、SAS ありのほうが速い
- [ ] **Step 3〜4:** 実装 → PASS を確認する。画面でオンとオフを切り替えられるようにする
- [ ] **Step 5:** `stage1-summary.md` にまとめる: トリムの表、JSBSim との比較の表とグラフ、SAS の有無と理由、手動で飛ばした動画のリンク。README に段階 1 の節（何を作り、どう確かめたか、何が近似か）を書く。検証していないことは書かない
- [ ] **Step 6:** コミット `docs: add stage 1 validation summary and README section`

---

## 段階 1 が終わったら

- 2027-02 末に Task 12 の手動操縦ができていなければ、設計書 4.1 の案 B（Rigidbody）に切り替えるかを見直す
- 段階 2（オートパイロット）の計画を、この計画と同じ形で書く。そのときに使う資料は、`FlightOutputs`、`TrimSolver`、`SimpleSas` の有無、JSBSim との比較で分かった誤差
