# QrScreenScan

画面上に表示されているQRコードやバーコードを、範囲選択して読み取るWindowsユーティリティです。

## 使い方

1. `QrScreenScan.exe` を起動します。
2. `Ctrl + Shift + Q` を押すか、「範囲選択して読み取る」ボタンを押します。
3. QRコードやバーコードの周りをドラッグで囲みます。
4. 読み取り結果が表示され、自動でクリップボードへコピーされます。

その他の機能:

- クリップボードに入っている画像からの読み取り
- テスト用QRコードの表示
- 結果がURLの場合に既定のブラウザで開く
- タスクトレイ常駐（閉じるボタンでは終了せず、トレイへ隠れます）

対応形式はQRコード、Data Matrix、Aztec、PDF417、EAN-13、EAN-8、UPC-A、UPC-E、Code 128、Code 39、Code 93、ITF、Codabarです。黒地に白の反転QRコードにも対応します。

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

## 検証用コマンド

```powershell
QrScreenScan.exe --selftest selftest-result.txt
QrScreenScan.exe --make-sample sample.png "https://example.com/"
QrScreenScan.exe --decode-image sample.png
```
