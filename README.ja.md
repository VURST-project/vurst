# VURST

<img src="brand/icon.png" width="96" alt="VURST logo">
Windows向けVRMアバタースタジオ。Unity 6000.3.6f1、URP、UI Toolkit、UniVRM 0.131.5、KlakSpout 2.0.6。
## 土台
Unity Hubで開き、Assets/VURST/Scenes/Studio.unityをPlay Modeで起動する。ローカルのVRMを読み込み、カメラ・背景を調整する。マイク音量LipSync・Spoutは利用者が有効化したときだけ動く。操作UIはSpout映像に含まない。
顔・手トラッキング本体は未実装。TrackingFrame/ITrackingProviderを境界とし、次にMediaPipe v0.16.3を接続する。個人のVRMやモデル重みは同梱せず、映像や音声を外部送信しない。
全身トラッキング、NDI、アニメーション適用は後回し。

## 検証
Windows実行ファイルはBuild/VURST.exe（生成物、コミット対象外）。Unityのバッチ実行でVurst.Editor.StudioBootstrap.BuildWindowsを呼ぶ。実行ファイルに -batchmode -force-d3d11 -vurst-smoke を指定するとGPU出力の透過・単色、初期入力停止、トラッキングのデータ境界を検証する。さらに -vurst-test-vrm に許可されたローカルVRMのパスを指定すると実際の読み込み、表情設定、描画画素、誤読込時の元モデル保持を確認する。マイク・カメラは動作させない。OBS受信とライブトラッキングは別途実機検証する。

## アーキテクチャ
[Plugin SDK・サービス・ドライバーの目標構成](docs/architecture.ja.md)を参照。

## ライセンス
VURSTの独自ソースとドキュメントはMIT。 [LICENSE.md](LICENSE.md) と [外部ソフトウェアの通知](THIRD_PARTY_NOTICES.md) を参照。

カメラ入力は公式service-cameraパッケージ。Refreshからデバイスを選び、明示的に有効化する。フレームは次のセンシング接続用にメモリ内のみで扱い、カメラ映像自体はOBSに送らない。実機検証は明示的に行う。
