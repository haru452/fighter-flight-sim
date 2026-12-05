# レーダーのミサイルとチャフ（手動のシーンに先に足す） 実装計画

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** AIM-120 に近いレーダーのミサイルとチャフを計算コアに作り、4 つの避け方（逃げる・ノッチ・チャフ・急旋回）が効くことを headless で確かめ、手動のシーン（試し撃ち）で撃てるようにする。

**Architecture:** 飛び方は今の `MissileDynamics` をそのまま使い、数値だけ違う `MissileConfig.Aim120()` を作る。誘導（データリンクでの途中の誘導 → 自分のレーダーでの探し方・ノッチ・チャフ・近接信管）は新しい `RadarMissile` に置く。チャフは `FlareDispenser` と同じ形の `ChaffDispenser`。試し撃ち（`WeaponsRange`）は、自分のレーダーで標的機が見えていれば、それをデータリンクの代わりに教える。

**Tech Stack:** C# 9、.NET 8、xUnit（headless）、Unity 6（手動のシーン）

**Spec:** `docs/superpowers/specs/2026-12-05-radar-missile-design.md`（数値はここ）。段階 3 の設計書 6.3a のレーダーの数値（±60°・±30°・40 km）。

## Global Constraints
- `FlightCore` は `UnityEngine` を使わない、double、C# 9 まで、1 ファイル 600 行以内、NED / FRD・SI・ラジアン。
- 物理は 0.01 s の刻み。乱数はミサイル・撒く物ごとのシードで決まる。
- 積む物（1 機）: レーダーのミサイル 4、熱のミサイル 2、フレア 20、チャフ 30、機関砲 511。
- 近接信管: レーダーのミサイルは、先読みした相手の位置まで 1 km 以内のときだけ（半径 12 m）。熱のミサイルは今のまま。
- 試合（`Match`）にはまだ入れない（あとの計画）。ただし `IrConfig.Flares` の既定を 20 にするので、試合のフレアも 20 になる。
- ブランチは `feat/radar-missile`（`develop` から）。終わったら `develop` にマージ。
- Unity の EditMode のテストはこの環境で回せない。Unity 側は `dotnet build FlightSim.csproj` で確かめ、Run All と乗っての確認は本人に頼む。

## 設計者の判断（この計画で決めたこと）
- キー: レーダー／熱のミサイルの切り替えは **N**、標的機のチャフは **H**、標的機を 20 km 先に置くのは **K**（今使っていないキー）。標的機の動きの切り替え（T）は、まっすぐ → 右急旋回 → まっすぐ → 左急旋回 → **ノッチ** → まっすぐ … にする。
- 標的機のノッチ: 撃った機体（自分）から見て、真横（左右の近い方）の向きに旋回して、高度と速さを保つ。
- ノイズ: データリンクで教える位置に、距離 × 0.003（10 km で 30 m、1 標準偏差）のノイズを、0.5 s ごとに引き直す。
- 反射の選び方: 視野の中の候補（機体とチャフ）それぞれについて「先読みした位置からの距離 / 200 m」と「近づく速さの差 / 30 m/s」の 2 乗の和を出し、それが 1 より小さいものだけを候補にする（門）。候補の中から、強さ（機体 1、チャフは時間で変わる）に比例した確率で 1 つ選ぶ。選んだら、それを追い続ける（選び直すのは、追っている物が門から外れたとき）。
- ノッチ: ミサイルが下を見ていて（相手への向きが水平より下）、相手の地面に対する速度のうち、ミサイルから相手への向きの成分が ±25 m/s 以内なら、相手は見えない（候補にならない）。チャフの雲は、止まっていれば同じ理由で見えないが、撒いた直後はまだ速さがあるので見える。

## Review Focus
1. データリンクが途切れた（誰にも見えない）ミサイル → 最後の位置と速度から先を読んで飛び続け、自分のレーダーで探す（Task 2 の `Lost_datalink_flies_to_the_predicted_point`）。
2. 自分のレーダーで探しても何も見つからない → 先読みの位置へ飛び続け、門に入る物が出たら追う。何もないまま時間切れなら落ちる（Task 2 の `Nothing_in_the_gate_keeps_flying_to_the_prediction`）。
3. 撃った機体が、自分のミサイルの門に入る → 撃った機体は候補にしない（Task 2 の `Launcher_is_never_a_candidate`）。
4. 撃つ前に標的機が見えていない、残りが 0 → 撃てない（Task 5 の `Radar_missile_needs_the_target_on_radar`）。
5. Backspace（Reset）→ ミサイル 4・2、フレア 20、チャフ 30 に戻り、飛んでいるミサイルとチャフが消える（Task 5 の `Reset_refills_everything`）。

---

### Task 1: レーダーのミサイルの飛び方と、データリンクでの途中の誘導
**Files:** Modify `Assets/FlightCore/Combat/MissileConfig.cs`（`Aim120()` を足す）、Create `Assets/FlightCore/Combat/RadarMissile.cs`、`Assets/FlightCore/Combat/RadarSeekerConfig.cs`、Test `headless/FlightCore.UnitTests/RadarMissileTests.cs`

**Interfaces:**
- Produces:
  - `public static MissileConfig MissileConfig.Aim120()`: 重さ 152 → 110 kg、推力 16 kN を 3 s、そのあと 5 kN を 8 s まで、直径 0.178 m、最大 40G、`MaxFlightS = 80`、`MinSpeedMps = 150`、`FuzeRadiusM = 12`。ほかは既定のまま。
  - `public sealed class RadarSeekerConfig`: `ActiveRangeM = 15000`、`GimbalRad = 50°`、`GateDistanceM = 200`、`GateDopplerMps = 30`、`NotchMps = 25`、`FuzeEnableRangeM = 1000`、`DatalinkNoisePerM = 0.003`、`DatalinkNoiseIntervalS = 0.5`
  - `public struct DatalinkTrack { public bool Valid; public Vec3 PositionNed; public Vec3 VelocityNed; }`（チームの誰かのレーダーに見えていれば Valid）
  - `public enum RadarMissilePhase { Midcourse, Active }`
  - `public sealed class RadarMissile`: `RadarMissile(MissileConfig config, RadarSeekerConfig seeker, MissileState launch, ulong seed)`、`MissileState State`、`MissileStatus Status`、`RadarMissilePhase Phase`、`Vec3 PredictedTargetNed`、`int TrackedBody`（追っている機体の番号。チャフなら −2、なしなら −1）、`int FuzedIndex`、`void Step(DatalinkTrack track, IReadOnlyList<AirBody> bodies, int launcherIndex, IReadOnlyList<RadarReturn> clutter, IAtmosphere atm, double gravity, double dt)`
  - `public struct RadarReturn { public Vec3 PositionNed; public Vec3 VelocityNed; public double Strength; public int Id; }`（チャフの雲。Task 3 で作る `ChaffDispenser` が出す。この Task では空の一覧でテストする）
- 途中の誘導: `track.Valid` なら、ノイズを足した位置と速度で先読みを更新する。Valid でなければ、最後の先読みを速度で進める。先読みに向けて比例航法（`Guidance.ProportionalNavigation`、重力の分も足す。今の `Missile.Seek` の最後と同じ）。先読みまで `ActiveRangeM` 以下になったら `Phase = Active`。

- [ ] **Step 1: 失敗するテストを書く**
```csharp
Aim120_config_matches_the_spec                // 重さ・推力・最大 G・時間・信管の半径
Datalink_guides_toward_a_straight_target      // 高度 3000 m、30 km 先から 230 m/s で向かってくる相手、Valid の track を毎ステップ → 先読みが相手の 100 m 以内、Phase は 15 km で Active に
Lost_datalink_flies_to_the_predicted_point    // 10 s で track を止める → そのあとも先読みは速度で進み、ミサイルはそこへ向かう（先読みとミサイルの向きの角度 < 5°）
Midcourse_never_fuzes                         // 途中（先読みまで 1 km より遠い）で別の機体がミサイルの 5 m 以内を通る → FuzedIndex == -1、Flying
```
- [ ] **Step 2: 失敗を確かめる** Run: `dotnet test headless/FlightCore.Headless.sln --filter RadarMissileTests` Expected: コンパイルエラー
- [ ] **Step 3: 実装**（`MissileDynamics.Step` をそのまま使う）
- [ ] **Step 4: 確かめる** Run: `dotnet test headless/FlightCore.Headless.sln` Expected: すべて PASS
- [ ] **Step 5: コミット** `feat: add radar missile with datalink midcourse guidance`

### Task 2: 自分のレーダーで探す・ノッチ・近接信管
**Files:** Modify `Assets/FlightCore/Combat/RadarMissile.cs`、Test `headless/FlightCore.UnitTests/RadarSeekerTests.cs`

**Interfaces:**
- Consumes: Task 1 の全部。
- Active のとき: 候補は、視野（ミサイルの速度の向きから `GimbalRad` 以内）の中の、生きている機体（撃った機体を除く。強さ 1）と `clutter`（強さはそのまま）。ノッチの判定（設計者の判断の節）で見えない物は除く。門と選び方は設計者の判断の節のとおり。選んだ物を、ノイズなしの位置と速度で比例航法で追う。追っている物が門から外れたら、選び直す。何も門にないときは、先読みへ飛び続ける。
- 近接信管: ミサイルが先読みの位置まで `FuzeEnableRangeM` 以内のときだけ、撃った機体以外の生きている機体で、今の熱のミサイルと同じ判定（通り過ぎ・半径）。確率は `Guidance.KillProbability`。

- [ ] **Step 1: 失敗するテストを書く**
```csharp
Active_seeker_locks_the_target_and_hits           // 向かってくる相手に Active で当たる（Hit か Missed、FuzedIndex == 相手）
Launcher_is_never_a_candidate                     // 撃った機体を、先読みの位置のすぐそばに置く → TrackedBody != 撃った機体
Nothing_in_the_gate_keeps_flying_to_the_prediction // 先読みの位置から 2 km 離れた所にだけ機体 → TrackedBody == -1、Flying のまま先読みへ
Notch_hides_a_target_from_a_look_down_seeker      // ミサイルが上、相手が下で、相手がミサイルから見て真横に飛ぶ → 見えない（TrackedBody == -1）。同じ相手が向かってくる → 見える
Notch_does_not_work_against_a_look_up_seeker      // ミサイルが下、相手が上で真横 → 見える
A_friend_close_to_the_target_is_picked_now_and_then // 相手のすぐ横 100 m に仲間（同じ速さ）。シード 1〜300 で撃って、仲間を選んだ回数が 1 回以上・150 回未満
A_friend_far_from_the_target_is_never_picked      // 仲間を 2 km 横 → シード 1〜100 で 0 回
Fuze_works_near_the_target_even_on_a_friend       // 先読みの 1 km 以内で仲間が 5 m 以内を通る → FuzedIndex == 仲間
```
- [ ] **Step 2: 失敗を確かめる** → **Step 3: 実装** → **Step 4: `dotnet test headless/FlightCore.Headless.sln` すべて PASS**
- [ ] **Step 5: コミット** `feat: add radar missile terminal seeker with notch and friendly confusion`

### Task 3: チャフ
**Files:** Create `Assets/FlightCore/Combat/ChaffDispenser.cs`（`ChaffConfig` も同じファイル）、Modify `Assets/FlightCore/Combat/IrConfig.cs`（`Flares = 20`）、Test `headless/FlightCore.UnitTests/ChaffTests.cs`

**Interfaces:**
- Produces:
  - `public sealed class ChaffConfig`: `Chaff = 30`、`BundlesPerSalvo = 1`、`SalvosPerPress = 2`、`PressSalvoIntervalS = 0.3`、`SalvoIntervalS = 0.5`（押し続けたとき）、`DragTauS = 0.3`（1 s でほぼ止まる）、`PeakStrength = 3.0`、`BloomS = 0.3`、`LifeS = 4.0`、`EjectMps = 10`
  - `public sealed class ChaffDispenser`: `ChaffDispenser(ChaffConfig c, ulong seed = 1)`、`int Left`、`IReadOnlyList<RadarReturn> Clouds`、`void Step(bool held, in AircraftState aircraft, double dt)`、`void Reset()`。押し方は `FlareDispenser` と同じ（押した瞬間に 1 組、0.3 s 後にもう 1 組、押し続けると 0.5 s ごと）。強さは、0 から `BloomS` で `PeakStrength` まで直線で上がり、`LifeS` で 0 まで直線で下がる。
- 熱のミサイルの数を今の試し撃ちでも変えるのは Task 5。この Task では `IrConfig.Flares` の既定だけ 20 にする（今のテストで 32 を前提にしているものは 20 に直す）。

- [ ] **Step 1: 失敗するテストを書く**
```csharp
One_press_drops_two_bundles_0_3_s_apart      // Left 30 → 28、2 つ目は 0.3 s 後
Clouds_stop_within_about_a_second            // 1 s 後の雲の速さ < 撒いたときの 5%
Strength_blooms_then_fades                   // 0.3 s で 3.0、2 s で 0 より大きく 3 より小さい、4 s で消える
Chaff_alone_does_not_fool_a_radar_missile    // 向かってくる相手がチャフを撒く（ノッチなし）→ TrackedBody は相手のまま（シード 1〜50 で全部）
Chaff_with_a_notch_fools_it                  // 相手がノッチしながら撒く → シード 1〜50 で、チャフ（TrackedBody == -2）に向かう回数が半分以上
Flares_default_to_20                         // new IrConfig().Flares == 20
```
- [ ] **Step 2: 失敗を確かめる** → **Step 3: 実装** → **Step 4: `dotnet test headless/FlightCore.Headless.sln` すべて PASS**
- [ ] **Step 5: コミット** `feat: add chaff and cut flares to 20`

### Task 4: 4 つの避け方と届く距離を確かめる
**Files:** Create `headless/FlightCore.UnitTests/RadarMissileEvasionTests.cs`、`docs/validation/radar-missile.md`

**Interfaces:**
- Consumes: Task 1〜3。相手は `FlightSession`（F-16、オートパイロット、試合用の上限）で飛ばす（今の `EvasionTests` と同じやり方）。データリンクは毎ステップ、相手の本当の位置（ノイズは `RadarMissile` の中で足す）。

- [ ] **Step 1: テストを書く**
```csharp
Head_on_shot_reaches_at_least_25_km          // 高度 3000 m、両方 230 m/s、向かい合い 25 km で撃つ → Hit か Missed（近接信管が働く）
Running_away_defeats_a_long_shot             // 25 km で撃たれてすぐ 180° 向きを変えて逃げる → 当たらない（Expired）
Notching_defeats_a_look_down_shot            // 撃つ側 6000 m、相手 2000 m。相手が撃たれて真横に旋回 → 自分のレーダーで探す段で見失い、当たらない
Notch_plus_chaff_is_stronger_than_notch_alone // 同じ条件をシード 1〜30 で、ノッチだけ・ノッチ+チャフの当たった数を比べる → ノッチ+チャフの方が少ない
Last_ditch_break_makes_some_close_shots_miss // 4 km で撃たれ、残り 2 s で 9G の急旋回 → シード 1〜30 で、急旋回なしより当たる数が少ない
```
- [ ] **Step 2: 走らせる** Run: `dotnet test headless/FlightCore.Headless.sln --filter RadarMissileEvasionTests` Expected: PASS。通らなければ、数値（推力・ノッチの幅・チャフの強さ・門）を設計書の範囲で直し、何をなぜ変えたかを `docs/validation/radar-missile.md` に書く。どう直しても通らないときは止めて本人と相談する。
- [ ] **Step 3: 届く距離を測って記録する**（テストの中で二分探索、または一時的なテストで）高度 3000 m・マッハ 0.7 で、向かい合い（まっすぐ飛ぶ相手）と、逃げる相手（撃った瞬間に後ろを向いている相手）それぞれの、当たる最大の距離を `docs/validation/radar-missile.md` に書く。
- [ ] **Step 4: コミット** `test: check radar missile evasion and record its range`

### Task 5: 試し撃ち（WeaponsRange）に積む
**Files:** Modify `Assets/FlightSim/WeaponsRange.cs`（600 行を越えそうなら、レーダーのミサイルの部分を `WeaponsRangeRadar.cs` に分ける）、Test `Assets/FlightCore.Tests/WeaponsRangeTests.cs`（Unity。本人が Run All）

**Interfaces:**
- Produces（`WeaponsRange`）:
  - `public const int RadarMissileCount = 4;`、`MissileCount` を 2 に、`public enum MissileKind { Radar, Infrared }`、`public MissileKind Selected { get; }`、`public void SelectNextMissile()`、`public int RadarMissilesLeft { get; }`
  - `public bool OnRadar { get; }`: 標的機が生きていて、自分の機首から左右 ±60°・上下 ±30°、40 km 以内。
  - `FireMissile()`: `Selected == Radar` なら、`OnRadar` で残りがあるときだけ撃つ。毎ステップ、`OnRadar` なら標的機の位置と速度を `DatalinkTrack` で教える。
  - `public IReadOnlyList<RadarMissile> RadarMissiles { get; }`、`public ChaffDispenser TargetChaff { get; }`、`public bool DropChaff { get; set; }`
  - `TargetManeuver` に `Notch` を足す（T の順番は設計者の判断の節）。`public void PlaceTargetFar()`: 20 km 先に、向かい合わせで置く。
  - `Reset()`: ミサイル 4・2、フレア 20、チャフ 30 に戻し、飛んでいる物を消す。

- [ ] **Step 1: 失敗するテストを書く**（Unity の NUnit。今の `WeaponsRangeTests` の作り方を使う）
```csharp
Radar_missile_needs_the_target_on_radar       // 標的機を機首から 90° 横に置く → 撃てない（RadarMissilesLeft 4 のまま）。正面 10 km → 撃てる（3 に）
Radar_missile_hits_a_straight_target_far_away // PlaceTargetFar → 撃って 60 s 以内に標的機が落ちる（シード 1）
Selecting_switches_between_the_two_kinds     // SelectNextMissile → Infrared、もう一度 → Radar
Notch_maneuver_turns_the_target_side_on      // Notch にして 10 s → 自分から標的機への向きと標的機の速度の角度が 90° ± 15°
Reset_refills_everything                     // 撃って撒いたあと Reset → 4・2・20・30、飛んでいる物 0
```
- [ ] **Step 2: コンパイルを確かめる** Run: `dotnet build FlightSim.csproj -o "$TMP/ub2"` Expected: `0 エラー`（新しいファイルは、古い csproj に手で足してよい）
- [ ] **Step 3: 実装** → **Step 4: もう一度コンパイル** Expected: `0 エラー`。`dotnet test headless/FlightCore.Headless.sln` すべて PASS
- [ ] **Step 5: コミット** `feat: carry radar missiles and chaff in the weapons range`

### Task 6: キー・表示・説明書
**Files:** Modify `Assets/FlightSim/Input/FlightControls.inputactions`（N・H・K）、`Assets/FlightSim/PilotInput.cs`、`Assets/FlightSim/FlightSimRunner.cs`、`Assets/FlightSim/WeaponsRangeView.cs`（レーダーのミサイルの見た目と軌跡、チャフの雲の見た目）、`Assets/FlightSim/Editor/FlightTestSceneBuilder.cs`（必要なら）、`docs/notes/flight-test-manual.md`

- [ ] **Step 1: 入力を足す**: `PilotInput` に `SelectMissilePressed`（N）、`DropChaffHeld`（H）、`PlaceTargetFarPressed`（K）。`FlightSimRunner.ApplyControls` で `WeaponsRange` に渡す。
- [ ] **Step 2: 表示を足す**: 左上の一覧に「Missile: RADAR 4 / IR 2」（選んでいる方を目立たせる）、「Radar: ON TARGET / --」、標的機のチャフの残り。レーダーのミサイルは熱のミサイルと違う色の軌跡、チャフの雲は小さな灰色の点（強さで大きさを変える）。
- [ ] **Step 3: 説明書を直す**: 武器の試し撃ちの表に N・H・K、T の順番（ノッチ）、積む数（ミサイル 4・2、フレア 20、チャフ 30）、レーダーで見える範囲、4 つの避け方の説明を足す。
- [ ] **Step 4: 確かめる** Run: `dotnet build FlightSim.csproj -o "$TMP/ub2"` Expected: `0 エラー`。Run: `dotnet test headless/FlightCore.Headless.sln` Expected: すべて PASS。Run: `validation/.venv/Scripts/python.exe -m pytest validation/tests -q` Expected: 48 passed
- [ ] **Step 5: コミット** `feat: add radar missile and chaff controls to the manual scene`。本人に、メニュー FlightSim → Build FlightTest Scene でシーンを作り直してもらい、EditMode の Run All と、乗っての確認（K で 20 km 先に置いてレーダーのミサイルを撃つ、T でノッチ・H でチャフにして外れるか）を頼む。よければ `develop` にマージ。
