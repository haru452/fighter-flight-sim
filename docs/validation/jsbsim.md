# JSBSim との時系列の比較

C# のコア（`Assets/FlightCore`）と、同じ表・質量・慣性・重心・寸法から作った JSBSim の機体 `f16_sl`
（`validation/jsbsim/aircraft/f16_sl`、Task 10）に同じ入力を与え、30 秒の時系列を比べた。
結論: 5 つのシナリオすべてで、すべての変数の応答の RMS 誤差が変化幅の 0.2% 以下だった。合格ラインは 1% とした。

## 動かし方

```
dotnet run --project headless/FlightCore.Cli -- scenarios/X.json out/X_core.csv
validation/.venv/Scripts/python.exe validation/run_jsbsim.py scenarios/X.json out/X_jsbsim.csv
validation/.venv/Scripts/python.exe validation/compare.py out/X_core.csv out/X_jsbsim.csv --plot out/X.png
validation/.venv/Scripts/python.exe -m pytest validation/tests
```

`validation/tests/test_run_jsbsim.py` は 5 つのシナリオを両方で回し、合格ラインを確かめる（.NET SDK が要る）。

## 条件

- シナリオ: `scenarios/` の 5 つ。ISA 1976、xcg 0.30、150 m/s、3000 m で釣り合わせ、1 秒後から入力を入れる。
  最大 Mach は 0.50（aileron_pulse）で、Mach 0.6 以下に収まっている。コアの flags はどのシナリオでもずっと 0
  （表の範囲外や舵の飽和はない）。
- JSBSim の時間刻みは 0.01 s（コアと同じ）。CSV の列・単位・行の約束（行 k = 時刻 k·0.01 s の状態と、ステップ k
  で使う指令）はコアの `CsvLog` と同じ。JSBSim 側の flags 列は作っておらず、いつも 0。

### JSBSim 側の作り方（`validation/run_jsbsim.py`）

- **初期状態**: JSBSim 自身の釣り合い（`jsbsim_f16.trim_steady_level`）から始める。コアの釣り合いの状態を
  入れることはしない。二つの釣り合いは α で 0.0008° しか違わない（`validation/README.md`）ので、それぞれ
  自分の平衡点から飛ばすほうが、片方だけ少しずれた点から始まってゆっくり動き出す、ということが起きない。
  この小さな差は t = 0 のずれとして残るので、下の「応答」の指標で取り除く。
- **指令を入れる時刻**: JSBSim の `Run()` は先に積分（前のフレームの終わりに求めた加速度を使う）し、その後で
  新しい状態の力と加速度を計算する。そのため「指令を入れて `run()`」とすると、舵が 1 ステップ（0.01 s）遅れて
  効く。コアはステップ k で指令 u_k を使うので、舵は 1 フレーム先に入れる（状態 x_k を作るフレームの前に u_k）。
  スロットル（出力の遅れの式は、そのフレームの中でスロットルを使って進む）は、コアと同じく x_{k+1} を作る
  フレームの前に u_k を入れる。`test_surface_step_moves_the_state_in_the_next_row_like_the_core` と
  `test_throttle_step_moves_power_in_the_next_row` がこれを確かめる（舵を 1 フレーム遅らせると前者が落ちる）。
- **積分法**: JSBSim の積分法を 4 次の Adams-Bashforth（AB4）にした（理由は下の「差の原因」）。
- **位置**: n = 緯度 × 中心からの距離、e = 経度 × 中心からの距離 × cos(緯度)、d = −高度。
- **nz**: 重力を除いた力の z 成分 `forces/fbz-total-lbs` を、質量 × 9.80665 m/s² で割って符号を変えたもの（コアと同じ定義）。
- **推力**: 外力 `thrust`（`forces/fbx-external-lbs`）。

## 指標

`validation/compare.py` は変数ごとに次を出す。

- **RMS / range**: (コア − JSBSim) の RMS を、JSBSim の変化幅（最大 − 最小）で割った %。
- **応答の RMS / range**: 二つの機体はそれぞれ自分の釣り合いから飛ぶので、各値から t = 0 の値を引いた
  「応答」 x − x(0) で同じものを計算した %。釣り合いの差そのものは Task 10 で別に確かめている。
- 変化幅が 1e-6 未満（両方とも）の変数は「not excited」（入力で動いていない）として判定しない。
  丸め誤差どうしの比になって意味がないため。

## 合格ライン

**入力で動いた全変数について、応答の RMS 誤差が変化幅の 1% 以下。** 釣り合いの差は Task 10 の許容値
（α・昇降舵 0.05°、スロットル 0.005）で別に見る。

理由:

1. 実測の最大は 0.20%（rudder_doublet の w）。1% は 5 倍の余裕がある。
2. 残っている 0.2% は JSBSim 側の積分の誤差でほぼ説明できる。JSBSim を 0.001 s 刻み（1 行に 10 フレーム）で
   回すと、throttle_step の w（0.07%、地球の丸さで説明できる）を除き、全シナリオ・全変数で 0.03% 以下に下がる
   （下の表）。モデルの違いならこれでは下がらない。
3. 1% は本物の作り間違いを見逃さない。試しに `f16_sl` の Ixz の符号を逆に戻す（Task 10 で直したバグ）と、
   rudder_doublet で n 以外の全変数が 2〜20%（高度 19.8%、TAS 18.2%）、aileron_pulse で最大 6.4%（v・β）になり、
   どちらも落ちる。
4. 生の値の RMS / range で判定しないのは、変化幅の小さい変数では釣り合いの差がそのまま大きな % に見えるため。
   例: throttle_step の w は変化幅 0.115 m/s しかなく、釣り合いの差 0.0021 m/s（α 0.0008° に相当）だけで 1.9% になる。
   このずれは t = 0 から最後までほぼ一定で（t = 0 で 0.00212、t = 29 s で 0.00224 m/s）、応答の差ではない。

入力を切り替えた直後の瞬間の誤差は変化幅の数%（最大は aileron_pulse の p で 4.6%）に達する。AB4 は過去 4 ステップの
加速度から外挿するので、指令が飛んだ直後の 1〜3 ステップだけ大きくずれる（下の「積分の違い」）。RMS ではこれが
ならされるので、合格ラインは RMS で決めた。

## 結果: 応答の RMS / range [%]（AB4、0.01 s）

| 変数 | elevator_step | elevator_doublet | aileron_pulse | rudder_doublet | throttle_step |
|---|---|---|---|---|---|
| n | 0.008 | 0.000 | 0.001 | 0.000 | 0.000 |
| e | 0.025 | 0.033 | 0.020 | 0.014 | 0.009 |
| d | 0.029 | 0.029 | 0.023 | 0.024 | 0.002 |
| u | 0.029 | 0.064 | 0.022 | 0.046 | 0.001 |
| v | 0.082 | 0.151 | 0.177 | 0.168 | 0.011 |
| w | 0.073 | 0.105 | 0.075 | 0.196 | 0.068 |
| p | 0.061 | 0.155 | 0.195 | 0.173 | 0.015 |
| q | 0.077 | 0.131 | 0.077 | 0.163 | 0.005 |
| r | 0.057 | 0.172 | 0.155 | 0.181 | 0.013 |
| phi | 0.040 | 0.119 | 0.086 | 0.147 | 0.012 |
| theta | 0.037 | 0.105 | 0.028 | 0.074 | 0.001 |
| psi | 0.031 | 0.165 | 0.017 | 0.172 | 0.011 |
| tas | 0.030 | 0.047 | 0.022 | 0.020 | 0.001 |
| mach | 0.030 | 0.048 | 0.023 | 0.021 | 0.002 |
| alpha | 0.045 | 0.106 | 0.042 | 0.193 | 0.006 |
| beta | 0.067 | 0.151 | 0.177 | 0.168 | - |
| nz | 0.052 | 0.102 | 0.023 | 0.190 | 0.007 |
| thrust | 0.049 | 0.033 | 0.023 | 0.027 | 0.000 |
| power | - | - | - | - | 0.000 |

「-」は入力で動いていない変数。elevator_step でも v・p・r が少し動くのは、エンジンのジャイロ効果（h_eng = 160 slug ft²/s）
でピッチ角速度がヨーを生むため。両方のモデルに同じ大きさで出ている。

### 生の値の RMS / range [%]（参考）

| 変数 | elevator_step | elevator_doublet | aileron_pulse | rudder_doublet | throttle_step |
|---|---|---|---|---|---|
| u | 0.029 | 0.063 | 0.023 | 0.048 | 0.002 |
| w | 0.075 | 0.108 | 0.365 | 0.219 | **1.900** |
| theta | 0.035 | 0.107 | 0.038 | 0.091 | 0.018 |
| mach | 0.033 | 0.242 | 0.011 | 0.113 | 0.037 |
| alpha | 0.040 | 0.108 | 0.208 | 0.217 | 0.619 |
| thrust | 0.037 | **1.164** | 0.080 | 0.487 | 0.002 |
| power | - | - | - | - | 0.002 |

ここに載せていない変数は、t = 0 のずれが 0 なので応答の表と同じ値。1% を超えた 2 つはどちらも釣り合いの差で、
t = 0 の差がそのまま続いている: throttle_step の w（上記）と、elevator_doublet の推力（釣り合いの出力の差
0.00012% → 推力 0.095 N、変化幅 8.1 N）。釣り合いの差の主な原因は、下の「差の原因」の「高度の定義の違い」。

### グラフ

青の実線がコア、橙の破線が JSBSim。ほぼ完全に重なる。power の欄はどちらも動かない（throttle_step 以外）ので、
釣り合いの出力の差（11.09218 と 11.09206）だけが見えている。

![elevator_step](img/elevator_step.png)
![elevator_doublet](img/elevator_doublet.png)
![aileron_pulse](img/aileron_pulse.png)
![rudder_doublet](img/rudder_doublet.png)
![throttle_step](img/throttle_step.png)

## 差の原因

### 積分の違い（残りの差のほとんど）

コアは 0.01 s の RK4。JSBSim は多段法（Adams-Bashforth）で、既定値は角速度が 1 次のオイラー、速度が AB2、
姿勢がオイラー、位置が AB3。同じ 0.01 s で積分法だけを変えたときの、応答の RMS / range の最大値:

| JSBSim の積分 | elevator_step | elevator_doublet | aileron_pulse | rudder_doublet | throttle_step |
|---|---|---|---|---|---|
| 既定値（オイラー / AB2 / オイラー / AB3） | 0.44 | 1.43 | 1.21 | **10.5** | 0.09 |
| AB4（採用） | 0.08 | 0.17 | 0.20 | 0.20 | 0.07 |
| AB4、0.001 s（1 行に 10 フレーム） | 0.03 | 0.02 | 0.02 | 0.02 | 0.07 |

- 既定値の rudder_doublet が 10% もずれるのは、角速度を 1 次のオイラーで積分すると、減衰の弱いダッチロールの
  振幅と位相が少しずつずれ、それがバンクと高度の変化（高度 10.5%、TAS 9.9%）に広がるため。AB4 にすると消える。
  これはモデルではなく積分法の差なので、比較には AB4 を使う（`run_jsbsim.py --integrator default` で既定値も試せる）。
- 刻みを 1/10 にすると差はさらに 1/10 ほどになる。積分以外の差がほとんど残っていない証拠。
- AB4 の弱点: 指令が飛ぶと、過去の加速度からの外挿で直後の 1〜3 ステップだけ行き過ぎる。例: elevator_step の
  t = 1.01 s で q はコア 0.00129 rad/s、JSBSim 0.00297 rad/s。その後すぐ戻る。最大誤差が数% になるのはこのため。

### 地球の丸さ

`f16_sl` の地球は半径 1e10 ft の回らない球（`validation/README.md`）。30 秒で約 4.5 km 飛ぶと、局所の鉛直が
d / R = 4500 m / 3.05e9 m = 1.5e-6 rad 回る。0.001 s 刻みでも消えない throttle_step の w の差 0.068%
（最後に 1.3e-4 m/s）は、これで説明できる大きさ（150 m/s × 1.5e-6 rad ≈ 2e-4 m/s）。theta の差も同じ 1e-6 rad 台。
重力が高さで変わる分（3000 m で 2e-6）はさらに小さい。どちらも合格ラインよりずっと下。

### 高度の定義の違い（釣り合いの差の主な原因）

JSBSim は初期条件の高度（`ic/h-sl-ft`）を幾何高度として受け取り、ジオポテンシャル高度に直してから
US Standard Atmosphere 1976 を引く。コアの `Isa1976` は入力をそのままジオポテンシャル高度として使う。
そのため同じ「3000 m」でも空気の密度が違う: JSBSim 0.909261 kg/m³、コア 0.909122 kg/m³（相対 1.5e-4）。

JSBSim だけを幾何高度 3001.416 m（ジオポテンシャル高度 3000 m に当たる）で釣り合わせて確かめた。

| | 3000 m（いまの比較） | 3001.416 m |
|---|---|---|
| 釣り合いの α の差（JSBSim − コア） | −0.00081° | −0.00006° |
| throttle_step の w の生の RMS / range | 1.900% | 0.146% |
| throttle_step の w の t = 0 の差 | 0.00212 m/s | 0.00014 m/s |
| elevator_doublet の推力の生の RMS / range | 1.164% | 0.613% |

釣り合いの α の差と throttle_step の w のずれは、ほとんどこれで説明できる。elevator_doublet の推力は半分ほどが
これで、残りは別の小さな差。比較の数字を変えないため、初期条件も `Isa1976` も変えていない
（`validation/README.md` の Known differences）。

### 補間の違い

表は同じ CSV から作っており（`validation/tools/make_jsbsim_tables.py`）、どちらも表の中を線形に補間する。
0.001 s 刻みで差が 0.03% 以下まで下がること、どのシナリオでも表の範囲外に出ていないこと（コアの flags がずっと 0、
α は 2.2〜8.8°、|β| は 4.9° 以下）から、補間の違いによる差は見えていない。

## 参考: JSBSim 付属の `f16` との比較（応答の形だけ）

`validation/reference_f16.py` で、jsbsim パッケージに付いている `f16`（`jsbsim.get_default_root_dir()/aircraft/f16`）
を同じ 150 m/s、3000 m で釣り合わせ（全軸の釣り合い、エンジン作動、脚上げ、フラップ 0）、同じ大きさの入力を
パイロットの指令として入れた。各機体の釣り合いからの変化を重ねて描く。フゴイドを見るため、昇降舵ステップは
120 秒版（`validation/reference/elevator_step_120s.json`）を使った。

```
dotnet run --project headless/FlightCore.Cli -- validation/reference/elevator_step_120s.json out/elevator_step_120s_core.csv
validation/.venv/Scripts/python.exe validation/reference_f16.py run validation/reference/elevator_step_120s.json out/elevator_step_120s_f16ref.csv
validation/.venv/Scripts/python.exe validation/reference_f16.py run scenarios/elevator_doublet.json out/elevator_doublet_f16ref.csv
validation/.venv/Scripts/python.exe validation/reference_f16.py run scenarios/aileron_pulse.json out/aileron_pulse_f16ref.csv
validation/.venv/Scripts/python.exe validation/reference_f16.py plot out docs/validation/img/reference_f16.png
```

![reference_f16](img/reference_f16.png)

| モード | コア | 付属 f16 |
|---|---|---|
| 短周期（elevator_doublet の q） | +3.6 / −4.4 deg/s、一度行き過ぎて戻る | +4.2 / −3.3 deg/s、行き過ぎずに戻る |
| フゴイド（elevator_step_120s の TAS） | 周期 約 58 s、TAS −59 m/s まで | 周期 約 38 s、TAS −96 m/s まで |
| ロール（aileron_pulse） | p −41 deg/s、φ は −27° で止まる | p −31 deg/s、φ は −16° の後 8 s で −7° まで戻る |

向きと大まかな速さ（短周期は 1〜2 秒、フゴイドは数十秒、ロールは入力の間だけ速く回る）は同じ。違う理由:

- **空力が別物**: 付属 f16 は NASA の風洞データ系の表で、前縁フラップ（迎角とマッハで動く）や Mach 効果を含む。
  コアは Stevens & Lewis の簡略化した表。
- **重心と質量**: 付属 f16 は重さ 20,630 lb（燃料込み）、重心は機体自身の位置。コアは 20,500 lb、xcg 0.30。
  重心の位置は短周期の減衰と静安定を大きく変える。
- **操縦系**: 付属 f16 はフライ・バイ・ワイヤ。ピッチは `fcs/fbw-override = 1` で指令がそのまま舵（0.3 s で全舵角の
  作動速度制限つき）に行くが、ロールは override しても舵の位置がロール角速度の PID から出る（p の指令になる）。
  そのためロールの応答の形は比べられるが大きさは比べられない（+5° の指令で、付属 f16 の補助翼は 16° まで動いた）。
  ヨーもダンパーが外せないので、ラダーは比べていない。
- **舵の符号**: 補助翼は付属 f16 の指令（+ で右ロール）とコア（本の約束で + で左ロール）が逆なので、符号を変えて入れた。
  ラダーは同じ向き。
- **エンジン**: 付属 f16 は F100-PW-229 のターボファンのモデルで、スロットルと推力の対応も応答の速さも違う。
  フゴイドの周期と振幅の違いには、推力が速度で変わる分も効いていると考えられる（確かめてはいない）。

付属 f16 は「同じ機体の別の作り方」ではなく「別の F-16 のモデル」なので、数字が合わないのは当然で、合否は付けない。
