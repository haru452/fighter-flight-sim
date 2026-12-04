# 機関砲とミサイルの試し撃ち 実装計画

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 計算コアに機関砲とミサイル（3 自由度・シーカー・比例航法・近接信管）を作り、手動のシーン `FlightTest.unity` で、まっすぐ飛ぶ／T キーで急旋回する標的機に向けて自分で撃って確かめられるようにする。

**Architecture:** 武器は `Assets/FlightCore/Combat/`（純 C#、namespace `FlightCore.Combat`）。標的機・弾・ミサイルをまとめて進める `WeaponsRange`（UnityEngine を使わない、`Assets/FlightSim/`）を、自分の `FlightSession` の 0.01 s の 1 ステップごとに呼ぶ。Unity 側は入力・表示・HUD だけ。ミサイルの検証用の CSV は headless の CLI で出し、Python でグラフにする。

**Tech Stack:** Unity 6（6000.6.11f1）、C# 9、.NET 8、xUnit、NUnit（EditMode）、Python 3.14（`validation/.venv`）、pandas、matplotlib、pytest

**Spec:** `docs/superpowers/specs/2026-12-04-weapons-test-design.md`（全体は `docs/superpowers/specs/2026-12-02-fighter-flight-sim-design.md` 6.10 節）

## Global Constraints

- `FlightCore` は `UnityEngine` を使わない。double、C# 9 まで、1 ファイル 600 行以内、NED / FRD・SI・ラジアン
- 乱数は自前のシード付き乱数（`SeededRandom`）で固定できる。`System.Random` は使わない（.NET と Unity の Mono で数列が同じ保証がないため）
- 武器と標的機は、自分の機体と同じ 0.01 s の刻みで、同じ順番で進める
- 飛行機の空力・運動方程式は変えない
- ミサイルの数値には出典を残す（`MissileConfig` のコメントと `docs/validation/weapons.md`）
- 機関砲: 100 発/秒、511 発、初速 1,050 m/s、寿命 3 s、散らばり 3 mrad（標準偏差）、当たりの球 5 m、10 発で撃墜、5 発に 1 発が曳光弾
- ミサイル: 2 発、最大 35G、操縦の遅れ 0.2 s、シーカー ±40°・30°/s、LOCK は ±40°かつ 8 km 以内、航法定数 4、近接信管 10 m（3 m 以内 0.9、10 m で 0、間は直線）、30 秒または 150 m/s 未満で消える
- 標的機: 前方 1.5 km・同じ高度・同じ向き・150 m/s。T キーで 右急旋回 → まっすぐ → 左急旋回 → まっすぐ。急旋回は G 7・ロール角 ±80°（標的機だけロール角の上限 80°）。撃墜の 3 秒後に出し直す
- キー: Space（押している間）機関砲、M ミサイル、T 標的機の急旋回
- ブランチは `feat/weapons-test`。コミットは `feat:` / `fix:` / `docs:` / `refactor:` ＋英語

## Review Focus

1. **LOCK なしで撃ったミサイル**: 誘導せずまっすぐ飛び、30 秒または 150 m/s 未満で消える。NaN や例外にならない → Task 4 の `Missile_without_lock_flies_straight_and_expires`
2. **ミサイルや弾が飛んでいる間に標的機が撃墜された・出し直された**: 飛んでいるミサイルは誘導をやめてまっすぐ飛ぶ（出し直した機体を追わない）。弾は撃墜中の機体に当たらない → Task 4 の `Target_destroyed_while_missile_in_flight_missile_goes_unguided`
3. **Space を押し続けて弾を撃ち尽くす**: 0 発で止まり、負にならない → Task 1 の `Gun_stops_at_zero_rounds`
4. **Backspace でやり直す（ミサイルや弾が飛んでいる途中）**: 弾とミサイルが消え、弾数 511・ミサイル 2・命中数 0 に戻り、標的機が前方に出直す → Task 4 の `Reset_clears_shots_and_refills`
5. **すれ違う速さが大きく、1 ステップの間に標的機を通り過ぎる**: 当たり判定と近接信管は、ステップの点ではなく、相手から見た線分で最も近い距離を調べる（すり抜けない）。発射直後は自分に近いが、信管は 0.5 s たつまで働かない → Task 1 の `Fast_bullet_does_not_tunnel`、Task 3 の `Fuze_finds_closest_approach_between_steps` と `Fuze_is_not_armed_for_half_a_second`

---

## ファイル構成

| ファイル | 役割 |
|---|---|
| `Assets/FlightCore/Combat/SeededRandom.cs` | シード付き乱数（一様・正規分布） |
| `Assets/FlightCore/Combat/HitTest.cs` | 線分と点の最も近い距離 |
| `Assets/FlightCore/Combat/Gun.cs`、`GunConfig.cs` | 機関砲と弾 |
| `Assets/FlightCore/Combat/MissileConfig.cs` | ミサイルの数値と出典 |
| `Assets/FlightCore/Combat/MissileDynamics.cs` | 3 自由度の物理（推力・抵抗・曲がれる強さ・遅れ） |
| `Assets/FlightCore/Combat/Missile.cs`、`Guidance.cs` | シーカー・比例航法・近接信管・状態 |
| `Assets/FlightSim/WeaponsRange.cs` | 標的機・弾・ミサイルを自分の 1 ステップごとに進める |
| `Assets/FlightSim/WeaponsRangeView.cs` | 標的機・曳光弾・ミサイルの表示、HUD |
| `headless/FlightCore.Cli/WeaponsReport.cs`、`validation/weapons_plots.py`、`docs/validation/weapons.md` | 検証のグラフと文書 |

---

### Task 1: シード付き乱数・当たり判定・機関砲

**Files:**
- Create: `Assets/FlightCore/Combat/SeededRandom.cs`、`HitTest.cs`、`GunConfig.cs`、`Gun.cs`
- Test: `headless/FlightCore.UnitTests/GunTests.cs`

**Interfaces:**
- Produces:
  - `sealed class SeededRandom { SeededRandom(ulong seed); double NextDouble(); /* [0,1) */ double NextGaussian(); }`（xorshift 系など、数列は .NET と Mono で同じ）
  - `static class HitTest { static double ClosestDistance(Vec3 a, Vec3 b); /* 原点と線分 a→b の最短距離 */ }`
  - `sealed class GunConfig { double RoundsPerSecond = 100; int Rounds = 511; double MuzzleSpeedMps = 1050; double LifetimeS = 3; double DispersionRad = 0.003; double HitRadiusM = 5; int HitsToKill = 10; int TracerEvery = 5; }`
  - `struct Bullet { Vec3 PositionNed; Vec3 VelocityNed; double AgeS; bool Tracer; }`
  - `sealed class Gun { Gun(GunConfig config, ulong seed); int RoundsLeft { get; } IReadOnlyList<Bullet> Bullets { get; } int Step(bool trigger, in AircraftState shooter, Vec3 targetBeforeNed, Vec3 targetAfterNed, bool targetAlive, double gravity, double dt); void Reset(); }`。`Step` は撃つ（発射の速さに合わせた端数の持ち越しあり）→弾を dt 進める（重力のみ）→相手から見た線分で当たりを調べ、当たった弾を消す→寿命の弾を消す。戻り値はこのステップの命中数

- [ ] **Step 1: 失敗するテストを書く**（`GunTests.cs`）
  - `Same_seed_gives_same_numbers`、`Gaussian_has_unit_spread`（10 万個で平均 |m| < 0.01、標準偏差 1 ± 0.01）
  - `Closest_distance_of_segment`: (−1,1,0)→(1,1,0) は 1、(2,0,0)→(3,0,0) は 2、a = b のときは |a|
  - `Fires_100_rounds_per_second`: 引き金を 1 秒引くと `RoundsLeft == 411`、弾は 100 個
  - `Gun_stops_at_zero_rounds`（Review Focus 3）: 10 秒引き続けて `RoundsLeft == 0`、弾は 511 個まで
  - `Bullet_flies_muzzle_speed_plus_aircraft_speed_and_falls`: 散らばり 0 の設定で、止まった標的の外を 1 秒飛ばした弾の位置が、機首方向に (1050 + 機速) × 1 m、下に 0.5 g m（1e-6 以内）
  - `Hits_a_target_straight_ahead`: 散らばり 0、相手が機首の 300 m 前で止まっている → 1 秒引くと 100 発中 100 発命中
  - `Fast_bullet_does_not_tunnel`（Review Focus 5）: dt を 0.05 s（1 ステップ 50 m 以上進む）にしても、300 m 前の相手に当たる
  - `Dead_target_is_not_hit`: `targetAlive == false` なら命中 0
  - `Reset_refills_and_clears`
- [ ] **Step 2:** `dotnet test headless/FlightCore.Headless.sln --filter GunTests` → コンパイルエラーで失敗
- [ ] **Step 3:** 実装する。散らばりは機首方向の単位ベクトルに、直交する 2 方向へ正規分布×`DispersionRad` を足して正規化する
- [ ] **Step 4:** PASS、全体も PASS
- [ ] **Step 5:** コミット `feat: add seeded random, hit test and gun model`

---

### Task 2: ミサイルの 3 自由度の物理

**Files:**
- Create: `Assets/FlightCore/Combat/MissileConfig.cs`、`MissileDynamics.cs`
- Test: `headless/FlightCore.UnitTests/MissileDynamicsTests.cs`

**Interfaces:**
- Produces:
  - `sealed class MissileConfig`（public フィールド。目安は設計書 5.3。出典をコメントに）: `LaunchMassKg = 86, BurnoutMassKg = 59, ReferenceAreaM2 = π·0.0635², double[] ThrustTimeS, double[] ThrustN`（加速約 2 s → 持続約 4 s → 0）、`double[] DragMach, double[] DragCd0`（音速付近で増える）、`InducedDragK`（誘導抵抗 Cd_i = K·CL²）、`MaxLiftCoeff`、`MaxG = 35, LagTauS = 0.2, SeekerGimbalRad = 40°, SeekerRateRadPerS = 30°, LockRangeM = 8000, NavConstant = 4, FuzeRadiusM = 10, FuzeInnerM = 3, FuzeInnerPk = 0.9, ArmTimeS = 0.5, MaxFlightS = 30, MinSpeedMps = 150, LaunchAheadM = 10`
  - `struct MissileState { Vec3 PositionNed; Vec3 VelocityNed; Vec3 LateralAccelNed; /* 遅れのあとの横加速度 */ double MassKg; double TimeS; }`
  - `static class MissileDynamics { static double Thrust(MissileConfig c, double t); static double Mass(MissileConfig c, double t); /* 推力の積分に比例して減る */ static double MaxLateralAccel(in MissileState s, MissileConfig c, IAtmosphere atm); /* min(q·S·CLmax/m, MaxG·g0) */ static MissileState Step(in MissileState s, Vec3 lateralAccelCmdNed, MissileConfig c, IAtmosphere atm, double gravity, double dt); }`。`Step` は指示を速度に垂直な成分に限り、曲がれる強さで頭打ちにし、一次遅れを通し、推力（速度方向）・抵抗（Cd0 + 横加速度から求めた CL による誘導抵抗）・重力で進める。積分の方法は作る人が決め、理由を残す

- [ ] **Step 1: 失敗するテストを書く**（3000 m、ISA、発射 250 m/s 水平）
  - `Mass_drops_from_launch_to_burnout_mass`: t = 0 で 86、燃え尽き後 59
  - `Straight_flight_speeds_up_while_burning_then_slows`: 0〜燃え尽きの速度は増え続け、燃え尽き後は減り続ける。燃え尽きのマッハが 1.5 より大きい（短距離ミサイルらしい範囲かを確かめる。外れたら数値を見直す）
  - `Drag_rises_near_mach_one`: Cd0(1.1) > 1.5 × Cd0(0.7)
  - `Turning_loses_more_speed_than_flying_straight`: 燃え尽き後に 20G の横加速度を 3 秒保ったときの速度 < 直進の速度
  - `Max_turn_scales_with_dynamic_pressure`: 同じ速度で 3000 m と 12000 m の `MaxLateralAccel` の比が密度の比に一致（35G の頭打ちより下の速度で）。速度を半分にすると 1/4
  - `Command_is_limited_and_lagged`: 100G を指示すると 0.2 s 後の横加速度が上限 × (1 − e^-1) ± 5%、そのあと上限を超えない
- [ ] **Step 2:** 失敗を確かめる
- [ ] **Step 3:** 実装する
- [ ] **Step 4:** PASS、全体も PASS
- [ ] **Step 5:** コミット `feat: add 3-dof missile dynamics with thrust, drag and turn limits`

---

### Task 3: シーカー・比例航法・近接信管

**Files:**
- Create: `Assets/FlightCore/Combat/Guidance.cs`、`Missile.cs`
- Test: `headless/FlightCore.UnitTests/MissileGuidanceTests.cs`

**Interfaces:**
- Consumes: Task 1 の `SeededRandom`、`HitTest`、Task 2 の `MissileConfig`、`MissileState`、`MissileDynamics`
- Produces:
  - `static class Guidance { static Vec3 ProportionalNavigation(Vec3 relPos, Vec3 relVel, double navConstant); /* a = N·Vc·(Ω × r̂)、Ω = (r × v)/|r|²、Vc = −(r·v)/|r|、r = 相手 − ミサイル、v = 相手の速度 − ミサイルの速度 */ static bool InSeekerCone(Vec3 missileVel, Vec3 relPos, double gimbalRad); }`
  - `enum MissileStatus { Flying, Hit, Missed, Expired }`
  - `sealed class Missile { Missile(MissileConfig c, MissileState launch, bool guided, ulong seed); MissileState State { get; } MissileStatus Status { get; } bool Guided { get; } /* シーカーが追っているか。外れたら false のまま */ double ClosestM { get; } /* これまでで最も近い距離 */ void Step(Vec3 targetBeforeNed, Vec3 targetAfterNed, Vec3 targetVelNed, bool targetAlive, IAtmosphere atm, double gravity, double dt); void DropTarget(); /* 誘導をやめる */ }`
  - 近接信管: 発射から `ArmTimeS` たったあと、相手から見た線分で最も近い距離を求め、距離が増え始めたら（通り過ぎたら）その距離で判定する。`FuzeRadiusM` 以内なら確率（3 m 以内 0.9、10 m で 0、間は直線）でシード付き乱数を引き、`Hit` か `Missed`。外なら飛び続ける
  - シーカー: 見える角度（±40°）を外れるか、視線の角速度が 30°/s を超えたら `Guided = false`、横加速度の指示 0 でまっすぐ飛ぶ
  - `MaxFlightS` を超えるか、速度が `MinSpeedMps` を下回ったら `Expired`

- [ ] **Step 1: 失敗するテストを書く**
  - `Pn_against_maneuvering_target_needs_n_over_n_minus_2`（Zarchan の例）: 遅れなし（`LagTauS = 0`）・曲がれる強さ無制限・推力一定で速さ一定の設定にしたミサイル（速度 900 m/s）が、3G で一定に曲がる相手（速さ 300 m/s、距離 6 km、正面から）を N = 4 で追う。命中の直前（残り 1 秒）の横加速度 ≈ N/(N−2) × 3G = 6G（± 15%）、外れの距離 < 1 m
  - `Lag_increases_miss_distance`: 同じ例で遅れ 0.5 s のほうが外れの距離が大きい
  - `Loses_target_outside_the_seeker_cone`: 相手が真横（90°）に出ると `Guided == false`、以後横加速度の指示 0
  - `Fuze_finds_closest_approach_between_steps`（Review Focus 5）: 相手が止まっていて、ミサイルが 1 ステップ（dt 0.05 s）で相手を 2 m の距離でまたぐ → `ClosestM ≈ 2`（± 0.01）、`Hit` か `Missed` に決まる
  - `Fuze_is_not_armed_for_half_a_second`: 0.3 s で相手の 2 m を通っても判定しない（`Flying` のまま）
  - `Same_seed_same_fuze_result`、`Hit_probability_matches_the_table`（外れの距離 2 m・6.5 m・11 m で 1 万回: 0.9 ± 0.01、0.45 ± 0.015、0）
  - `Expires_after_30_s_or_below_150_mps`
- [ ] **Step 2:** 失敗を確かめる
- [ ] **Step 3:** 実装する。テストで設定を変えられるよう、`MissileConfig` の値はインスタンスごとに変えられるままにする
- [ ] **Step 4:** PASS、全体も PASS
- [ ] **Step 5:** コミット `feat: add seeker, proportional navigation and proximity fuze`

---

### Task 4: 標的機と武器をまとめて進める `WeaponsRange`

**Files:**
- Modify: `Assets/FlightSim/FlightSession.cs`（1 ステップごとの入り口と、位置と向きを決めて出し直す入り口）
- Create: `Assets/FlightSim/WeaponsRange.cs`
- Test: `Assets/FlightCore.Tests/WeaponsRangeTests.cs`（EditMode。Unity で回せないときは、同じ処理を scratch の .NET で回して確かめ、ledger に残す）

**Interfaces:**
- Consumes: Task 1〜3、`FlightSession`、`Autopilot`、`AutopilotLimits`
- Produces:
  - `FlightSession`: `event System.Action Stepped;`（`Sim.Step` のたびに呼ぶ）、`void Restart(Vec3 positionNed, double headingRad)`（釣り合いの状態を、その位置と方位に置いて始め直す。オートパイロットもリセット）
  - `enum TargetManeuver { Straight, BreakRight, BreakLeft }`
  - `sealed class WeaponsRange { WeaponsRange(FlightSession player, FlightSession target, GunConfig gun, MissileConfig missile, ulong seed); FlightSession Target { get; } Gun Gun { get; } IReadOnlyList<Missile> Missiles { get; } int MissilesLeft { get; } /* 2 から */ int TargetHits { get; } bool TargetAlive { get; } TargetManeuver Maneuver { get; } bool Locked { get; } /* 機首から ±40° かつ 8 km 以内 */ bool Trigger { get; set; } void FireMissile(); void ToggleManeuver(); /* Straight→BreakRight→Straight→BreakLeft→… */ void PlaceTargetAhead(double distanceM); void Reset(); }`
  - 動き: 自分の `Stepped` ごとに、標的機を 1 ステップ（`Advance(Simulation.Dt)`）→機関砲（命中を足し、10 発で撃墜）→ミサイル（`Hit` で撃墜）。撃墜中は標的機を止めて 3 秒数え、終わったら前方 1.5 km に出し直す。撃墜した瞬間に飛んでいるミサイルは `DropTarget()`
  - 標的機のオートパイロット: `AutopilotLimits` の `MaxBankRad = 80°`、SAS オン。Straight はその時の方位・高度・150 m/s を `Hold`、Break は `InnerLoop(7, ±80°, 150)`

- [ ] **Step 1: 失敗するテストを書く**
  - `Target_starts_1500_m_ahead_at_the_same_altitude_and_heading`
  - `Gun_hits_destroy_the_target_and_it_comes_back_after_3_s`: `PlaceTargetAhead(300)`、引き金を引き続ける → 10 発で `TargetAlive == false`、3 秒後に `true`、また前方 1.5 km
  - `Locked_missile_hits_a_straight_target`: 前方 1.5 km で `Locked == true`、撃つ → 15 秒以内に `Hit` か `Missed`、`ClosestM < 10`
  - `Missile_without_lock_flies_straight_and_expires`（Review Focus 1）: 標的機を後ろ 1.5 km に置き（`PlaceTargetAhead(-1500)`）、`Locked == false`、撃つ → `Guided == false` のまま 31 秒以内に `Expired`、位置と速度に NaN がない
  - `Target_destroyed_while_missile_in_flight_missile_goes_unguided`（Review Focus 2）
  - `Break_turn_pulls_about_7_g`: `ToggleManeuver()` のあと 3 秒で標的機の G が 5 以上、ロール角が右に 60° 以上
  - `Only_two_missiles`: 3 回撃っても 2 発
  - `Reset_clears_shots_and_refills`（Review Focus 4）
- [ ] **Step 2:** コンパイルで失敗を確かめる（`FlightCore.Tests.check.csproj` の作り方は段階 2 の ledger と同じ。scratch にスクリプトを置く）
- [ ] **Step 3:** 実装する
- [ ] **Step 4:** コンパイルが通り、scratch の .NET で同じ場面が期待どおり
- [ ] **Step 5:** コミット `feat: add weapons range with target aircraft for the manual scene`

---

### Task 5: 手動のシーンに入れる（入力・表示・HUD）

**Files:**
- Modify: `Assets/FlightSim/Input/FlightControls.inputactions`（Flight の map に `FireGun` Space、`FireMissile` M、`TargetManeuver` T）、`PilotInput.cs`（`FireGunHeld`、`FireMissilePressed`、`TargetManeuverPressed`）、`FlightSimRunner.cs`（`WeaponsRange` を作り、入力を渡し、Backspace でリセット。`[SerializeField] bool weaponsRange = true`）、`Assets/FlightSim/Editor/FlightTestSceneBuilder.cs`（標的機のモデルと `WeaponsRangeView` を手動のシーンにだけ置く）
- Create: `Assets/FlightSim/WeaponsRangeView.cs`

**Interfaces:**
- Consumes: Task 4 の `WeaponsRange`、`FlightSimRunner`
- Produces: `WeaponsRangeView : MonoBehaviour`（`FlightSimRunner runner`、`Transform target`）。標的機の配置（`CoordinateBridge`）、曳光弾（`Bullet.Tracer` のものを短い線で）、ミサイル（小さな形と TrailRenderer）、OnGUI で的の四角・距離・近づく速さ（kt）・LOCK・ミサイルの行（速さ・的までの距離・HIT / MISS x m / LOST）・TARGET DESTROYED。左上の一覧に `GUN 511  MSL 2  Target: hits 3/10, straight` を足す（`FlightSimRunner.AppendStatusLines`）

- [ ] **Step 1:** 入力と runner の配線を書き、コンパイルを確かめる（`FlightCore.Tests.check.csproj` と `FlightSim.Editor.check.csproj`）
- [ ] **Step 2:** 表示を書き、コンパイルを確かめる
- [ ] **Step 3:** 本人が確かめる: メニュー FlightSim → Build FlightTest Scene、EditMode の Run All、再生して Space・M・T・Backspace
- [ ] **Step 4:** コミット `feat: add gun, missile and target aircraft to the manual scene`

---

### Task 6: 検証のグラフと文書

**Files:**
- Create: `headless/FlightCore.Cli/WeaponsReport.cs`（CLI の `--weapons-report <dir>`）、`validation/weapons_plots.py`、`validation/tests/test_weapons_report.py`、`docs/validation/weapons.md`、`docs/validation/img/weapons_*.png`
- Modify: `headless/FlightCore.Cli/Program.cs`

**Interfaces:**
- Produces: `--weapons-report <dir>` が CSV を書く: `missile_straight_3000.csv`、`missile_straight_9000.csv`（列 `t,x,alt,speed,mach,mass,thrust`、250 m/s 水平発射）、`missile_turn_20g.csv`（燃え尽き後に 20G を保つ場合と直進の速度）、`pn_example.csv`（Task 3 の例題の時間・横加速度・距離）。`weapons_plots.py <dir> <png_prefix>` がグラフを書く

- [ ] **Step 1: 失敗するテストを書く**（`test_weapons_report.py`）: CLI を回すと 4 つの CSV ができ、列名が上のとおり。直進のグラフの最大マッハが燃え尽きの時刻にある。`weapons_plots.py` が PNG を書く
- [ ] **Step 2:** 失敗を確かめる
- [ ] **Step 3:** 実装する
- [ ] **Step 4:** PASS（`validation/.venv/Scripts/python.exe -m pytest validation/tests`、全部）
- [ ] **Step 5:** `docs/validation/weapons.md` に、機関砲とミサイルの数値と出典、グラフ（直進・高度による違い・旋回で失う速度・比例航法の例題）、分かったこと、確かめていないことを書く
- [ ] **Step 6:** コミット `feat: add weapons validation report`

---

### Task 7: まとめ

**Files:**
- Modify: `README.md`（「武器の試し撃ち」の節）、`docs/notes/flight-test-manual.md`（キーと画面）、`docs/notes/next-steps.md`

- [ ] **Step 1:** 文書を書く（検証していないことは書かない）
- [ ] **Step 2:** headless・pytest を全部回し、数を next-steps.md に書く
- [ ] **Step 3:** コミット `docs: describe the weapons test in README and the manual`
- [ ] **Step 4:** 本人の Unity での確認のあと、superpowers:finishing-a-development-branch で `develop` にマージする
