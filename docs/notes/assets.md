# 素材（3D モデルなど）とライセンス

## いまの機体の見た目
- `Assets/Scenes/FlightTest.unity` の機体は、Unity の基本図形（カプセル・箱・球）を組み合わせた**仮の形**です。
  - 胴体（長さ約 15 m）、主翼（幅 9.5 m）、水平尾翼、垂直尾翼、キャノピー。
  - 左の翼端が赤、右の翼端が緑（航空機の航法灯と同じ色）。姿勢と左右が分かるようにしています。
- 作り方: `Assets/FlightSim/Editor/FlightTestSceneBuilder.cs`（メニュー「FlightSim > Build FlightTest Scene」、またはバッチモードの `-executeMethod FlightSim.EditorTools.FlightTestSceneBuilder.Build`）。
- マテリアルは URP の Lit（`Assets/FlightSim/Materials`）。外部の素材は使っていないので、ライセンスの問題はありません。

## まだやっていないこと（自分でやる）
- [ ] New Project2 から F-16 の 3D モデルをコピーする（このパソコンには New Project2 がなかったので、Claude はコピーしていない）
- [ ] モデルの入手元とライセンスを確かめて、下の表に書く（再配布してよいか、GitHub に置いてよいか）
- [ ] Unity 6 で開いて見た目を確かめる。シェーダーが壊れていたら（ピンク色になったら）URP の Lit に置き換える
- [ ] `F16_Placeholder` の子の図形をモデルに置き換える。向きは「機首 = ローカル z+、上 = y+、右翼 = x+」に合わせる（`CoordinateBridge` がこの向きを前提にしている）

| 素材 | 入手元 | ライセンス | 再配布 | 確認した日 |
|---|---|---|---|---|
| F-16 の 3D モデル | （未記入） | （未確認） | （未確認） | |
