// 用語ガイド:
// - 範囲選択: 画面全体を一時的に撮影し、その中から読み取りたい矩形をドラッグで選ぶ操作。
// - セルフテスト: GUIを開かずに、生成したQRコードやバーコードを読み戻して動作を確認するモード。
// - ホットキー: 他のアプリを使っているときでも効く、Windows全体で有効なショートカットキー。

using System.Drawing.Imaging;

namespace QrScreenScan;

/// <summary>
/// アプリケーションの入口です。通常起動ではメイン画面を開き、
/// 引数がある場合は検証用の小さな処理だけを実行します。
/// </summary>
internal static class Program
{
    /// <summary>画面に表示するバージョン文字列です。</summary>
    internal const string VersionText = "0.1.3";

    /// <summary>
    /// アプリケーションを開始します。
    /// </summary>
    /// <param name="arguments">コマンドライン引数です。</param>
    [STAThread]
    private static void Main(string[] arguments)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        if (arguments.Length > 0 && arguments[0] == "--selftest")
        {
            string resultFilePath = arguments.Length > 1
                ? arguments[1]
                : Path.Combine(AppContext.BaseDirectory, "selftest-result.txt");
            Environment.ExitCode = SelfTest.Run(resultFilePath) ? 0 : 1;
            return;
        }

        if (arguments.Length > 1 && arguments[0] == "--clipboard-selftest")
        {
            Environment.ExitCode = SelfTest.RunClipboardTest(arguments[1]) ? 0 : 1;
            return;
        }

        if (arguments.Length > 1 && arguments[0] == "--make-sample")
        {
            string sampleText = arguments.Length > 2
                ? string.Join(" ", arguments.Skip(2))
                : "QrScreenScan test https://example.com/";
            using Bitmap sampleBitmap = BarcodeImageFactory.CreateQrCodeBitmap(sampleText, 640);
            sampleBitmap.Save(arguments[1], ImageFormat.Png);
            return;
        }

        if (arguments.Length > 1 && arguments[0] == "--decode-clipboard")
        {
            bool imageFound = ClipboardImageReader.TryRead(
                out Bitmap? clipboardBitmap,
                out string usedFormatName,
                out string availableFormatNames);
            DecodeOutcome? outcome = null;
            if (imageFound && clipboardBitmap is not null)
            {
                using (clipboardBitmap)
                {
                    outcome = BarcodeDecoder.TryDecode(clipboardBitmap);
                }
            }

            string resultText = outcome is null
                ? $"NOT_FOUND used={usedFormatName} formats={availableFormatNames}"
                : $"{outcome.FormatName}\t{outcome.Text} used={usedFormatName} formats={availableFormatNames}";
            File.WriteAllText(arguments[1], resultText);
            Environment.ExitCode = outcome is null ? 2 : 0;
            return;
        }

        if (arguments.Length > 1 && arguments[0] == "--decode-image")
        {
            string imageFilePath = arguments[1];
            using Bitmap imageBitmap = new(imageFilePath);
            DecodeOutcome? outcome = BarcodeDecoder.TryDecode(imageBitmap);
            string resultText = outcome is null
                ? "NOT_FOUND"
                : $"{outcome.FormatName}\t{outcome.Text}";
            File.WriteAllText(imageFilePath + ".result.txt", resultText);
            Environment.ExitCode = outcome is null ? 2 : 0;
            return;
        }

        Application.Run(new MainForm());
    }
}

/// <summary>
/// GUIを使わずに読み取り処理を検証するセルフテストです。
/// </summary>
internal static class SelfTest
{
    /// <summary>
    /// QRコード、反転QRコード、EAN-13バーコードを生成して読み戻します。
    /// </summary>
    /// <param name="resultFilePath">結果を書き出すテキストファイルのパスです。</param>
    /// <returns>すべての読み戻しが期待値と一致したらtrueです。</returns>
    internal static bool Run(string resultFilePath)
    {
        List<string> resultLines = new();
        bool allPassed = true;

        allPassed &= CheckQrCode(
            resultLines,
            "QR",
            "QrScreenScan テスト https://example.com/",
            inverted: false);
        allPassed &= CheckQrCode(
            resultLines,
            "INVERTED_QR",
            "QrScreenScan inverted test",
            inverted: true);
        allPassed &= CheckBarcode(
            resultLines,
            "EAN_13",
            ZXing.BarcodeFormat.EAN_13,
            "4901234567894");

        resultLines.Add(allPassed ? "ALL_PASSED" : "FAILED");
        File.WriteAllLines(resultFilePath, resultLines);
        AppLog.Write($"selftest finished: {(allPassed ? "passed" : "failed")}");
        return allPassed;
    }

    /// <summary>
    /// 他のアプリがコピーした状況を再現し、PNG形式だけ・DIB形式だけの
    /// クリップボードからQRコードを読み戻せるか確認します。
    /// </summary>
    /// <param name="resultFilePath">結果を書き出すテキストファイルのパスです。</param>
    /// <returns>どちらの形式でも読み戻せたらtrueです。</returns>
    internal static bool RunClipboardTest(string resultFilePath)
    {
        const string expectedText = "QrScreenScan clipboard test";
        using Bitmap qrBitmap = BarcodeImageFactory.CreateQrCodeBitmap(expectedText, 420);
        List<string> resultLines = new();

        bool pngPassed = CheckClipboardFormat(
            resultLines, "png_only", expectedText, () =>
            {
                DataObject clipboardData = new();
                MemoryStream pngStream = new();
                qrBitmap.Save(pngStream, ImageFormat.Png);
                pngStream.Position = 0;
                clipboardData.SetData("PNG", pngStream);
                return clipboardData;
            });

        bool dibPassed = CheckClipboardFormat(
            resultLines, "dib_only", expectedText, () =>
            {
                // BMPファイルからファイルヘッダー (14バイト) を除くとDIB形式になる。
                using MemoryStream bitmapFileStream = new();
                qrBitmap.Save(bitmapFileStream, ImageFormat.Bmp);
                byte[] bitmapFileBytes = bitmapFileStream.ToArray();
                MemoryStream dibStream = new(
                    bitmapFileBytes, 14, bitmapFileBytes.Length - 14);
                DataObject clipboardData = new();
                clipboardData.SetData(DataFormats.Dib, dibStream);
                return clipboardData;
            });

        bool passed = pngPassed && dibPassed;
        resultLines.Add(passed ? "CLIPBOARD_PASSED" : "CLIPBOARD_FAILED");
        File.WriteAllLines(resultFilePath, resultLines);
        return passed;
    }

    /// <summary>
    /// 指定した形式だけでクリップボードへ入れて、読み戻し結果を記録します。
    /// </summary>
    private static bool CheckClipboardFormat(
        List<string> resultLines,
        string testName,
        string expectedText,
        Func<DataObject> createClipboardData)
    {
        Clipboard.SetDataObject(createClipboardData(), copy: true);
        bool imageFound = ClipboardImageReader.TryRead(
            out Bitmap? clipboardBitmap,
            out string usedFormatName,
            out string availableFormatNames);
        DecodeOutcome? outcome = null;
        if (imageFound && clipboardBitmap is not null)
        {
            using (clipboardBitmap)
            {
                outcome = BarcodeDecoder.TryDecode(clipboardBitmap);
            }
        }

        bool passed = outcome is not null && outcome.Text == expectedText;
        resultLines.Add(
            $"{testName}: {(passed ? "OK" : "NG")} used={usedFormatName} " +
            $"formats={availableFormatNames} decoded={outcome?.Text ?? "-"}");
        return passed;
    }

    /// <summary>
    /// QRコードを生成して読み戻し、結果を記録します。
    /// </summary>
    private static bool CheckQrCode(
        List<string> resultLines,
        string testName,
        string expectedText,
        bool inverted)
    {
        using Bitmap qrBitmap = BarcodeImageFactory.CreateQrCodeBitmap(expectedText, 640, inverted);
        DecodeOutcome? outcome = BarcodeDecoder.TryDecode(qrBitmap);
        bool passed = outcome is not null && outcome.Text == expectedText;
        resultLines.Add($"{testName}: {(passed ? "OK" : "NG")} format={outcome?.FormatName ?? "-"} text={outcome?.Text ?? "-"}");
        return passed;
    }

    /// <summary>
    /// 一次元バーコードを生成して読み戻し、結果を記録します。
    /// </summary>
    private static bool CheckBarcode(
        List<string> resultLines,
        string testName,
        ZXing.BarcodeFormat barcodeFormat,
        string expectedText)
    {
        using Bitmap barcodeBitmap = BarcodeImageFactory.CreateBarcodeBitmap(
            barcodeFormat,
            expectedText,
            width: 720,
            height: 240);
        DecodeOutcome? outcome = BarcodeDecoder.TryDecode(barcodeBitmap);
        bool passed = outcome is not null && outcome.Text == expectedText;
        resultLines.Add($"{testName}: {(passed ? "OK" : "NG")} format={outcome?.FormatName ?? "-"} text={outcome?.Text ?? "-"}");
        return passed;
    }
}
