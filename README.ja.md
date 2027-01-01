# VURST

<img src="brand/icon.png" width="96" alt="VURST logo">
Windows向けVRMアバタースタジオ。Unity 6000.3.6f1、URP、UI Toolkit、UniVRM 0.131.5、KlakSpout 2.0.6。
## 土台
Unity Hubで開き、Assets/VURST/Scenes/Studio.unityをPlay Modeで起動する。ローカルのVRMを読み込み、カメラ・背景を調整する。マイク音量LipSync・Spoutは利用者が有効化したときだけ動く。操作UIはSpout映像に含まない。
Studioはシーン・アバター・トラッキング・校正・音声・出力のタブ構成。Inspectorは開閉でき、ヘッダーのカメラ・マイク・Spoutボタンで直接ON/OFFする。終了要求時は入力・出力とワーカーの停止を先に行う。仮想カメラはドラッグで回転・移動・拡大縮小でき、説明は項目横のヘルプで開ける。校正画面では配信用カメラと独立したローカル3Dビューで物理カメラの位置・角度を編集できる。実カメラの向き補正済み全体映像と、設定した物理カメラの位置・角度・FOVから描画したアバターを並べて比較できる。比較はローカル表示のみで、カメラの自動起動は行わず、推論用Cropの影響を受けない。カメラプレビューから推論前のCrop範囲を指定できる。

WindowsではMedia Foundationを優先し、ネイティブ入力が利用できない場合は完全停止後にUnity WebCamTextureへフォールバックする。現在の取得フォーマットにカメラ内部パラメータがある場合は水平・垂直FOVを自動算出し、非対応機種では手動入力を残す。解像度だけからFOVを推測しない。

設定はユーザーのアプリデータ領域にあるバージョン付きstudio-settings.jsonへ自動保存し、前回正常に読み込んだローカルVRMも復元する。カメラ・マイク・トラッキング・Spoutは毎回明示的にONにする。ニュートラル基準はセッション内のみとし、入力画像や音声は保存しない。

顔・手トラッキングは独立したMediaPipe Sensingサービスをオプションで利用できる。個人のVRMやモデル重みは同梱せず、映像や音声を外部送信しない。
全身トラッキング、NDI、アニメーション適用は後回し。

## 検証
Windows実行ファイルはBuild/VURST.exe（生成物、コミット対象外）。Unityのバッチ実行でVurst.Editor.StudioBootstrap.BuildWindowsを呼ぶ。実行ファイルに -batchmode -force-d3d11 -vurst-smoke を指定するとGPU出力の透過・単色、初期入力停止、トラッキングのデータ境界を検証する。さらに -vurst-test-vrm に許可されたローカルVRMのパスを指定すると実際の読み込み、表情設定、描画画素、誤読込時の元モデル保持を確認する。マイク・カメラは動作させない。OBS受信とライブトラッキングは別途実機検証する。

## アーキテクチャ
[Plugin SDK・サービス・ドライバーの目標構成](docs/architecture.ja.md)を参照。

## ライセンス
VURSTの独自ソースとドキュメントはMIT。 [LICENSE.md](LICENSE.md) と [外部ソフトウェアの通知](THIRD_PARTY_NOTICES.md) を参照。

カメラ入力は公式service-cameraパッケージ。Refreshからデバイスを選び、明示的に有効化する。フレームは次のセンシング接続用にメモリ内のみで扱い、カメラ映像自体はOBSに送らない。実機検証は明示的に行う。

## ローカルSensing（オプション）
Unityを閉じて PowerShell で `./scripts/enable-sensing.ps1` を実行する。公式パッケージ・モデルのハッシュを検証してローカルmanifestへ追加する。Unityでカメラを選択・有効化した後、顔・手トラッキングを明示的に有効化する。初期状態では全入力停止。モデルや設定変更はコミットしない。-Disable でオプション依存を外せる。

独立ワーカーで最新フレームのみを選択した頻度で推論する。カメラの入力解像度・FPS、推論の最大解像度・FPS、アバター出力解像度・描画FPSは独立して設定できる。FPSは要求値であり実測値を保証しない。診断表示には描画・取得・推論の実測値を出し、プレビューの向き補正・縮小はGPUシェーダーで処理する。口・左右瞬き・3D頭部姿勢・相対的な視線をVRMに反映する。マイクLipSync有効時は口をマイクが制御。手は左右各15関節の屈曲をVRMの正規化コントロールリグへ反映する。物理カメラの取付角度・ニュートラル校正で姿勢と視線を補正できる。高さと距離から傾きを算出できるが、FOVは校正プレビューの投影に反映するが、レンズ歪み補正ではない。実機の精度確認・手首姿勢・腕IKは今後の課題。

Spout受信検証: `-batchmode -force-d3d11 -vurst-spout-validation` で合成図形のみを送信する検証用送信機 VURST-Validation を90秒間起動する。カメラ・マイク・VRMは使用しない。

OBSでは対応バージョンの[Spout2 Captureプラグイン](https://github.com/Off-World-Live/obs-spout2-plugin/releases)を導入し、送信名VURSTと合成モードPremultiplied Alphaを選択する。両アプリは同じGPUを使用する。
