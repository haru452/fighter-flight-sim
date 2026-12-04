# シーカーの雑音とフレア（明るさの重心） 実装計画

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** ミサイルのシーカーに雑音と「視野の中の明るさの重心を追う」仕組みを入れ、標的機が G キーでフレアを撒けるようにして、急旋回とフレアのタイミング・向きで当たる・外れるが物理から決まるようにする。

**Architecture:** 赤外線の部分（機体の向きによる明るさ、フレア、撒く装置）は `Assets/FlightCore/Combat/` の新しいファイルに置く。`Missile` は新しい `Step` の形で「明るいもの（`IrSource`）の一覧」を受け取り、視野の中の重心を追う。今の `Step` の形は残し、雑音 0・フレアなしなら今と同じ指示を出す。`WeaponsRange` が標的機のフレアを進め、Unity 側は入力（G）と表示だけ。

**Tech Stack:** Unity 6（6000.6.11f1）、C# 9、.NET 8、xUnit、NUnit（EditMode）、Python 3.14（`validation/.venv`）、pandas、matplotlib、pytest

**Spec:** `docs/superpowers/specs/2026-12-04-flares-seeker-noise-design.md`（前提: `docs/superpowers/specs/2026-12-04-weapons-test-design.md`、前の計画 `docs/superpowers/plans/2026-12-04-weapons-test.md`）

## Global Constraints

- `FlightCore` は `UnityEngine` を使わない。double、C# 9 まで、1 ファイル 600 行以内、NED / FRD・SI・ラジアン
- 乱数は `SeededRandom`。`System.Random` は使わない
- 武器・フレアは自分の機体と同じ 0.01 s の刻みで進める
- 飛行機の空力・運動方程式は変えない。ミサイルの最大 G・ロケットも変えない
- 数値は架空。出典・理由をコメントと `docs/validation/weapons.md` に書く
- シーカーの雑音: 標準偏差 約 2 mrad（2 軸）、1 次の遅れでなめらかにする
- 機体の明るさ: 後ろ（0°）1.0、真横（90°）0.4、正面（180°）0.15、間は直線
- フレア: 30 発、G を押すと 2 発、押し続けると 0.5 秒ごとに 2 発。約 0.1 秒で機体の後ろ向きの約 2 倍、約 4 秒で燃え尽きる。約 1 秒で速さが半分。当たり判定なし
- シーカーの視野 ±2.5°。見える角度 ±40°・追える角速度 30°/s はそのまま。機体の分が半分を下回ったら「だまされた」
- キー: G（フレア）。T・Space・M・Backspace はそのまま
- ブランチは `feat/weapons-test`。コミットは `feat:` / `fix:` / `docs:` / `refactor:` ＋英語。**push はしない**（本人がする）

## Review Focus

1. **G を押し続けて撃ち尽くす**: 0 発で止まり、負にならない → Task 1 の `Dispenser_stops_at_zero`
2. **フレアが燃え尽きて視野が空になる / 距離がほぼ 0**: 例外や NaN にならず、`Guided == false`（LOST）になる → Task 2 の `Empty_field_of_view_loses_track_without_nan`、`Noise_near_zero_range_is_finite`
3. **フレアが飛んでいる間に標的機が撃墜・出し直し、または Backspace**: 撃墜ではフレアは燃え続けてよい。Backspace ではフレアも消えて 30 発に戻る。出し直した機体は、前のミサイルに追われない（前の計画どおり） → Task 4 の `Reset_clears_flares_and_refills`
4. **雑音 0・フレアなし**: 今までのテスト（Zarchan の例など）が、値を変えずにそのまま通る → Task 2 の Step 4（既存のテスト全部）
5. **同じシード**: 雑音とフレアを入れても、同じシードなら同じ結果（.NET と Mono で同じ） → Task 3 の `Same_seed_same_outcome_with_flares`

---

## ファイル構成

| ファイル | 役割 |
|---|---|
| `Assets/FlightCore/Combat/IrConfig.cs` | 機体の明るさの表、フレアの数値（出典・理由のコメント） |
| `Assets/FlightCore/Combat/Infrared.cs` | `IrSource`、機体の明るさ（向き）、フレアの明るさ（時間） |
| `Assets/FlightCore/Combat/FlareDispenser.cs` | フレアの状態と、撒く装置 |
| `Assets/FlightCore/Combat/Missile.cs`、`Guidance.cs`、`MissileConfig.cs` | シーカー（重心・雑音・だまされた）を足す |
| `Assets/FlightSim/WeaponsRange.cs`、`WeaponsRangeView.cs`、`FlightSimRunner.cs`、`PilotInput.cs`、`Input/FlightControls.inputactions` | G キー、フレアの表示、HUD |
| `headless/FlightCore.Cli/WeaponsReport.cs`、`validation/weapons_plots.py` | 撒くタイミングと外れる割合のグラフ |

---

### Task 1: 赤外線の明るさとフレア

**Files:**
- Create: `Assets/FlightCore/Combat/IrConfig.cs`、`Infrared.cs`、`FlareDispenser.cs`
- Test: `headless/FlightCore.UnitTests/FlareTests.cs`

**Interfaces:**
- Produces:
  - `sealed class IrConfig { double[] AspectDeg = {0, 90, 180}; double[] AspectIntensity = {1.0, 0.4, 0.15}; double FlarePeak = 2.0; double FlareRiseS = 0.1; double FlareHoldEndS = 3.0; double FlareBurnOutS = 4.0; double FlareDragTauS = 1.0 / ln 2 /* 約 1.44 s で 1/e、1 s で半分 */; double FlareEjectDownMps = 15; double FlareEjectSideMps = 10; int Flares = 30; int FlaresPerSalvo = 2; double SalvoIntervalS = 0.5; }`
  - `struct IrSource { Vec3 PositionNed; Vec3 VelocityNed; double Intensity; bool IsTarget; }`
  - `static class Infrared { static double AircraftIntensity(IrConfig c, Vec3 tailDirNed, Vec3 targetToMissileNed); /* 2 つのなす角で表を引く */ static double FlareIntensity(IrConfig c, double ageS); /* 0→Peak を RiseS で直線、HoldEndS まで Peak、BurnOutS で 0 まで直線、その後 0 */ }`
  - `struct Flare { Vec3 PositionNed; Vec3 VelocityNed; double AgeS; }`
  - `sealed class FlareDispenser { FlareDispenser(IrConfig c); int Left { get; } IReadOnlyList<Flare> Flares { get; } void Step(bool held, in AircraftState target, double gravity, double dt); void Reset(); }`
  - 撒き方: 押した最初のステップで 1 組（2 発）、押し続けると `SalvoIntervalS` ごとに 1 組。離すと次に押した最初のステップでまた 1 組。1 組の 2 発は左右に `FlareEjectSideMps`、どちらも下に `FlareEjectDownMps`（機体の軸で）押し出す。速度は機体の速度＋押し出し。動き: 速度に `exp(−dt/FlareDragTauS)`、重力を足す。`BurnOutS` を過ぎたものは消す

- [ ] **Step 1: 失敗するテストを書く**
  - `Aircraft_is_brightest_from_behind`: 後ろ 1.0、真横 0.4、正面 0.15、45° で 0.7（± 1e-9）
  - `Flare_intensity_rises_holds_and_burns_out`: 0 s で 0、0.05 s で 1.0、1 s で 2.0、3.5 s で 1.0、4 s 以降 0
  - `Flare_loses_half_its_speed_in_one_second`: 押し出しなし・重力 0 で、1 s 後の速さが 0.5 倍（± 1%）
  - `Holding_drops_a_pair_every_half_second`: 押し続けて 1.0 s（dt 0.01）→ 6 発（0、0.5、1.0 s の 3 組）、`Left == 24`
  - `Pair_goes_left_and_right_and_down`: 1 組の 2 発の横の速度が逆向き、どちらも機体より下向き
  - `Dispenser_stops_at_zero`: 20 秒押し続ける → `Left == 0`、出た数は 30
  - `Reset_refills_and_clears`
- [ ] **Step 2:** `dotnet test headless/FlightCore.Headless.sln --filter FlareTests` → コンパイルで失敗
- [ ] **Step 3:** 実装する
- [ ] **Step 4:** `dotnet test headless/FlightCore.Headless.sln` → 全部 PASS
- [ ] **Step 5:** コミット `feat: add aircraft infrared signature and flare dispenser`

---

### Task 2: シーカー（雑音・明るさの重心・だまされた）

**Files:**
- Modify: `Assets/FlightCore/Combat/MissileConfig.cs`、`Missile.cs`、`Guidance.cs`
- Modify (test): `headless/FlightCore.UnitTests/MissileGuidanceTests.cs`（`Ideal()` に `SeekerNoiseRad = 0`）
- Test: `headless/FlightCore.UnitTests/SeekerTests.cs`

**Interfaces:**
- Consumes: Task 1 の `IrConfig`、`IrSource`、`Infrared.AircraftIntensity`
- Produces:
  - `MissileConfig` に `double SeekerFovRad = 2.5°; double SeekerNoiseRad = 0.002; double SeekerNoiseTauS = 0.1; IrConfig Ir = new IrConfig();`
  - `Missile` に `bool Decoyed { get; }`（一度でも機体の分が半分を下回ったら true のまま）、`Vec3 AimPointNed { get; }`（いま追っている重心、表示用）
  - 新しい形: `void Step(Vec3 targetBeforeNed, Vec3 targetAfterNed, Vec3 targetVelNed, Vec3 targetTailDirNed, bool targetAlive, IReadOnlyList<IrSource> decoys, IAtmosphere atm, double gravity, double dt)`
  - 今の形 `Step(before, after, vel, alive, atm, g, dt)` は残す。中身は新しい形を、尾の向き = −速度の向き、`decoys` = 空で呼ぶ
- 決めごと:
  - シーカーは見ている方向（発射のとき、機体への方向）を持つ。視野（見ている方向から `SeekerFovRad` 以内）の源（機体は `targetAlive` のときだけ、明るさは `Infrared.AircraftIntensity`。フレアは `decoys`）について、明るさで重みを付けた位置と速度の平均を「重心」とする。比例航法・見える角度・追える角速度は、今の機体の代わりに重心に対して使う。見ている方向は重心の方向に置き換える
  - 視野が空、または重みの合計が 0 なら `Guided = false`（ずっと）
  - 雑音: 視線に直交する 2 軸に、ステップごとに標準偏差 `SeekerNoiseRad` の角度を引き（ミサイルの `SeededRandom`）、時定数 `SeekerNoiseTauS` の 1 次の遅れでなめらかにする。なめらかにした角度の変わる速さ（÷dt）を、視線の角速度に足す。`SeekerNoiseRad == 0` なら何も足さない
  - **雑音 0・decoys 空なら、指示は今の `Guidance.ProportionalNavigation` と同じ値**（既存のテストが値を変えずに通る）
  - 近接信管は今のまま、機体にだけ反応する

- [ ] **Step 1: 失敗するテストを書く**（`SeekerTests.cs`。重力 0、`MissileConfig` の推力・抵抗は今のまま、ミサイルは止まった的に向けて撃つ）
  - `Without_noise_or_flares_command_matches_pn`: `SeekerNoiseRad = 0` で、新しい形と今の形で、10 ステップの `LateralAccelNed` が一致（1e-9）
  - `Centroid_is_intensity_weighted`: 機体（後ろから、明るさ 1.0）と、視野の中で横に 20 m 離れた明るさ 2.0 の源 → `AimPointNed` が機体から源の方向に 13.33 m（± 0.01）
  - `Source_outside_fov_is_ignored`: 視野の外（5°）の明るい源 → `AimPointNed` は機体の位置、`Decoyed == false`
  - `Brighter_decoy_marks_decoyed`: 機体の 2 倍の源が視野の中 → `Decoyed == true`
  - `Empty_field_of_view_loses_track_without_nan`: 機体を `targetAlive == false`、源も燃え尽きた → `Guided == false`、位置・速度に NaN なし、30 秒以内に `Expired`
  - `Noise_near_zero_range_is_finite`: 雑音あり、距離 0.5 m で 1 ステップ → 指示が有限
  - `Noise_spreads_the_line_of_sight_rate`: 止まった的を正面に、雑音あり 1000 ステップ → 指示の横加速度の標準偏差が 0 より大きく、平均はほぼ 0
- [ ] **Step 2:** 失敗を確かめる
- [ ] **Step 3:** 実装する（`Missile.cs` が 600 行を超えそうなら、シーカーを `Seeker.cs` に分ける）
- [ ] **Step 4:** `dotnet test headless/FlightCore.Headless.sln` → 全部 PASS（`MissileGuidanceTests` の値はそのまま）
- [ ] **Step 5:** コミット `feat: add seeker noise and intensity-centroid tracking`

---

### Task 3: 逃げ方ごとの結果を確かめる（統計のテスト）

**Files:**
- Test: `headless/FlightCore.UnitTests/EvasionTests.cs`
- Modify（必要なときだけ）: `IrConfig.cs`、`MissileConfig.cs` の雑音の値

**Interfaces:**
- Consumes: Task 1・2
- 場面（テストの中の簡単な的。F-16 は使わない）: 高度 3000 m、的は 150 m/s で水平。ミサイルは標準の `MissileConfig`、的の速度方向に 250 m/s で、的から 2 km 離れた点から撃つ。的は「まっすぐ」か「4G の水平旋回（撃って `breakAtS` 秒後から）」。フレアは `FlareDispenser` に、残り時間（距離 ÷ 近づく速さ）が `flareTgoS` 以下になってから押し続ける。各 200 シード（ミサイルのシード 1〜200）。「外れ」= `ClosestM > 3 m`

- [ ] **Step 1: 失敗するテストを書く**
  - `Straight_target_is_mostly_hit`: 後ろから、まっすぐ、フレアなし → 外れ ≤ 20%
  - `Break_alone_misses_more_than_straight`: 後ろから、残り 1.5 s で 4G 旋回 → 外れの割合がまっすぐより大きい
  - `Break_with_late_flares_misses_much_more`: 残り 1.5 s で旋回＋フレア → 旋回だけより外れが 30 ポイント以上多い
  - `Early_flares_work_worse_than_late`: フレアを残り 6 s（燃え尽きる前に遠くで撒く）→ 残り 1.5 s より外れが少ない
  - `Flares_work_better_head_on`: 正面から（ミサイルを的の前方 2 km から的に向けて撃つ）と後ろからで、同じ旋回＋フレア → 正面のほうが外れが多い
  - `Same_seed_same_outcome_with_flares`: 同じシードで 2 回 → `ClosestM` が一致
- [ ] **Step 2:** 失敗を確かめる（Task 2 まででコンパイルは通るので、数値で失敗するか、まだ通るかを記録する。通ってしまったテストは、そのテストが何を確かめているかを ledger に書く）
- [ ] **Step 3:** 合わないときは、設計書の範囲で `IrConfig` と雑音の値だけを調整する（雑音 1〜4 mrad、フレアの明るさ 1.5〜3 倍、視野 2〜4°）。範囲内で合わないなら、テストのしきい値を実測に合わせ、理由と数値を ledger の `Ruling:` と `weapons.md` に書く。物理の向き（旋回＋遅いフレアが一番効く、正面のほうが効く）が逆になったら止めて本人に聞く
- [ ] **Step 4:** `dotnet test headless/FlightCore.Headless.sln` → 全部 PASS
- [ ] **Step 5:** コミット `feat: tune flare and seeker noise against evasion tests`

---

### Task 4: 手動のシーンに入れる（G キー・表示・HUD）

**Files:**
- Modify: `Assets/FlightSim/WeaponsRange.cs`、`WeaponsRangeView.cs`、`FlightSimRunner.cs`、`PilotInput.cs`、`Input/FlightControls.inputactions`（Flight の map に `DropFlares`、`<Keyboard>/g`）
- Test: `Assets/FlightCore.Tests/WeaponsRangeTests.cs`（前の計画と同じく、scratch の .NET NUnit で回し、Unity の DLL でコンパイルを確かめる）

**Interfaces:**
- Consumes: Task 1〜2
- Produces:
  - `WeaponsRange`: `FlareDispenser TargetFlares { get; }`、`bool DropFlares { get; set; }`（押している間 true）。`OnPlayerStepped` の順番: 標的機 → フレア（標的機が生きている間だけ撒く。撃墜後も燃えているものは進める）→ 機関砲 → ミサイル（新しい `Step` の形、尾の向き = 標的機の機体 −x 軸の NED、`decoys` = 燃えているフレアの `IrSource`）。`Reset()` でフレアも `Reset()`、`DropFlares = false`
  - `PilotInput.DropFlaresHeld`（G を押している間）。runner が毎フレーム `Range.DropFlares` に渡す
  - 表示: フレアは明るい点（白〜橙の短い線）と短い TrailRenderer。HUD の左上に `FLR 30` を足す（`GUN 511  MSL 2  FLR 30  Target: …`）。ミサイルの行: 飛んでいて `Decoyed` なら `DECOYED`、終わって `Decoyed` なら `MISS x m (decoyed)`。KeyHelp に `G flares`

- [ ] **Step 1: 失敗するテストを書く**
  - `Holding_G_drops_target_flares`: `DropFlares = true` で 1 秒 → `TargetFlares.Flares.Count == 6`、`Left == 24`
  - `Reset_clears_flares_and_refills`: 撒いたあと `player.Reset(); range.Reset();` → 0 発、30 発、`DropFlares == false`
  - `Flares_can_decoy_a_missile`: 前方 1.5 km の標的機に LOCK して撃ち、残り約 1.5 s で T と G → 20 シード（`WeaponsRange` の seed 1〜20）のうち 1 回以上 `Decoyed`
- [ ] **Step 2:** scratch で失敗を確かめる
- [ ] **Step 3:** 実装する
- [ ] **Step 4:** scratch の NUnit で全部 PASS、Unity の csproj（一時的な `*.check.csproj`）でコンパイルが通る
- [ ] **Step 5:** コミット `feat: add target flares on the G key to the manual scene`

---

### Task 5: 検証のグラフと文書

**Files:**
- Modify: `headless/FlightCore.Cli/WeaponsReport.cs`（`flare_timing.csv` を足す）、`validation/weapons_plots.py`（`<prefix>_flares.png`）、`validation/tests/test_weapons_report.py`、`docs/validation/weapons.md`、`docs/notes/flight-test-manual.md`、`README.md`、`docs/notes/next-steps.md`

**Interfaces:**
- `flare_timing.csv`: 列 `flare_tgo_s,miss_rear,miss_head,miss_rear_break_only`（`flare_tgo_s` = 0.5〜6.0 s を 0.5 刻み。値は Task 3 の場面で 200 シードの外れの割合 0〜1）

- [ ] **Step 1: 失敗するテストを書く**: CSV ができて列が上のとおり、`miss_head` の最大 ≥ `miss_rear` の最大、`weapons_plots.py` が `weapons_flares.png` を足して 4 枚書く（前のテストの PNG の一覧を直す）
- [ ] **Step 2:** 失敗を確かめる
- [ ] **Step 3:** 実装する。グラフを `docs/validation/img/` に書く
- [ ] **Step 4:** `validation/.venv/Scripts/python.exe -m pytest validation/tests` と `dotnet test headless/FlightCore.Headless.sln` → 全部 PASS
- [ ] **Step 5:** 文書: `weapons.md` に数値と理由・グラフ・分かったこと、手順書に G キーとチェックリスト（G で撒ける、遅く撒くと DECOYED が出やすい、Backspace で 30 発）、README と next-steps（テストの数）
- [ ] **Step 6:** コミット `feat: add flare timing report and docs`（文書だけの部分も含めて 1 つでよい）
