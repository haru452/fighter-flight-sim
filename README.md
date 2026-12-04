# fighter-flight-sim

Unity で動く F-16 の 6 自由度フライトシミュレーター。物理の計算は Unity に依存しない C# のコアに分け、
教科書（Stevens & Lewis『Aircraft Control and Simulation』）と JSBSim で数値的に正しさを確かめている。
設計は `docs/superpowers/specs/2026-12-02-fighter-flight-sim-design.md`。

## フォルダ
| パス | 中身 |
|---|---|
| `Assets/FlightCore` | 計算コア（純 C#、`UnityEngine` を使わない）。運動方程式、空力、エンジン、大気、釣り合い、SAS |
| `Assets/FlightSim` | Unity 側。表示・入力・HUD・CSV 記録・カメラ |
| `Assets/StreamingAssets/FlightData/f16` | F-16 の空力とエンジンの表（CSV） |
| `headless/` | コアを .NET 8 でビルドするプロジェクト、xUnit のテスト、シナリオを回す CLI |
| `scenarios/` | 比較用の入力シナリオ（JSON） |
| `validation/` | JSBSim との比較（Python） |
| `docs/` | 設計、計画、検証の結果、メモ |

## 動かし方
- **Unity**（6000.6.11f1）: `Assets/Scenes/FlightTest.unity` を開いて再生する。操作は `docs/notes/flight-test-manual.md`
  （W/S ピッチ、A/D ロール、Q/E ヨー、Shift/Ctrl スロットル、`[` `]` トリム、F SAS、C カメラ、R 記録、Backspace やり直し）。
  機体の見た目の Raptor3D のモデルはリポジトリに入っていない。無いときは仮の形で表示される。
- **テスト（headless）**: `dotnet test headless/FlightCore.Headless.sln`
- **シナリオを回して CSV を出す**: `dotnet run --project headless/FlightCore.Cli -- scenarios/elevator_step.json out/elevator_step.csv`
- **JSBSim との比較**: `validation/README.md`

CI（GitHub Actions）は headless のテストと JSBSim の比較のテストを回す。Unity のテストは Unity の Test Runner（EditMode）で回す。

## 段階 1: F-16 の飛行モデルと検証
くわしくは `docs/validation/stage1-summary.md`。

**作ったもの**
- 6 自由度の剛体の運動方程式（四元数の姿勢、RK4、0.01 s 固定）、ISA 1976 の大気、Stevens & Lewis の F-16 の空力の表とエンジンのモデル
- 水平定常飛行の釣り合いの計算
- Unity での手動操縦、HUD（速度・高度・G、STALL / LOW SPEED）、CSV 記録
- 切り替えられる SAS（迎え角と角速度のフィードバック）

**どう確かめたか**
- 教科書の確認用の例（状態の微分）を 11 変数すべて再現した
- 教科書の釣り合いの表の行（502 ft/s、海面、重心 0.35）と、スロットル 0.00005、エレベーター 0.0006° の差で一致した
- 同じ表から作った JSBSim の機体と 5 つのシナリオを比べ、応答の RMS 誤差は変化幅の 0.20% 以下だった（合格ライン 1%）
- 重心 0.35 では縦に静不安定（固有値 +0.135/s）。SAS を入れると手を離して 180 秒水平を保つことをテストで確かめ、手で飛ばしても飛ばしやすくなった

**近似していること**
- 地球は平らで回らない。風と地面との接触は無い
- 空力は簡略化した表（迎え角 −10〜45°、横滑り角 ±30°、マッハの効果なし）。範囲の外は端の値を使い、印を立てる
- 舵は指令どおりにすぐ動く（作動速度とおくれは無い）
- 教科書の本そのものでの照合はまだ（公開されている移植と資料で照合した）
