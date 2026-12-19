# QrScreenScan

画面上に表示されているQRコードやバーコードを、範囲選択して読み取るWindowsユーティリティです。

## 使い方

1. `QrScreenScan.exe` を起動します。
2. `Ctrl + Shift + Q` を押すか、「範囲選択して読み取る」ボタンを押します。
3. QRコードやバーコードの周りをドラッグで囲みます。
4. 読み取り結果が表示されます。「結果を自動コピー」がオンなら、自動でクリップボードへコピーされます。

その他の機能:

- クリップボードに入っている画像からの読み取り
- 結果がURLの場合に既定のブラウザで開く
- 設定（メイン画面のチェックボックス）: 「タスクトレイに常駐」（既定オフ。オンだと閉じるボタンでは終了せず、トレイへ隠れます）、「結果を自動コピー」（既定オン）。設定は `%LOCALAPPDATA%\QrScreenScan\settings.json` に保存されます

対応形式はQRコード、Data Matrix、Aztec、PDF417、EAN-13、EAN-8、UPC-A、UPC-E、Code 128、Code 39、Code 93、ITF、Codabarです。黒地に白の反転QRコードにも対応します。

## 配布形式

GitHub Releases には2種類の zip があります。

- `QrScreenScan_v<バージョン>.zip`: .NETランタイム込みの単一exe（約50MB）。追加のインストールなしで動きます
- `QrScreenScan_v<バージョン>_framework-dependent.zip`: ランタイム依存版の単一exe（約0.8MB）。実行には [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/ja-jp/download/dotnet/10.0) が必要です

## プライバシー

- 通信はしません。
- 読み取り履歴は保存しません。
- 動作ログは `%LOCALAPPDATA%\QrScreenScan\app.log` に残りますが、読み取った文字列そのものは記録しません。

## ビルド

.NET 10 SDKが必要です。

```powershell
dotnet build -c Release
```

.NETランタイム込みの単一exeを作る場合:

```powershell
.\build.ps1
```

`publish\QrScreenScan.exe` が生成されます。

## 動作テスト

リポジトリ内の `test-assets/sample-qr.png` がテスト用QRコードです
(内容: `QrScreenScan test https://example.com/`)。

1. Windows標準のフォトやペイントで `sample-qr.png` を開きます。
2. QrScreenScanで `Ctrl + Shift + Q` を押し、QRコードをドラッグで囲みます。
3. `QrScreenScan test https://example.com/` と読み取れれば正常です。

クリップボード画像の読み取りを試す場合は、ペイントで画像を開いて
全選択 (Ctrl + A) してからコピー (Ctrl + C) し、
「クリップボード画像を読み取る」ボタンを押してください。

## 検証用コマンド

```powershell
QrScreenScan.exe --selftest selftest-result.txt
QrScreenScan.exe --make-sample sample.png "https://example.com/"
QrScreenScan.exe --decode-image sample.png
QrScreenScan.exe --decode-clipboard clipboard-result.txt
```
