# 作業手順

## 環境

- Unity 6000.7.0b11、URP 17.7.0、Recorder 5.1.8、glTFast 6.21.0、com.unity.pipeline 1.0.0（エージェントからの Editor 操作用）
- macOS（Apple Silicon、Metal）。Color Space は Linear。
- Python 3（numpy、scipy、Pillow）、ffmpeg、Google Chrome（マニュアルのキャプチャ）
- エージェントは `unity` CLI で Editor を操作します。毎回 `--project-path "$(pwd)"` を付けてください。

```bash
P=$(pwd)
unity open "$P" --editor-version 6000.7.0b11 --args -automated --until-ready
unity command editor set_auto_tick --enabled true --project-path "$P"
unity status --project-path "$P"
```

## シーンの再構築

```bash
unity command script run --file AgentScripts/Build.cs --entry Build.All --timeout 300 --project-path "$P"
```

`Build.All` の処理:
1. `ProjectSettings`: URP アセット（MSAA 4x、HDR、影）、レンダラー 2 つ（Default: SSAO + SSR（After Opaque）、Plain: なし）、Forward+
2. `AudioImport`: ナレーション 12 本のインポート設定
3. `TextureImport`: ドット絵（ポイントフィルター、ミップなし）、コイン、濡れた路面、氷、マニュアルのページ
4. `Meshes`: 角丸メッシュ、Disc、Ring、コイン
5. `Materials`: パレット、床、氷、コイン、濡れた路面、ネオン、鏡、ドット絵のスプライト
6. `Profiles.All`: ボリュームプロファイル（Base / SSR / Coin / Night、毎回作り直す）
7. `PanelSettingsSetup`、`Scene`: シーン全体を新規作成して `Assets/Scenes/Main.unity` に保存

`--dry-run true` でコンパイルチェックだけ行えます。ランタイムの C# を変えたら、先に再コンパイルが必要です（Build.cs はランタイムの型を参照するため）。

```bash
unity command script recompile --project-path "$P"
unity command script recompile_status --project-path "$P"   # completed になるまで
```

**注意**: `Profiles.All` だけを単独で実行すると、プロファイルが作り直されて GUID が変わり、シーンの Volume からの参照が切れます。必ず `Build.All` で作り直してください。

## テクスチャの生成

```bash
python3 AgentScripts/textures.py pixel   # ドット絵一式 → Assets/Textures/Pixel/
python3 AgentScripts/textures.py coin    # コインの表裏 → Assets/Textures/CoinFront.png, CoinBack.png
python3 AgentScripts/textures.py wet     # 濡れた路面 → WetAlbedo / WetNormal / WetMask、NightFade
python3 AgentScripts/textures.py fade    # 夜の遠景を闇に落とす板のアルファ → NightFade
python3 AgentScripts/textures.py ice     # 氷の表面 → IceSurface.png
python3 AgentScripts/textures.py all
```

- ドット絵の猫は、楕円と三角形の組み合わせを 1 ピクセルずつ判定して塗り、3 段階の陰影、パーツ間の内側の線、外側の輪郭線を付けて作っています（`cat_frame`）。コマは横に並べたシート（24×26 × 8 コマ）です。
- ノイズは周波数空間でフィルターをかけた周期的なノイズ（`periodic_noise`）なので、どのテクスチャも継ぎ目なくタイルできます。
- 生成後は `Build.All`（またはその中の `TextureImport`）でインポート設定を反映してください。

マニュアルのページを撮り直す場合（Cookie バナーが下に出るので、切り出しで避ける）:

```bash
"/Applications/Google Chrome.app/Contents/MacOS/Google Chrome" --headless=new --user-data-dir=<一時フォルダ> \
  --hide-scrollbars --window-size=1200,1500 --force-device-scale-factor=2 --virtual-time-budget=10000 \
  --screenshot=References/ManualSSR.png "https://docs.unity.com/en-us/engine/6000.7/manual/lighting-overview/lighting/reflection-probes/ssr"
python3 -c "
from PIL import Image
src = Image.open('References/ManualSSR.png').convert('RGB')
out = Image.new('RGB', (1900, 1900), src.getpixel((2300, 700)))
out.paste(src.crop((500, 180, 2400, 1960)), (0, 120))   # 本文だけ、上に余白（チャンネルのロゴ用）
out.save('Assets/Textures/ManualPage.png')"
```

`--user-data-dir` を付けないと、普段使っている Chrome のプロファイルと衝突して止まることがあります。

## プレビュー（Edit Mode）

`Sequencer` は `[ExecuteAlways]` です。Inspector で `PreviewTime` を動かすと、Edit Mode でもその時刻の絵が Game View に出ます。

```bash
unity command script run --file AgentScripts/Preview.cs --entry Preview.SetGameViewSize --args '[1080, 1080]' --project-path "$P"
unity command script run --file AgentScripts/Preview.cs --entry Preview.Starts --project-path "$P"      # 各ショットの開始時刻
unity command script run --file AgentScripts/Preview.cs --entry Preview.At --args '[25.4]' --project-path "$P"
unity command capture game_view --width 1080 --height 1080 --output-path Screenshots/x.png --project-path "$P"
AgentScripts/sheet.sh <name> <列数> 2.0 7.8 12.0 ...   # → Screenshots/<name>.png（コンタクトシート）
```

## 録画

- 本番: `SSR Short > Record Movie` → `Recordings/SsrShort_KO_<Take>.mp4`（韓国語版。日本語版は `SsrShort_<Take>.mp4`。2160×2160、60 fps、100 Mbps、約 800 MB、約 80 秒）
- ドラフト: `SSR Short > Record Draft` → `Recordings/SsrShort_KO_Draft_<Take>.mp4`（1080p、25 Mbps、約 70 秒）

```bash
unity command editor.playmode set_run_in_background --enabled true --project-path "$P"
unity command script eval 'UnityEditor.EditorApplication.ExecuteMenuItem("SSR Short/Record Movie"); return "ok";' --project-path "$P"
unity command editor status --project-path "$P"   # playMode: stopped になったら終わり
```

録画後、`AgentScripts/master.py` が自動で走り、`<録画名>_YT.mp4` を書き出します（約 30 秒）。処理内容は参照プロジェクトと同じです（オーバーレイ、最後の 0.5 秒の黒フェード、BGM -25 dB、-14 LUFS、トゥルーピーク -1 dBTP 以下）。映像のビットレートは、画素あたり・コマあたりで Recorder と同じになるよう計算しています（2160p60 で 100 Mbps）。

```bash
python3 AgentScripts/master.py Recordings/SsrShort_001.mp4   # 手動で実行する場合
```

### 動画の検証

```bash
ffprobe -v error -show_entries format=duration:stream=codec_name,width,height,r_frame_rate,nb_frames -of compact Recordings/SsrShort_001_YT.mp4
ffmpeg -v error -y -i Recordings/SsrShort_001_YT.mp4 -vf "select='eq(n\,150)+eq(n\,1560)',scale=540:540,tile=2x1" -frames:v 1 Screenshots/check.png
```

ナレーションの発話開始位置（期待値、秒）: 0.50, 4.92（02 は先頭に 0.26 秒の無音）, 10.35, 14.80, 22.88, 29.50, 36.87, 42.65, 49.87, 56.33, 61.52, 65.45（韓国語版。クリップの再生開始位置。日本語版は 0.50, 4.83, 10.00, 14.17, 21.60, 28.20, 35.73, 41.07, 46.88, 52.37, 57.68, 61.33）。韓国語版のドラフトでは、録画の音声と各クリップの相互相関で −21〜0 ms で一致しました。

## 字幕タイミングの再計算

`AgentScripts/align.py`（参照プロジェクトと同じツール、`SEGS` を今回の台本に合わせて書き換え済み）。韓国語版では `say -v Yuna`（スクリプト冒頭の `VOICE`）で合成します。2 番目の引数で話速を指定できます（既定 230）。

```bash
python3 AgentScripts/align.py References/narration [話速]
```

- `SEGS` は読みで書きます（「Unity」は「유니티」、「6.7」は「육 점 칠」、「SSR」は「에스에스알」、「2D」は「투디」）。
- `say` は並列に実行しないでください（空の音声ファイルができる）。
- 韓国語版では、長い無音の前後で DTW の境界が 0.2〜0.4 秒早く出ることがありました。話速を変えて何度か実行し、近くに無音区間があれば、その無音が明けた時刻を字幕の開始にしています。無音がない境界は、語単位の `SEGS` での照合や、RMS の山（音節）の数で確かめました（例: 10 の「뒷면의」以降は 12 音節で、2.12〜2.19 秒の無音の後に山がちょうど 12 個ある）。

## ハマりどころ

- **SSR の厚みは相対値**: `objectThickness` はカメラからの距離に対する比率です（0.01 = 距離の 1%）。大きくすると、物体の背後を通る光線まで当たりになり、反射に縦筋が出ます。
- **厚みは 2 段階**: 粗い判定は `objectThickness`、精密化の最後の判定は `objectThickness × finalThicknessMultiplier`（既定 0.2）です。手前の面の裏を通る光線は最後の判定で落とされるので、`objectThickness` だけを上げても隙間はほとんど埋まりません（0.04 でも変化なし）。隙間を埋めたいときは `finalThicknessMultiplier` を 1 にします。
- **テクスチャへの描画と MSAA**: URP は、カメラの描画先がテクスチャのとき、MSAA のサンプル数を URP アセットではなくそのテクスチャの `antiAliasing` から取ります。MSAA なしのテクスチャに `SubmitRenderRequest` すると、アセットで MSAA 4x にしていても AA はかかりません（セッション 9 まで全ショットがこの状態だった）。
- **SSAO の設定はボリュームから**: URP 17.7 の SSAO フィーチャーは、フィーチャー自体の設定（`m_Settings`）を読みません。`ScreenSpaceAmbientOcclusionVolumeOverride` をプロファイルに入れて設定します（`Profiles.AO`）。入れていないと URP の既定値（GTAO Medium、強さ 0.4）で動きます。
- **SSR の既定モード**: 前フレームの色と動きベクトルを使うので、1 フレームに何度も描画したり、時刻を飛ばしたりすると結果がずれます。このプロジェクトでは `After Opaque` にしています。
- **SSR とラフネス**: ガウスぼかしの半径は、画面上の大きさ（平滑度と `roughnessScale` で決まる）です。既定の強さ（`roughnessScale` 0）だと、平滑度 0.96 でもかなりぼけ、接地部の反射が薄くなります。`contactHardeningScale` を上げると、接地部（光線が短い所）だけくっきりします。解像度によらず、画面に対して同じ割合でぼけます（1080p と 2160p で確認）。
- **Hi-Z マーチング**: 反射の縁に毛羽立った縦筋が出ました。Linear（256 ステップ）にすると目立たなくなります。
- **平面反射のカメラは普通のカメラに**: 反射行列をかけたビューは裏返し（三角形の向きが逆）です。ビュー行列や投影行列を上書きして辻褄を合わせると（反射行列入りのビュー行列＋左右反転の投影など）、像は正しくても SSAO（GTAO）が遮蔽を過大に計算し、鏡像だけ陰影が暗く硬くなります。左右反転をビュー側にかけると普通の剛体の姿勢になるので、Transform をその姿勢に置き、行列は上書きしません（Architecture.md）。
- **斜めのニアクリップと SSAO**: 反射カメラに `CalculateObliqueMatrix` の投影を使うと、SSAO（GTAO）が深度を正しく線形化できず、まだらで不安定な遮蔽になります。SSAO はもともと最高のプリセット（High: 最大のサンプル数、バイラテラルぼかし、縮小なし）で、深度の復元そのものが誤っているので、品質の設定では直りません。影（シャドウマップ）は無関係でした（反射カメラの影を切っても変わらない）。通常の投影にして、ニアクリップを鏡面の手前に置いています（Architecture.md）。
- **環境光の切り替え**: Trilight の色を設定すると、Unity は環境光プローブをその場で計算し直します。ショットごとに `SceneLook.Apply` で切り替えて問題ありません。
- **影を受けるかどうかはマテリアルで**: URP では `MeshRenderer.receiveShadows` が効きません。Lit マテリアルの `_ReceiveShadows`（キーワード `_RECEIVE_SHADOWS_OFF`）で切り替えます。
- **プレビューのキャッシュ**: `ViewRenderer` は同じ時刻・同じサイズなら描き直しません。キャッシュはショットごとにあります。シーンやマテリアル、ボリュームプロファイルを Editor 上で変えて同じ時刻を見比べるときは、見たいショットごとに、いったん別の時刻（例: +0.001 秒）を描いてから戻してください（`Build.All` のあとはシーンが作り直されるので不要）。
- **反転コピーの照明**: スケール y = −1 のコピーは法線も反転するので、光の当たり方は本物の鏡像とは逆になります。氷越しに見る程度なら目立ちません。
- **Edit Mode での画面サイズ**: `Handles.GetMainGameViewSize()` を使っています（参照プロジェクトと同じ）。
- **ヘッドレス Chrome**: `--user-data-dir` を指定しないと終わらないことがあります。
