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
- **Unity**（6000.6.11f1）: 手で飛ばすときは `Assets/Scenes/FlightTest.unity`、オートパイロットで飛ばすときは
  `Assets/Scenes/AutopilotTest.unity` を開いて再生する（どちらもメニュー FlightSim → Build ... Scene で作り直せる）。操作は `docs/notes/flight-test-manual.md`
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

## 段階 2: オートパイロット
くわしくは `docs/validation/autopilot.md`、設計は `docs/superpowers/specs/2026-12-04-stage2-autopilot-design.md`。

**作ったもの**
- 2 層のオートパイロット（`Assets/FlightCore/Autopilot/`）。内側の層が G（荷重倍数）とロール角を指示どおりにし、
  外側の層が方位・高度・速度の目標をその指示に変える。下で SAS が動く
- オートパイロットだけで飛ぶシーン `AutopilotTest.unity`（目標はキーと Inspector で変える）。機体の設定は手動のシーンと 1 つのファイルで共有する
- 手動のシーンだけに、簡単な人の体のモデル（大きな G で画面が暗くなり、気絶すると操縦が効かなくなる）

**どう確かめたか**
- headless で 5 種類のステップ（高度 +300 m、方位 +30°、速度 +20 kt、G 1→3、ロール角 0→45°）を重心 0.30 と 0.35 で回し、
  10 個すべてが目安を満たした（例: 高度は行き過ぎ 0 m・整定 23 秒、G は整定 1.5 秒）。どのステップでも迎え角 25°・G +7 / −2 の中
- 手を離して 180 秒、高度 5 m・方位 0.5°・速度 1 m/s 以内で保つことをテストで確かめた

**決めごと**
- 上限（G +7 / −2、迎え角 25°、ロール角 60°、上昇率 ±50 m/s、速度 CAS 180 kt〜マッハ 0.6）は**オートパイロットの仕様**で、
  物理モデルには入れていない。手動のシーンでは機体はこれを越えて飛べる
- AI の機体は人が乗らない無人機として扱い、人の体のモデルは当てない
- ゲインは 150 m/s・3000 m の 1 点で決めた。ほかの速度と高度での性能は確かめていない

## 武器の試し撃ち（段階 3 の準備）
くわしくは `docs/validation/weapons.md`、設計は `docs/superpowers/specs/2026-12-04-weapons-test-design.md`。

**作ったもの**
- 機関砲とミサイル（`Assets/FlightCore/Combat/`）。機関砲は機首の方向に固定で、弾を本当に飛ばす。
  ミサイルは架空の短距離ミサイルで、ロケット・マッハで変わる空気抵抗・旋回すると失う速さを入れた 3 自由度で飛び、
  比例航法で誘導し、近接信管で爆発する。乱数はシードで固定できる
- 手動のシーン `FlightTest.unity` に、前方 1.5 km を飛ぶ標的機（オートパイロットで飛ぶ）を置いた。Space で機関砲、M でミサイル、T で標的機が急旋回、G で標的機がフレアを撒く
- ミサイルのシーカーは、視野の中の機体とフレアの明るさの重心を追い、見失うと探し直す。雑音も入れた

**どう確かめたか**
- headless のテスト: 弾がすり抜けないこと、比例航法が教科書（Zarchan）の例題と合うこと（横加速度 6G・外れ 1 m 未満）、
  近接信管がステップの間の最も近い点で働くこと、命中の確率の表
- 標的機・弾・ミサイルをまとめて進める部品（`WeaponsRange`）のテストを、Unity の外の .NET で回した（Unity の EditMode でも回せる）
- ミサイルの速さと高度・旋回の関係をグラフにした（水平に撃つと燃え尽きの 6 秒で最大マッハ 3.0（3000 m）〜3.5（9000 m））

**決めごと**
- ミサイルの数値は架空のもので、本物の性能を写したものではない（出典は `MissileConfig` のコメントと `weapons.md`）
- 標的機の急旋回は 7G を指示するが、150 m/s では迎え角の上限で約 4G までしか出ない
- フレアは、当たる 0.5〜1.25 秒前に撒くと 8〜10 割生き残り、それより早いとシーカーが急に遅くなるフレアを無視して当たる。正面から来るミサイルにはよく効く（`weapons.md` のグラフ）。急旋回だけでは逃げられない
