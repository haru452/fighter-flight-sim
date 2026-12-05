# 段階 3-3: 3 対 3 の試合（headless）と速さの測定 実装計画

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 6 機（青 3・赤 3）の試合を headless で決まった順番で回し、勝ち負けと各機の記録を CSV に出し、1 試合の速さを測る。

**Architecture:** 機関砲とミサイルを「狙った 1 機」から「全機」に広げる（味方にも当たる）。試合（`Match`）は、機体ごとに `FlightSession`（試合用のオートパイロットの上限・SAS）、人の体のモデル、機関砲、フレア、ミサイルを持つ `Combatant` を並べ、0.01 s ごとに決まった順で進める。操る人は `IPilot` で、0.5 s ごとに指示を出す。

**Tech Stack:** C# 9、.NET 8、xUnit（headless）

**Spec:** `docs/superpowers/specs/2026-12-04-stage3-combat-design.md` の 3（制約）・5・6.2（A-LOC と気絶の扱い）・6.3・6.8。見え方（6.3a）とミサイルの警告は、次の計画（段階 3-4）で作る。

## Global Constraints
- `FlightCore` は `UnityEngine` を使わない、double、C# 9 まで、1 ファイル 600 行以内、NED / FRD・SI・ラジアン。
- 物理は 0.01 s の刻み。全機・全弾・全ミサイル・全フレアを、同じ刻みで、決まった順番に進める（フレームの長さで結果が変わらない）。
- 乱数はすべて、試合のシードから決まる。
- 1 機あたり、ミサイル 6 発、フレア 32 発、機関砲 511 発（今の `GunConfig`・`IrConfig` の既定値）。
- 機関砲の弾とミサイルは味方にも当たる。
- 始まり方: 両チームの先頭機が 20 km 離れて向かい合う。高度 3000 m ± 300 m、速さ 230 m/s ± 5 m/s、向き ± 5°、位置 ± 500 m。各チームは V 字の隊形で始まる。
- 終わり方: 片方のチームが全機いなくなったら残ったチームの勝ち。180 秒で時間切れ（引き分け）。いなくなる理由: 機関砲の弾が 10 発当たる、ミサイルの近接信管、墜落（高度 0 m 以下）、空域の外（中心から水平に 40 km より外、または高度 15 km より上）。
- A-LOC の AI は、オートパイロットへの指示が止まり、前の指示のまま飛ぶ。
- 1 試合（6 機・180 秒）が実時間の 10 倍より遅ければ、止めて本人と相談する。
- ブランチは `feat/combat-core`（`develop` から）。終わったら `develop` にマージする。
- Unity の EditMode のテストはこの環境で回せない。Unity 側のコンパイルは `dotnet build FlightSim.csproj` で確かめる（古い csproj は、新しいファイルを手で足してよい。git に入っていない）。

## 設計者の判断（この計画で決めたこと）
- **隊形**: 先頭機の後ろ 300 m・左右 300 m に 2 番機・3 番機（V 字）。ずらし（位置・向き・高度・速さ）はチームごとに 1 つ引き、隊形はくずさない。
- **気絶（G-LOC）の AI**: 操縦桿を離したのと同じにする。指示は「1G・今のロール角・今の速さ」（`AutopilotCommand.InnerLoop(1.0, 今の φ, 今の TAS)`）。G が下がるので、15 秒で目が覚める（レビューで「9G の指示のまま気絶すると目が覚めない」と指摘された件の答え）。A-LOC・気絶の間は、撃つ・撒くもできない。
- **人が乗っていない機体**（`Manned = false`、段階 6 の支援機）: 人の体のモデルを持たず、操縦できなくならない。
- **データ範囲外の時間**: 迎え角・横滑り角が表の外（`FlightFlags.AeroOutOfRange`）か、マッハ 0.8 より上。マッハ 0.6〜0.8 にいた時間は別に数える。
- **撃墜の数え方**: とどめを刺した機体（機関砲なら 10 発目を当てた機体、ミサイルなら撃った機体）に 1。味方を落としたときは `TeamKills` に数え、`Kills` には入れない。墜落・空域の外は誰の撃墜でもない。
- **いなくなった機体**: それ以上進めず、弾・ミサイルも当たらない。その機体がすでに撃った弾とミサイルは飛び続け、当たれば数える。
- **同じステップで両チームが全滅**したら引き分け。
- この計画の操る人は、試しと速さの測定用の 2 つだけ: まっすぐ飛ぶ（`StraightPilot`）と、シードで決まる乱暴な指示（`RandomPilot`）。規則の AI は段階 3-5 の計画で作る。
- ミサイルで狙えるのは、生きている敵ならどれでもよい（見えている敵だけにするのは段階 3-4）。

## このあとの計画に回すこと（レビューで出た小さな点）
- 画面の暗さと AI の見える範囲の段階をそろえる → 段階 3-4（見え方）。
- −2G に押す指示で −4.47G まで行き過ぎる（もとからある） → 段階 3-5（規則の AI。AI が押す動きを使い始める前に直す）。

## Review Focus
1. 同じステップで、両チームの最後の機体がいなくなる（相打ち）→ 引き分けになり、どちらの勝ちにもならない（Task 4 の `Last_aircraft_of_both_teams_lost_in_one_step_is_a_draw`）。
2. 狙った敵がいなくなったミサイル → 誘導をやめて飛び続け、近くを通る別の機体（味方でも）で近接信管が働く（Task 2 の `Missile_fuzes_on_a_friendly_that_crosses_its_path`）。
3. A-LOC の AI → 前の指示のまま飛び、撃てない。気絶の AI → 1G に戻って 15 秒で目が覚める（Task 4 の `Aloc_keeps_the_last_command_and_holds_fire`、`Gloc_ai_lets_go_and_wakes_up`）。
4. 同じシードなら同じ CSV、違うシードなら始まりがずれる（Task 5 の `Same_seed_same_csv`、Task 3 の `Different_seeds_jitter_the_start`）。
5. いなくなった機体 → それ以上進まず当たらない。その機体の撃った弾は当たる（Task 4 の `Removed_aircraft_is_not_hit_but_its_rounds_still_count`）。

---

### Task 1: 機関砲の弾が全機に当たる
**Files:** Modify `Assets/FlightCore/Combat/Gun.cs`、Test `headless/FlightCore.UnitTests/GunTests.cs`

**Interfaces:**
- Produces:
  - `public struct GunTarget { public Vec3 BeforeNed; public Vec3 AfterNed; public bool Alive; }`（`Gun.cs` に置く）
  - `public void Gun.Step(bool trigger, in AircraftState shooter, IReadOnlyList<GunTarget> targets, int[] hits, double gravity, double dt)`: `hits` は `targets.Count` 以上の長さ。中身を 0 にしてから、このステップで各機に当たった数を入れる。1 発は 1 機にしか当たらない（半径の中に 2 機あれば、近い方）。撃つ機体自身は、呼ぶ側が `Alive = false` で渡す。
  - 今の `int Step(bool, in AircraftState, Vec3, Vec3, bool, double, double)` は残し、1 機の `targets` で上を呼ぶ形にする（動きは変えない）。

- [ ] **Step 1: 失敗するテストを書く**（今の `GunTests` の撃ち方・置き方を使う）
```csharp
Rounds_hit_whichever_aircraft_is_in_the_line_of_fire // 前方 300 m に A、800 m に B（同じ線上）→ A に当たり、B には当たらない（A が弾を止める）
Rounds_pass_a_dead_aircraft_and_hit_the_one_behind   // A を Alive=false → B に当たる
A_round_hits_the_nearer_of_two_close_aircraft        // A・B を弾の線から 1 m と 4 m（半径 5 m）→ hits[A] > 0、hits[B] == 0
Single_target_step_is_unchanged                      // 今の GunTests はそのまま通る（追加のテストはいらない）
```
- [ ] **Step 2: 失敗を確かめる** Run: `dotnet test headless/FlightCore.Headless.sln --filter GunTests` Expected: コンパイルエラー（`GunTarget` がない）
- [ ] **Step 3: 実装** 弾ごとに、生きている全機について `HitTest.ClosestDistance` を測り、半径以内でいちばん近い機体に当てる。
- [ ] **Step 4: 確かめる** Run: `dotnet test headless/FlightCore.Headless.sln` Expected: すべて PASS
- [ ] **Step 5: コミット** `feat: let gun rounds hit any aircraft`

### Task 2: ミサイルが全機を見て、全機で近接信管が働く
**Files:** Modify `Assets/FlightCore/Combat/Missile.cs`、Test `headless/FlightCore.UnitTests/MissileMultiBodyTests.cs`

**Interfaces:**
- Produces:
  - `public struct AirBody { public Vec3 BeforeNed; public Vec3 AfterNed; public Vec3 VelocityNed; public Vec3 TailDirNed; public bool Alive; }`（`Missile.cs` に置く）
  - `public void Missile.Step(IReadOnlyList<AirBody> bodies, int targetIndex, int launcherIndex, IReadOnlyList<IrSource> decoys, IAtmosphere atm, double gravity, double dt)`
    - シーカー: `targetIndex` の機体を今の「狙う機体」として扱う。それ以外の生きている機体（撃った機体を除く）は、赤外線の源（強さは `Infrared.AircraftIntensity`、`Id = -100 - index`、`IsTarget = false`）として `decoys` と一緒に見る。
    - 狙う機体がいなくなったら、今と同じく誘導をやめる。
    - 近接信管: 撃った機体を除く生きている全機で、今と同じ判定（安全装置の時間・通り過ぎ・半径）。最初に条件を満たした機体（`bodies` の順）で決まる。
  - `public int FuzedIndex { get; }`: 近接信管が働いた機体の番号（働く前は −1）。`Status` が `Hit` なら、その機体が落ちる。
  - 今の 2 つの `Step` は残し、1 機の `bodies`（`targetIndex = 0`、`launcherIndex = -1`）で上を呼ぶ形にする（動きは変えない）。

- [ ] **Step 1: 失敗するテストを書く**
```csharp
Missile_fuzes_on_a_friendly_that_crosses_its_path   // 狙う A は誘導の外へ。B（撃った側の味方）がミサイルの通り道を横切る → Status は Hit か Missed、FuzedIndex == B
Another_aircraft_in_view_pulls_the_aim_point          // A と、すぐ横の C（同じ強さ）がシーカーの視野内 → AimPointNed が A と C の間（どちらからも 1 m 以上離れる）
Launcher_never_fuzes_its_own_missile                  // 撃った機体を、安全装置の時間のあともミサイルの 5 m 以内に置く → FuzedIndex != launcher
Target_lost_missile_flies_on_unguided                 // 飛んでいる途中で A を Alive=false → Guided false、Status は Flying のまま
```
- [ ] **Step 2: 失敗を確かめる** Run: `dotnet test headless/FlightCore.Headless.sln --filter MissileMultiBodyTests` Expected: コンパイルエラー
- [ ] **Step 3: 実装**（今の `Seek` の `targetPos` 等は `bodies[targetIndex]` から。ほかの機体は IrSource にして `decoys` に足した一覧を `Seek` に渡す。`ClosestM` は狙う機体との距離のまま）
- [ ] **Step 4: 確かめる** Run: `dotnet test headless/FlightCore.Headless.sln` Expected: すべて PASS（今の `MissileGuidanceTests`・`SeekerTests`・`FlareTests` もそのまま）
- [ ] **Step 5: コミット** `feat: let missiles see and fuze on any aircraft`

### Task 3: 試合の設定と、始まりの並べ方
**Files:** Create `Assets/FlightCore/Combat/Match/MatchConfig.cs`、`Assets/FlightCore/Combat/Match/Combatant.cs`、`Assets/FlightCore/Combat/Match/MatchStart.cs`、Test `headless/FlightCore.UnitTests/MatchStartTests.cs`

**Interfaces:**
- Produces（名前空間 `FlightCore.Combat.Match`）:
  - `public enum Team { Blue, Red }`
  - `public sealed class MatchConfig`: `ulong Seed = 1`、`int TeamSize = 3`、`double SeparationM = 20000`、`double AltitudeM = 3000`、`double AltitudeJitterM = 300`、`double SpeedMps = 230`、`double SpeedJitterMps = 5`、`double HeadingJitterRad = 5°`、`double PositionJitterM = 500`、`double FormationBackM = 300`、`double FormationSideM = 300`、`double MaxTimeS = 180`、`double ArenaRadiusM = 40000`、`double CeilingM = 15000`、`double DecisionIntervalS = 0.5`、`double Xcg = 0.30`、`int MissilesPerAircraft = 6`、`bool[] Manned`（長さ 6、既定は全部 true）、`GunConfig Gun`、`MissileConfig Missile`、`GToleranceConfig Pilot`（それぞれ `new` の既定値）
  - `public struct StartPose { public Vec3 PositionNed; public double HeadingRad; public double SpeedMps; }`
  - `public static StartPose[] MatchStart.Poses(MatchConfig c)`: 長さ `2 × TeamSize`。番号 0〜2 が青（0 が先頭機）、3〜5 が赤。青の先頭機は中心から南へ `SeparationM / 2`（NED の x = −10000）で北向き（0）、赤の先頭機は北へ 10000 で南向き（π）。高度は `PositionNed.Z = -高度`。ずらしは `SeededRandom(c.Seed)` からチームごとに、位置（水平の 2 軸）・向き・高度・速さの順に、一様分布で 1 つずつ引く。2 番機は先頭機の向きから見て後ろ 300 m・左 300 m、3 番機は後ろ 300 m・右 300 m。
  - `public sealed class Combatant`: `int Index`、`Team Team`、`int Slot`、`bool Manned`、`FlightSession Session`、`GTolerance Pilot`（人が乗っていなければ null）、`Gun Gun`、`FlareDispenser Flares`、`int MissilesLeft`、`bool Alive`、`MatchRecord Record`（Task 5 で中身を作る。この Task では空のクラスでよい）。`Combatant.Create(F16Data data, IAtmosphere atm, MatchConfig c, int index, StartPose pose)`: そのポーズの速さと高度でトリムした `FlightSession` を作り（SAS は入れる）、`Restart(位置, 向き)` で置き、`Autopilot = new Autopilot(new AutopilotGains(), AutopilotLimits.Combat(), TrimControls)`、最初の指示は `AutopilotCommand.Hold(向き, 高度, 速さ)`。乱数のシードは試合のシードと番号から作る（機関砲 `Seed * 7919 + index`、フレア `+ 101`、人の体 `+ 211` など。番号ごと・部品ごとに違えばよい）。

- [ ] **Step 1: 失敗するテストを書く**
```csharp
Leads_start_20_km_apart_facing_each_other  // ずらし 0 の設定で、0 番と 3 番の水平距離 20000 ± 1e-6、向き 0 と π
Wingmen_fly_in_a_v_behind_the_lead          // ずらし 0 で、1 番は 0 番の後ろ 300・左 300、2 番は後ろ 300・右 300（向き 0 なので NED で (−300, −300)・(−300, +300) ずれる）
Jitter_stays_within_the_spec                // シード 1〜50 で、先頭機の位置ずれ ≤ 500 m（各軸）、向き ≤ 5°、高度 3000 ± 300、速さ 230 ± 5
Different_seeds_jitter_the_start            // シード 1 と 2 で、0 番の位置が違う
Combatant_starts_trimmed_at_its_pose        // Create のあと、TAS がポーズの速さ ± 0.5、高度 ± 1、Alive、MissilesLeft 6、Gun.RoundsLeft 511、Flares.Left 32、Manned なら Pilot != null
```
- [ ] **Step 2: 失敗を確かめる** Run: `dotnet test headless/FlightCore.Headless.sln --filter MatchStartTests` Expected: コンパイルエラー
- [ ] **Step 3: 実装**
- [ ] **Step 4: 確かめる** Run: `dotnet test headless/FlightCore.Headless.sln` Expected: すべて PASS
- [ ] **Step 5: コミット** `feat: add match config and start placement`

### Task 4: 試合を進める（操る人・武器・いなくなる・終わり）
**Files:** Create `Assets/FlightCore/Combat/Match/Match.cs`、`Assets/FlightCore/Combat/Match/IPilot.cs`（`IPilot`・`PilotOrders`・`StraightPilot`）、Test `headless/FlightCore.UnitTests/MatchTests.cs`

**Interfaces:**
- Consumes: Task 1 の `GunTarget`・`Gun.Step(…targets, hits…)`、Task 2 の `AirBody`・`Missile.Step(bodies, …)`・`FuzedIndex`、Task 3 の全部。
- Produces:
  - `public struct PilotOrders { public AutopilotCommand Command; public bool Trigger; public int MissileTarget; public bool Flares; }`（`MissileTarget` は撃たないとき −1）
  - `public interface IPilot { void Reset(ulong seed); PilotOrders Decide(Match match, int self); }`
  - `public sealed class StraightPilot : IPilot`: 最初の指示（始まりの向き・高度・速さの `Hold`）をずっと出す。撃たない。
  - `public enum Removal { None, Gun, Missile, Crash, OutOfArena }`、`public enum MatchOutcome { Running, BlueWin, RedWin, Draw }`
  - `public sealed class Match`: `Match(F16Data data, IAtmosphere atm, MatchConfig config, IReadOnlyList<IPilot> pilots)`（`pilots` は長さ 6）、`IReadOnlyList<Combatant> Combatants`、`IReadOnlyList<Missile> Missiles`、`double TimeS`、`MatchOutcome Outcome`、`void Step()`（0.01 s を 1 回）、`void RunToEnd()`、`void Reset(ulong seed)`（同じ設定・新しいシードで最初から）。
- 1 ステップの順番（この順で固定）:
  1. 決める時刻なら（t = 0, 0.5, 1.0 …）、生きている機体ごとに番号順で: 操縦できれば `Decide`。A-LOC なら前の指示のまま、撃つ・撒くなし。気絶なら 1G・今のロール角・今の速さ、撃つ・撒くなし。ミサイルは、`MissileTarget` が生きている敵で残りがあれば、その場で撃つ（撃ち方は今の `WeaponsRange.FireMissile` と同じ。シーカーの円錐の中なら誘導あり）。
  2. 生きている機体を番号順に 1 歩進める（前と後の位置を覚える）。人が乗っていれば、人の体のモデルを `LoadFactorG` で進める。
  3. フレアを進める（撒くのは、生きていて指示が `Flares` のとき）。
  4. 機関砲を番号順に（撃つ機体自身は `Alive = false` で渡す）。当たった数を機体ごとに足し、10 発に届いたら `Removal.Gun`、とどめの機体に撃墜を数える。
  5. ミサイルを撃った順に。`Hit` なら `FuzedIndex` の機体を `Removal.Missile`。
  6. 高度 0 m 以下は `Crash`、中心から水平 40 km より外か高度 15 km より上は `OutOfArena`。
  7. 時間を足し、終わりを決める（片方が全滅で勝ち、両方なら引き分け、180 s で引き分け）。

- [ ] **Step 1: 失敗するテストを書く**（多くは `StraightPilot` 6 機で、機体を手で置き直して作る。置き直しは `Combatant.Session.Restart`）
```csharp
Straight_pilots_run_to_a_draw_at_180_s         // 6 機とも StraightPilot、向かい合ったまますれ違わないよう赤を東へ 5 km ずらす → Outcome Draw、TimeS 180 ± 0.01、全機 Alive
Ten_gun_hits_remove_an_aircraft                 // 0 番の真正面 400 m に 3 番を置き、0 番だけ Trigger → 3 番が Removal.Gun、0 番の Record.Kills == 1
Friendly_rounds_count_as_team_kills             // 0 番の真正面に 1 番（味方）→ 1 番が Removal.Gun、0 番の TeamKills == 1、Kills == 0
Removed_aircraft_is_not_hit_but_its_rounds_still_count // 3 番が撃った直後に墜落扱い（高度 −1 に置く）→ 3 番はもう当たらない・進まない。3 番の弾が 0 番に当たれば数える
Crash_and_out_of_arena_remove                   // 高度を −1 m に置く → Crash。中心から 41 km に置く → OutOfArena。高度 16 km → OutOfArena
Last_aircraft_of_both_teams_lost_in_one_step_is_a_draw // 1・2・4・5 番を先に落とし、0 番と 3 番を同じステップで墜落させる → Draw
Losing_a_whole_team_ends_the_match              // 赤 3 機を落とす → BlueWin、そのあと Step しても TimeS が進まない
Aloc_keeps_the_last_command_and_holds_fire      // 0 番に 9G の指示と Trigger を出し続けるパイロットで A-LOC まで飛ばす → A-LOC の間は Decide が呼ばれず、指示は 9G のまま、弾が増えない
Gloc_ai_lets_go_and_wakes_up                    // 0 番の G のモデルを気絶にした状態（大きな G を 1 回 Update）→ 指示が 1G になり、15〜20 s で気絶が明ける
Unmanned_aircraft_never_lose_control            // Manned[0] = false で 9G を 60 s → Pilot == null、指示は毎回 Decide のとおり
```
- [ ] **Step 2: 失敗を確かめる** Run: `dotnet test headless/FlightCore.Headless.sln --filter MatchTests` Expected: コンパイルエラー
- [ ] **Step 3: 実装**（`Match.cs` が 600 行を越えそうなら、武器の部分を `MatchWeapons.cs` に分ける）
- [ ] **Step 4: 確かめる** Run: `dotnet test headless/FlightCore.Headless.sln` Expected: すべて PASS
- [ ] **Step 5: コミット** `feat: run 3v3 matches with friendly fire and end conditions`

### Task 5: 記録と CSV
**Files:** Create `Assets/FlightCore/Combat/Match/MatchRecord.cs`（`MatchRecord` と `MatchCsv`）、Modify `Match.cs`（記録を足す）、Test `headless/FlightCore.UnitTests/MatchRecordTests.cs`

**Interfaces:**
- Produces:
  - `public sealed class MatchRecord`: `int Kills`、`int TeamKills`、`Removal Removal`、`int KillerIndex`（−1 = なし）、`double RemovedAtS`、`int RoundsFired`、`int MissilesFired`、`int FlaresUsed`、`double AeroOutOfRangeS`（`FlightFlags.AeroOutOfRange` かマッハ 0.8 より上）、`double MachExtrapolatedS`（マッハ 0.6 より上・0.8 以下）、`double[] GStageS`（`GStage` の順に 5 つ）
  - `public static string MatchCsv.Header`、`public static void MatchCsv.AppendRows(StringBuilder sb, Match m)`: 1 機 1 行。列は `seed,outcome,end_time_s,index,team,slot,manned,alive,removal,killer,removed_at_s,kills,team_kills,rounds,missiles,flares,aero_oor_s,mach_06_08_s,g_normal_s,g_greyout_s,g_blackout_s,g_aloc_s,g_gloc_s`。数値は `InvariantCulture`、時間は小数 2 桁。

- [ ] **Step 1: 失敗するテストを書く**
```csharp
Records_count_weapons_used                 // 0 番が 1 s 撃ち続け、ミサイル 1 発、フレア 1 回 → RoundsFired 100 ± 1、MissilesFired 1、FlaresUsed 4（2 発 × 2 組）
Stage_times_add_up_to_the_time_alive       // 180 s の引き分けで、各機の GStageS の合計 = 180 ± 0.01（人が乗っていない機体は全部 0）
Mach_between_0_6_and_0_8_is_counted_apart  // 0 番を 1000 m・250 m/s（マッハ 0.74）で 1 s → MachExtrapolatedS 1.0 ± 0.01、AeroOutOfRangeS 0
Csv_has_one_row_per_aircraft               // ヘッダー 1 行 + 6 行、列の数が全行同じ
Same_seed_same_csv                         // RandomPilot がまだないので、StraightPilot でシード 3 の試合を 2 回 → CSV が同じ
```
- [ ] **Step 2: 失敗を確かめる** → **Step 3: 実装** → **Step 4: `dotnet test headless/FlightCore.Headless.sln` すべて PASS**
- [ ] **Step 5: コミット** `feat: record match results and write them as CSV`

### Task 6: 乱暴な操縦の AI、CLI、速さの測定
**Files:** Create `Assets/FlightCore/Combat/Match/RandomPilot.cs`、`headless/FlightCore.Cli/MatchCommand.cs`、`docs/notes/match-speed.md`、Modify `headless/FlightCore.Cli/Program.cs`（`--match` と `--bench` を足し、Usage を直す）、Test `headless/FlightCore.UnitTests/RandomPilotTests.cs`

**Interfaces:**
- Produces:
  - `public sealed class RandomPilot : IPilot`: `Reset(seed)` で `SeededRandom` を作り直す。`Decide` のたび、G −1〜9・ロール角 ±85°・速さ 180〜260 m/s の一様の `InnerLoop` と、撃つ 20%、ミサイル 5%（生きている敵から一様に選ぶ。残りがなければ −1）、フレア 5%。
  - CLI: `FlightCore.Cli [--data <dir>] --match <seed> <count> <out.csv>`（シード seed から count 試合、全機 `RandomPilot`、CSV は 1 つにまとめる）、`FlightCore.Cli [--data <dir>] --bench <count>`（同じ条件で count 試合を回し、1 試合の平均の秒数と「実時間の何倍か」を 1 行で出す）。

- [ ] **Step 1: 失敗するテストを書く**
```csharp
Random_pilots_finish_a_match_without_nan     // シード 1〜5 の試合が終わる（Outcome != Running）、全機の位置と速さに NaN がない
Random_pilot_repeats_for_a_seed              // 同じシードの 2 試合で CSV が同じ
Random_pilot_only_targets_living_enemies     // 1000 回の Decide で、MissileTarget は −1 か生きている敵の番号
```
- [ ] **Step 2: 失敗を確かめる** → **Step 3: 実装** → **Step 4: `dotnet test headless/FlightCore.Headless.sln` すべて PASS**
- [ ] **Step 5: CLI を確かめる**
Run: `dotnet run --project headless/FlightCore.Cli -c Release -- --match 1 20 "$TMP/match.csv"` Expected: 終了コード 0、CSV は 1 + 120 行
Run: `dotnet run --project headless/FlightCore.Cli -c Release -- --bench 20` Expected: 1 行の結果。**実時間の 10 倍より遅ければ、ここで止めて本人と相談する**
- [ ] **Step 6: 速さを記録する** `docs/notes/match-speed.md` に、測った日・PC（CPU）・Release・試合の数・1 試合の平均秒数・実時間の何倍か・試合の終わり方の内訳（20 試合の勝ち・引き分け・いなくなった理由の数）を書く。
- [ ] **Step 7: 確かめる** Run: `dotnet test headless/FlightCore.Headless.sln` Expected: すべて PASS。Run: `dotnet build FlightSim.csproj -o "$TMP/ub2"` Expected: `0 エラー`。Run: `validation/.venv/Scripts/python.exe -m pytest validation/tests -q` Expected: 48 passed
- [ ] **Step 8: コミット** `feat: add random match pilot, match CLI and speed measurement`。本人に Unity を開いてもらい、新しいフォルダとファイルの `.meta` ができたら一緒にコミットして、EditMode の Run All を頼む（試し撃ちのシーンの機関砲・ミサイルも、今までどおり当たるか）。よければ `develop` にマージ。
