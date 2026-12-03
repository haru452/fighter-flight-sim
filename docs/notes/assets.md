# 素材（3D モデルなど）とライセンス

## いまの機体の見た目
- `Assets/Scenes/FlightTest.unity` の機体の見た目は、Raptor3D の **FA_N26**（`Assets/Raptor3D/FA_N26/0_Prefabs/FA_N26_Color_0_Prefab.prefab`）です。
  - 尾翼が 2 枚ある戦闘機のモデルで、F-16 そのものではありません。飛び方（物理）は F-16 のデータで計算していて、見た目とは関係しません。
  - 大きさ（バッチモードで測った値）: 長さ 20.8 m、翼幅 14.1 m、高さ 4.7 m。長さがもっともらしい（10〜25 m）ので、元の大きさのまま使っています。
  - 向き: モデルはもともと「機首 = ローカル z+、上 = y+、右翼 = x+」なので、回転はしていません（`CoordinateBridge` がこの向きを前提にしている）。
  - モデルの中心（バウンディングボックスの中心）を機体の原点に合わせています。
  - 当たり判定（Collider）と Rigidbody はモデルから外しています（物理は FlightCore が計算する）。
- 作り方: `Assets/FlightSim/Editor/FlightTestSceneBuilder.cs`（メニュー「FlightSim > Build FlightTest Scene」、またはバッチモードの `-executeMethod FlightSim.EditorTools.FlightTestSceneBuilder.Build`）。
- 後ろからのカメラの距離とコックピットカメラの位置は、モデルの大きさに合わせてこのスクリプトが決めます。
  - コックピットカメラはキャノピーの上、約 0.5 m に置いています。キャノピーの中に置くと、機首が見えませんでした。

## マテリアルを URP 用に変えたこと
- FA_N26 のマテリアルは元は組み込みの Standard シェーダーで、URP ではピンク色になっていました。
- `Assets/FlightSim/Editor/Raptor3DMaterialConverter.cs` で **Universal Render Pipeline/Lit** に変えました。
  - メニュー「FlightSim > Convert Raptor3D Materials to URP」、またはバッチモードの `-executeMethod FlightSim.EditorTools.Raptor3DMaterialConverter.Convert` で動きます。
  - 中では URP の変換の仕組み（`StandardUpgrader`）を使い、そのあと法線マップと発光（Emission）の設定を整えています。
  - 対象は `Materials/LOD0`、`Materials/LOD1` の 10 個と、デモシーン用の `Scenes/Material/Terrain.mat` の 1 個です。
  - もう一度動かしても、すでに URP のマテリアルは飛ばすので問題ありません。
- **変えたマテリアルは `Assets/Raptor3D` の中にあるので、リポジトリには入っていません**（下を参照）。別のパソコンでモデルを入れ直したら、この変換をもう一度動かします。

## モデルがないとき（リポジトリを新しく clone したときなど）
- `Assets/Raptor3D` は `.gitignore` で外していて、リポジトリには入っていません。
- シーンを作り直すとき、モデルがなければ、Unity の基本図形で作った**仮の形**（`Placeholder`）を使います。
  - 胴体（長さ約 15 m）、主翼（幅 9.5 m）、水平尾翼、垂直尾翼、キャノピー。
  - 左の翼端が赤、右の翼端が緑（航空機の航法灯と同じ色）。姿勢と左右が分かるようにしています。
- リポジトリにあるシーンにはモデルと仮の形の両方が入っています。再生したとき、モデルのメッシュが読めなければ、
  `AircraftVisualFallback` が仮の形に切り替えます。

## ライセンス（自分で確かめる）
- `Assets/Raptor3D` の中に、ライセンスや説明（readme）のファイルは見つかりませんでした。
- ライセンスは**未確認**です。Unity Asset Store から入れたものなら、おそらく Asset Store の EULA（利用規約）が当てはまりますが、入手元と条件は自分で確かめてください。
- 再配布してよいか分からないので、`Assets/Raptor3D` はリポジトリに入れていません。

| 素材 | 入手元 | ライセンス | 再配布 | 確認した日 |
|---|---|---|---|---|
| Raptor3D FA_N26 | （未確認。Unity Asset Store か？） | （未確認。Asset Store EULA か？） | しない（リポジトリに入れない） | |
