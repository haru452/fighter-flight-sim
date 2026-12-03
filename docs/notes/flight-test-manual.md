# Unity で手で飛ばして確かめる手順（Task 12 の Step 5）

## 準備
1. Unity で `Assets/Scenes/FlightTest.unity` を開いて、再生ボタンを押す。
2. 機体は高度 3,000 m・速度 150 m/s で、まっすぐ水平に飛ぶ状態（トリム）から始まる。重心は 0.30（安定する側）。
3. 左上に数値（デバッグ表示）が出る。

## キーの割り当て
| 操作 | キーボード | ゲームパッド | ジョイスティック |
|---|---|---|---|
| 機首を上げる / 下げる | S または ↓ / W または ↑ | 左スティックを手前 / 奥 | スティックを手前 / 奥 |
| 右に傾ける / 左に傾ける | D または → / A または ← | 左スティック右 / 左 | スティック右 / 左 |
| 機首を右 / 左に向ける（ラダー） | E / Q | RB / LB | ひねり |
| スロットルを上げる / 下げる | 左 Shift または = / 左 Ctrl または - | RT / LT | ハットの上 / 下 |
| 記録の開始・終了 | R | Start | |
| カメラの切り替え（後ろ ⇔ コックピット） | C | Select | |
| 最初の状態に戻す | Backspace | Y | |

- 舵はキーを離すとトリムの位置に戻る。キーを押しているあいだは舵いっぱい。
- スロットルは押しているあいだ 1 秒に 50% ずつ変わる。

## 確かめること（チェックリスト）
- [ ] **ピッチ**: S（↓）を押すと機首が上がる。表示の Pitch（Roll/Pitch/Yaw の真ん中）が増え、Elevator がマイナスになる。
- [ ] **ロール**: D（→）を押すと右の翼（緑）が下がり、Roll がプラスになる。A で逆。
- [ ] **ヨー**: E を押すと機首が右に向き、Yaw が増える。Q で逆。
- [ ] **スロットル**: Shift を押し続けると Throttle と power が上がり、少しして TAS（速度）が増える。Ctrl で下がる。
- [ ] **データ範囲外の印**: S を押し続けて急に引き起こす。Alpha（迎え角）が 45° を超えると、Alpha の値と右上の「DATA OUT OF RANGE」が**赤**になる。
- [ ] **カメラ**: C で後ろからの視点とコックピット視点が切り替わる。
- [ ] **記録と比べる**:
  1. R で記録を始める（左上に赤い「REC」と秒数が出る）。少し飛んでから、もう一度 R で止める。
  2. 左上の「saved:」に出た場所に `flight_日付_時刻.csv` ができている（`Application.persistentDataPath`。Windows では普通 `C:\Users\<名前>\AppData\LocalLow\<会社名>\ml-aircraft`）。
  3. 列・単位・書式は headless の CSV（`CsvLog`）と同じで、t は記録を始めた時を 0 とする。
     `compare.py` は 2 つの CSV の行数と時刻がそろっていることを求めるので、記録の長さを headless の CSV に合わせて切ってから並べる:
     ```
     python -c "import pandas as pd; pd.read_csv('<記録した CSV>').head(3001).to_csv('out/unity_rec.csv', index=False)"
     python validation/compare.py out/unity_rec.csv out/elevator_step.csv --plot out/unity_vs_headless.png
     ```
     （30 秒以上記録しておく。手で飛ばした記録は動きが違うので、数値の一致ではなく「同じ列として読めるか」を見る。）

## うまくいかないとき
- 左上に「Start failed」と赤で出る: F-16 のデータ（`Assets/StreamingAssets/FlightData/f16`）が読めていない。
- 機体がすぐ遠くへ行ってしまう: 地面は 40 km 四方しかない（150 m/s で約 2 分で端に着く）。Backspace で最初に戻す。
