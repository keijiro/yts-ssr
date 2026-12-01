# アーキテクチャ

ランタイムのコードは `Assets/Scripts/`（名前空間 `SsrShort`）、エディター拡張は `Assets/Scripts/Editor/`、シェーダーは `Assets/Shaders/` にあります。アセンブリ定義（asmdef）は使っていないので、すべて Assembly-CSharp に入ります。

## 全体の流れ

```
Sequencer (LateUpdate)
  ├─ 現在時刻からアクティブなショットを選ぶ
  │    ├─ 他のショットの GameObject は非アクティブ
  │    └─ 共有オブジェクト（Arena、Character）は、そのショットの Shared に含まれるものだけ表示
  ├─ ナレーションを再生（AudioSource）
  ├─ Shot.Render(localTime, ShotContext)
  │    LiveShot:
  │     ├─ SceneLook（環境光、フォグ）を RenderSettings に適用
  │     ├─ ViewRenderer: EvaluateScene(sceneTime) → (PlanarMirror の反射描画) → カメラを 1 回描画
  │     ├─ ViewDirector: ズーム／縮小／ハイライトのパラメーターとマーカー（丸と矢印）を計算
  │     └─ CompositeTarget: Composite.shader で画面サイズのテクスチャに合成 → Compositor
  │    ImageShot: 静止画（マニュアルのページ）をゆっくりズームして合成 → Compositor
  └─ Compositor.SetCaption（字幕）
```

画面への出力は UI Toolkit です。`Display Camera` は何も描画しないカメラ（Culling Mask = Nothing）で、その上の UI Toolkit のパネルに、合成済みのテクスチャ（`view` 要素の背景）、マーカー（`markers` 要素、ベクター描画）、字幕を表示します。Recorder は Game View をキャプチャします。チャンネルのオーバーレイと最後の黒フェードは録画後に master.py が加えます。

## 時間モデル

- シーン内のすべての動きは **時刻の純関数** です（`TimeAnimator.Evaluate(float time)`）。前フレームの状態に依存しないので、Edit Mode で任意の時刻を表示でき、録画とプレビューが一致します。
- **シーン時刻**は `Shot.SceneTime(local) = TimeOffset + local` です。`FreezeStart`〜`FreezeEnd`（ローカル時刻）の間は止まります。これで、続きのショットが同じシーンを途切れずに続けたり（4 → 5 → 6、8 → 9、11 → 12）、途中で静止したり（5・6）できます。`TimeOffset` は Build.cs が、前のショットの尺（60 fps の格子に丸めた値）から計算しています。
- ショットの境界は 1/60 秒の格子に丸めています（`Sequencer.UpdateTimeline`）。Play Mode の時刻は `Time.timeAsDouble - _origin` です。Recorder が `captureDeltaTime` を固定するので、録画中は 1 コマごとに 1/60 秒ずつ正確に進みます。
- ナレーションは、ショットの区間に入ったところでシークして再生します（参照プロジェクトと同じ）。

## 描画（`ViewRenderer.cs`）

- カメラコンポーネントは無効（`enabled = false`）にしてあり、`RenderPipeline.SubmitRenderRequest` で RGBA16F のテクスチャに 1 回だけ描画します。同じ (時刻, サイズ) が続くとき（静止中、Edit Mode で同じ時刻を表示し続けるとき）は描画を省きます。
- AA は URP アセットの MSAA 4x です。カメラの `dithering` をオンにしています（最終パスで 8 bit 境界の段差を散らす。録画のビットレートを高くしているのはこのディザを残すため）。
- ドット絵のショットは `LiveShot.PixelSize`（144×144）で描画します。ポイントフィルターのテクスチャを、合成シェーダーでくっきり 15 倍に拡大します。

## 合成（`ViewComposite.cs`、`Composite.shader`、`ViewDirector.cs`）

`CompositeParams` の内容:
- `ViewRect`: 表示するソースの範囲（ズーム）
- `Shrink`: 画面内での表示サイズ（周りは黒）
- `Sharp`: 1 のとき、拡大してもテクセルの境界がくっきり見えるサンプリング（ポイントサンプリング＋1 画面ピクセル幅の AA）。0 のときはトライリニア（マニュアルのページ）
- `Spot*`: 角丸の矩形の外側を暗くするハイライト

`ViewDirector` はショットのローカル時刻から、これらのパラメーターと UI のマーカーを決めます。
- **クローズアップ**: `TargetSpace` / `TargetLocal`（キャラクターのメッシュの頂点）を `FocusTime`（静止したシーン時刻）で評価し、その点と、床（y = 0）に対する鏡像を画面に投影します。2 点の中点を、画面の `FocusAnchor`（既定は上から 40%。ショット 5・6 は 37%）へ寄せながら `ZoomFactor` 倍までズームします（`CompositeParams.ZoomRect`）。丸の半径は `CircleRadius`（ソースのピクセル単位）×倍率です。
- **縮小**: `ShrinkFrom` → `ShrinkTo`（smootherstep）
- **ハイライト**: `SpotTargets`（キャラクターのレンダラー）のバウンディングボックスの 8 頂点（反射像のときは y を反転）を投影した矩形に、余白を足したものです。`Spots` のキーで実像から反射像へ 0.5 秒で移動します。`SpotOn` / `SpotOff` で 0.4 秒かけてフェードします。

マーカー（`MarkerLayer`、`Compositor.cs`）は Painter2D で描いています。黄色の丸（影付き）が弾むように現れ、実像のピクセルから反射像のピクセルへ矢印が伸びます（`MarkerState` の A が始点、B が終点）。

## 平面反射（`PlanarMirror.cs`、`Mirror.shader`）

- 鏡面（Disc メッシュ、−Z 向き）を平面として反射行列 R を作り、反射カメラのビュー行列を `V × R` にします。
- 投影は通常の透視投影で、ニアクリップを鏡面の最も手前の点の深度（鏡のメッシュの頂点から毎フレーム計算）のわずかに手前に置きます。鏡面での斜めのニアクリップ（`CalculateObliqueMatrix`）は使いません。SSAO（GTAO）は通常の投影を前提に深度からビュー空間の位置を復元するので、斜めの投影だと遮蔽が誤って計算され、まだらな影がカメラの動きに合わせてチラつきます（ショット 1 の鏡像の首元）。反射カメラの `nearClipPlane` / `farClipPlane` も投影と同じ値にします（URP は `_ZBufferParams` をこれらから作る）。
- 通常の投影では、ニアクリップと鏡面の間（鏡に対して斜めに見るときのくさび形の領域）にあるものが写り込みます。ここに入るのは鏡のすぐ裏の裏板だけなので、`HiddenInReflection` に入れ、反射の描画中だけ `ShadowsOnly` にしています（影は落とすので、反射の中の影は実像と一致する）。
- 反射したビューは三角形の向きが逆になります。カリングを反転する代わりに、投影行列を左右反転（`Scale(-1, 1, 1)`）して向きを戻しています。鏡のシェーダーは同じ反転済みの行列（`_MirrorMatrix`）で投影してテクスチャを引くので、像は正しい向きになります。
- 反射カメラはポストエフェクトなし、メインカメラと同じ描画タイミングで、メインの描画の直前に描きます（`ViewRenderer` の preRender）。

## SSR の設定（Build.cs の `Profiles`）

- レンダラー 0（Default）: SSAO と SSR（`afterOpaque = true`）。SSAO の設定は URP 17.7 ではボリューム（`ScreenSpaceAmbientOcclusionVolumeOverride`）からしか読まれません（フィーチャー側の設定は無視される）。昼の `Base` は GTAO（High、強さ 1.0、半径 0.6、直接光への影響 0.3）、`Night` は URP の既定値（GTAO Medium、0.4、0.3、0.25）を明示しています。レンダラー 1（Plain）: フィーチャーなし（ドット絵のカメラ用）。どちらも Forward+。
- ボリューム: グローバルの `Base` プロファイルで SSR を無効にし、SSR を使うショットだけ、子の Volume（優先度 10）で有効にします。

| プロファイル | 使うショット | 主な値 |
|---|---|---|
| SSR | 4〜6、8・9 | 強さ 0.72、厚み 0.025、細かい判定なし（finalThicknessMultiplier 1）、ガウスぼかし（roughnessScale −1、接地のくっきり化なし）。厚みで、カメラから見えない部分（あごの下、脚の間）を手前の面の色で埋め、そのにじみ（縦筋）をぼかしでならす |
| Coin | 10 | 強さ 0.85、ラフネスのぼかしなし、厚み 0.012 |
| Night | 11・12 | 強さ 1.0、ガウスぼかし、最小平滑度 0.55〜0.8（水たまりだけが映る）、厚み 0.01。AgX トーンマッピング、Bloom 0.3（しきい値 1.2、広がり 0.5）、ビネット 0.32 |

共通の設定: Full 解像度、Linear マーチング（最大 256 ステップ、レイ長 12 m、精密化 8 回、最終の厚み倍率 0.2）、画面端のフェード 0.06、時間方向のフィルターはオフ。

- **トーンマッピング**: 昼の `Base` は None（パステルの色をそのまま出す）。グレーディングは控えめ（Contrast 0、Saturation 14）で、Bloom（しきい値 0.8、強さ 0.35、広がり 0.75）で明るい面にうっすらとにじみを足しています。昼にも AgX を試しましたが、補正してもくすむので見送りました（History.md のセッション 3）。夜のショットだけ `Night` で AgX にしています（ネオンの芯が白へ飛び、周りに色の光が残るので「光っている」ように見える）。URP アセットのカラーグレーディングは LDR モードのままで、AgX は Uber パスで適用されます（Contrast / Mid Grey のパラメーターも有効）。`ColorAdjustments` の Contrast / Saturation はトーンマッピングの後にかかります。

## ライティング

- **昼のショット**: References/concept.png のルック（明るいパステル、淡く柔らかい影）に合わせています。太陽（Directional）はショットごとに子オブジェクトとして置きます（`Shots.Sun(親, Pitch, Yaw)`、強さ 0.75、色 #FFEDE4（ピンク寄りの暖色）、影の強さ 1）。カメラの真後ろからの順光にならないよう、ショットごとに向きを決めています。環境光（`SceneLook` の Trilight、空 (0.87, 0.88, 0.94)）を強くして影を明るく保ち、影の色は環境光の青みで少し寒色に寄せています（影の明るさは日なたの約 55%）。環境光に緑を入れると、キャラクターの肌が黄色く寄るので、空と地平線はほぼ無彩色（わずかにラベンダー）、地面だけミントにしています。
- **柔らかい影**: URP には影のぼけ幅の設定がないので、メインライトのシャドウマップを 1024（距離 24 m、カスケード 1）に下げ、High（7×7 のテント）のフィルターで半影を広げています。接地の陰影は GTAO で出します。
- **夜のショット**: 環境光はほぼゼロ。キーライトは左上の街灯（Spot、強さ 40、角度 46°、ソフトシャドウ）で、キャラクターの影が路面に落ちます。月明かり（Directional 0.15）は奥からの逆光（青い縁と、濡れた路面のつや）。キャラクターの後ろにピンクとシアンの点光源を置いて、輪郭に色を付けています。

- **厚みは相対値です**（カメラからの距離に対する比率。0.01 = 距離の 1%）。6 m 先で 0.03 にすると 18 cm 相当になり、キャラクターの背後を通る光線まで当たりと判定されて、反射の下に箱状の縦筋が出ました。
- Hi-Z マーチングは、反射の縁に毛羽立ったような縦筋が出たので、Linear にしています。

## アニメーター（`TimeAnimator` の派生クラス）

| クラス | 役割 |
|---|---|
| `OrbitCamera` | 注視点の周りの軌道カメラ。Yaw の速度、プッシュイン、各値に加算するカーブ（`TiltCurve` はショット 9 のカメラの首振り） |
| `CharacterIdle` | 立ちポーズ。左右の揺れ、首の傾き、前傾（鏡台を覗き込む）、呼吸 |
| `CharacterDance` | 拍（110 BPM）に合わせたダンス。毎拍のホップ、左右のステップと傾き、ターン、8 拍ごとの 2 拍分のスピンジャンプ |
| `MirrorCopy` | 古典的な手法の実演。コピーが横へ滑り出て、床を軸に反転し（スケール y）、本体の真下へ戻る。反転後は回転も鏡像（四元数の x, z を反転）にして、本体の動きを鏡のように追う |
| `PixelActor` | ドット絵キャラクター。キー（Idle / Walk / Slide / Jump）で動き、歩きのコマは移動量で進む。座標は 1 ピクセルの格子に揃える。反射スプライトは地面の線で上下反転 |
| `PixelDrift` | ドット絵の雲の流れ（格子に揃える） |
| `CoinFlip` | 浮遊するコイン。一定間隔でホップしながら 180° ひっくり返る |
| `PropMotion` | 小物の動き（夜のシーンの光る玉の上下動） |

キャラクターは全ショットで共有する 1 体です（`Character` のルートは足元が原点、子の `Model` を y = 0.5、Yaw 90° に配置）。ショット 2 の反転コピー（`Character Copy`）だけはショットの子です。

## 録画（`Assets/Scripts/Editor/MovieRecording.cs`）

参照プロジェクトと同じ仕組みです（Play Mode に入る → Recorder で Game View と音声を録る → 終わったら Play Mode を抜ける → master.py）。変更点は次のとおりです。
- メニューは `SSR Short/Record Movie`、`Record Draft`。出力は `Recordings/SsrShort_<Take>.mp4`、`Recordings/SsrShort_Draft_<Take>.mp4`。
- 60 fps。ビットレートは本番 100 Mbps、ドラフト 25 Mbps（画素あたりは同じ）。
- サンプル数の倍率（アキュムレーション用）は廃止。ドラフトは解像度だけ下げます。
