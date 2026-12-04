# 次にやること（2026-12-04 の時点）

## 武器の試し撃ち（段階 3 の準備）: 完了（2026-12-04 に develop へマージ、Unity で本人が確認）
- 計画: docs/superpowers/plans/2026-12-04-weapons-test.md、結果: docs/validation/weapons.md、手順: flight-test-manual.md の「武器の試し撃ち」
- テストの数: headless 195 個、pytest 48 個（12/4 に全部通った）。Unity の EditMode は 63 個（足した WeaponsRange の 13 個は Unity の外の .NET で回して通った。Unity ではまだ回していない）
- 続けて、シーカーの雑音とフレア（明るさの重心・探し直し、G キー）を足した。計画: docs/superpowers/plans/2026-12-04-flares-seeker-noise.md
- さらに、フレアの見分け（急に遅くなる源を無視）と 1 発ごとのばらつきを足し、G 1 回で 2 組（4 発）にした。計画: docs/superpowers/plans/2026-12-04-flare-rejection-variation.md（headless 201 個・pytest の武器 8 個が通った）
- あとで: G 1 回で決まった一連（例: 2 発 × 4 回、0.3 秒おき）を自動で撒く形にする（AI の 1 つの行動にもなる）
- 最後に、ミサイルを 6 発（F-16 の最大）、フレアを 32 発（8 回押せる。少しだけ撃つ側が有利）にした
- 次は段階 3（空戦の環境）の設計と計画

## ゲームにするときに見直すこと
- 機関砲の弾は機体の真ん中（重心）から出ている。本物の F-16 は左の主翼の付け根の上。今は見た目に困らないので、このまま（2026-12-04 に本人と決めた）

## 段階 2（オートパイロット）: 完了（2026-12-04 に develop へマージ）
- 計画: docs/superpowers/plans/2026-12-04-stage2-autopilot.md、結果: docs/validation/autopilot.md、README の段階 2 の節
- テストの数: headless 143 個、pytest 40 個、Unity の EditMode 50 個（すべて通った）
- 次は段階 3（空戦の環境）の設計と計画。将来の案（失速後まで表を広げる）は全体の設計書の 8 章

## 終わったこと
| Task | 内容 | 状態 |
|---|---|---|
| 1 | リポジトリの土台・headless・CI | 完了（ML-Agents の確認だけ保留） |
| 2 | ベクトル・四元数 | 完了 |
| 3 | 大気（ISA と教科書の大気） | 完了 |
| 4 | 表の補間と F-16 の表（CSV） | 完了 |
| 5 | 空力モデル | 完了 |
| 6 | エンジン・運動方程式・教科書の確認用の例 | 完了（11 変数すべて一致） |
| 7 | RK4 と Simulation | 完了 |
| 8 | トリム計算 | 完了（教科書と比べられたのは 1 行だけ） |
| 9 | シナリオと CSV 出力・CLI | 完了 |
| 10 | JSBSim 用の機体ファイル | 完了（釣り合いの差は α 0.0008°） |
| 11 | JSBSim との時系列の比較 | 完了（応答の RMS 誤差は最大 0.20%。合格ライン 1%。`docs/validation/jsbsim.md`） |
| 12 | Unity 側（表示・入力・デバッグ表示・CSV 記録・カメラ） | 完了。12/3 に手で飛ばして調整（下の「12/3 に Unity で足したこと」） |
| 13 | 手で飛ばして SAS が要るかを決める、段階 1 のまとめ | 完了（12/4）。SAS を作り、`docs/validation/stage1-summary.md` と README を書いた。残りはブランチの仕上げ |

ブランチ全体のレビューも終わり、指摘はすべて直した。

テストの数（2026-12-03 に全部通ることを確かめた）:
- headless（`dotnet test headless/FlightCore.Headless.sln`）: 100 個
- JSBSim との比較（`validation/.venv/Scripts/python.exe -m pytest validation/tests`）: 25 個
- Unity の EditMode: 17 個

CI（`.github/workflows/test.yml`）は headless のテストと JSBSim の比較のテストを回す。Unity のテストは CI では回らない。

## 12/4 にやったこと
- HUD の真ん中に STALL（迎え角 37° 超えで赤く点滅、35° 未満で消える）と LOW SPEED（CAS 140 kt 未満で黄色、150 kt 超えで消える）
- 重心 0.35 で手で飛ばした感想は「0.30 のほうが断然飛ばしやすい」。そこで SAS（`SimpleSas`）を作った。
  ピッチの角速度だけでは不安定さが直らなかったので、迎え角のずれも戻す（ゲイン α 0.3・q 0.3・p 0.1・r 0.3）。
  `F` でオン / オフ、最初はオフ。オンにすると重心 0.35 でも飛ばしやすくなった（本人の感想）
- 段階 1 のまとめ `docs/validation/stage1-summary.md` と `README.md` を書いた
- テストの数: headless 106 個（全部通った）、Unity の EditMode 36 個（12/3〜12/4 に足した 19 個はまだ回していない）

## 12/3 に Unity で足したこと（手で飛ばした感想から）
- 機体の見た目を Raptor3D の FA_N26 に差し替えた（`Assets/Raptor3D` は git に入れない。`.gitignore` 済み。無い PC では仮の形になる）
- 舵の効き方（StickShaping: 0.5 秒で最大、expo 0.5、最大舵角はピッチ 50%・ロール 60%・ヨー 40%）。Inspector の Stick feel で変えられる
- ピッチのトリム（`[` 機首上げ / `]` 機首下げ）。急降下のあと勝手に上昇するのは物理として正しく、手でトリムを合わせる
- 自動のトリム（操縦桿で G を指示するフライ・バイ・ワイヤ）は**あとで作ると決めた**（Task 13 の SAS か段階 2 で、切り替えられる制御として）
- チェイスカメラはパイロットと同じ向き（機首と平行）。地面の格子、North/East 表示、中央の速度・高度の大きな表示
- 開始の速度は 150 m/s（292 kt）のままでよいと決めた
- 12/3 に足した EditMode のテスト（StickShaping 5 個・PitchTrim 5 個）は Unity で**まだ回していない**。合計 27 個

## 自分でやること（Claude にはできない）
### 本で確かめる（『Aircraft Control and Simulation』Stevens・Lewis（第 3 版は Johnson も）、Wiley）
F-16 のデータの付録（第 2 版では付録 A）と第 3 章で、次を確かめて Claude に伝える。
- (a) CL の表の迎え角 15°・20° の行（25° の行は照合で正しいと確認済み）
- (b) ダンピングの表 CXq の迎え角 −5° の値（いまは −0.110。別の資料は +0.110）
- (c) ダンピングの表 CYr の迎え角 40° の値（いまは −0.493。別の資料は +0.493）
- (d) ダンピングの表 Cmq の迎え角 −5° の値（−0.540。誤植の可能性あり）
- (e) 水平定常飛行のトリム表から、502 ft/s・海面・重心 0.35 以外の行を 2 つ以上と、502 ft/s の行の迎え角（2.1148° か 2.1215° か）
- 確かめた版とページを `docs/notes/stevens-lewis-f16-model.md` の冒頭に書く

### Unity で手を動かす（Task 12 の確認と Task 13）
- 手順は `docs/notes/flight-test-manual.md`
- Test Runner の EditMode で Run All（36 個）
- 空中から始めて、ピッチ・ロール・ヨーが正しい向きに動くか、スロットルで速度が変わるか、迎え角 45° 超えで印が赤くなるかを確かめる
- Raptor3D FA_N26 のライセンスを確かめる（Asset Store の規約のはず。`docs/notes/assets.md`）
- 重心 0.35 で手で飛ばしてみて、安定増加装置（SAS）が要るかを決める（重心 0.35 は本当に不安定と分かっている。ずれが約 5 秒で 2 倍になる）。
  重心の変え方は `docs/notes/flight-test-manual.md` の「重心 0.35 で飛ばす」。結果を Claude に伝えると Task 13 を進められる

### そのほか
- **CI の確認**: https://github.com/haru452/fighter-flight-sim/actions で 2 つのジョブ（C# と Python）が緑かを見る（まだ誰も見ていない。`gh` が無いので Claude からは見られない）
- **ML-Agents の確認**: 本人が確認済み（2026-12-04 に本人から。版や速さの記録はリポジトリにない）。conda の `mlagents` 環境は Python 3.10.12・`mlagents` 1.2.0.dev0・PyTorch 2.8.0+cpu（GPU は使っていない。GPU 版にするかは段階 4 の前に決める）
- 空になった `fighter-flight-sim/` フォルダを消す（中は会話ログだけ）
- conda が証明書のエラーで使えない。Python は `validation/.venv`（Python 3.14、JSBSim 1.3.3）で代用している

## 分かったこと（README や面接で話せる）
- 教科書の確認用の例（状態の微分）を 11 変数すべて再現した。P' と R' に残る 2×10⁻⁴ の差は、教科書が慣性の定数を丸めたことで説明できる
- AeroBench（公開されている F-16 の Python 移植）の CL の表は、教科書の値から書き換えられていた。照合でそれを見つけて直した
- 教科書の F-16 は、重心 0.35 で縦方向に静不安定（不安定な固有値 +0.135/s）。実機がフライ・バイ・ワイヤを使う理由そのもの
- 同じ表から JSBSim の機体を作って比べると、30 秒の応答の差は変化幅の 0.2% 以下。残りの差は JSBSim の積分の誤差でほぼ説明できる
- JSBSim は高度を幾何高度、コアの大気はジオポテンシャル高度として扱う。3000 m で空気の密度が 1.5×10⁻⁴ 違い、これが釣り合いの α の差（0.0008°）のほとんどを説明する
