// 用語ガイド:
// - BitMatrix: ZXingが返す、白黒のマス目を表す二次元データ。
// - モジュール: QRコードを構成する小さな四角1つ分。

using System.Drawing.Drawing2D;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;

namespace QrScreenScan;

/// <summary>
/// テスト用QRコードとバーコードの画像を作ります。
/// </summary>
internal static class BarcodeImageFactory
{
    /// <summary>
    /// 文字列をQRコード画像にします。
    /// </summary>
    /// <param name="text">埋め込む文字列です。</param>
    /// <param name="size">画像の1辺のピクセル数です。</param>
    /// <param name="inverted">trueなら黒地に白の反転QRコードにします。</param>
    /// <returns>生成したQRコード画像です。</returns>
    internal static Bitmap CreateQrCodeBitmap(string text, int size, bool inverted = false)
    {
        Dictionary<EncodeHintType, object> hints = new()
        {
            [EncodeHintType.CHARACTER_SET] = "UTF-8",
            [EncodeHintType.MARGIN] = 2,
        };
        QRCodeWriter writer = new();
        BitMatrix bitMatrix = writer.encode(text, BarcodeFormat.QR_CODE, size, size, hints);
        return RenderBitMatrix(bitMatrix, inverted);
    }

    /// <summary>
    /// 文字列を一次元バーコード画像にします。
    /// </summary>
    /// <param name="barcodeFormat">EAN_13などの形式です。</param>
    /// <param name="text">埋め込む文字列です。</param>
    /// <param name="width">画像の幅です。</param>
    /// <param name="height">画像の高さです。</param>
    /// <returns>生成したバーコード画像です。</returns>
    internal static Bitmap CreateBarcodeBitmap(
        BarcodeFormat barcodeFormat,
        string text,
        int width,
        int height)
    {
        MultiFormatWriter writer = new();
        BitMatrix bitMatrix = writer.encode(text, barcodeFormat, width, height);
        return RenderBitMatrix(bitMatrix, inverted: false);
    }

    /// <summary>
    /// ZXingのBitMatrixをBitmapへ描画します。
    /// </summary>
    private static Bitmap RenderBitMatrix(BitMatrix bitMatrix, bool inverted)
    {
        Bitmap bitmap = new(bitMatrix.Width, bitMatrix.Height);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.None;
        graphics.Clear(inverted ? Color.Black : Color.White);

        using SolidBrush foregroundBrush = new(inverted ? Color.White : Color.Black);
        for (int y = 0; y < bitMatrix.Height; y++)
        {
            for (int x = 0; x < bitMatrix.Width; x++)
            {
                if (bitMatrix[x, y])
                {
                    graphics.FillRectangle(foregroundBrush, x, y, 1, 1);
                }
            }
        }

        return bitmap;
    }
}
