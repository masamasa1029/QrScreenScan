// 用語ガイド:
// - 輝度: 画像の明るさだけを取り出した値。バーコード読み取りは色ではなく明暗のパターンを見る。
// - 二値化: グレースケール画像を白と黒の2色に分ける処理。ZXingが内部で行う。
// - 反転QR: 黒地に白で描かれたQRコード。

using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using ZXing;
using ZXing.Common;

namespace QrScreenScan;

/// <summary>
/// 読み取りに成功した結果です。
/// </summary>
/// <param name="Text">読み取れた文字列です。</param>
/// <param name="FormatName">QR_CODEやEAN_13などの形式名です。</param>
internal sealed record DecodeOutcome(string Text, string FormatName);

/// <summary>
/// Bitmap画像からQRコードやバーコードを読み取る処理をまとめます。
/// </summary>
internal static class BarcodeDecoder
{
    /// <summary>読み取り対象にするバーコード形式の一覧です。</summary>
    private static readonly List<BarcodeFormat> SupportedFormats = new()
    {
        BarcodeFormat.QR_CODE,
        BarcodeFormat.DATA_MATRIX,
        BarcodeFormat.AZTEC,
        BarcodeFormat.PDF_417,
        BarcodeFormat.EAN_13,
        BarcodeFormat.EAN_8,
        BarcodeFormat.UPC_A,
        BarcodeFormat.UPC_E,
        BarcodeFormat.CODE_128,
        BarcodeFormat.CODE_39,
        BarcodeFormat.CODE_93,
        BarcodeFormat.ITF,
        BarcodeFormat.CODABAR,
    };

    /// <summary>
    /// 画像からコードを読み取ります。見つからなければnullを返します。
    /// 小さい画像は拡大版も試し、画面の小さいQRコードでも読みやすくします。
    /// </summary>
    /// <param name="sourceBitmap">読み取り対象の画像です。</param>
    /// <returns>読み取り結果、または見つからなかった場合はnullです。</returns>
    internal static DecodeOutcome? TryDecode(Bitmap sourceBitmap)
    {
        List<Bitmap> attemptBitmaps = new() { sourceBitmap };
        Bitmap? scaledBitmap = null;

        try
        {
            int longestSide = Math.Max(sourceBitmap.Width, sourceBitmap.Height);
            if (longestSide < 1000)
            {
                scaledBitmap = ScaleBitmap(sourceBitmap, 2.0f);
                attemptBitmaps.Add(scaledBitmap);
            }
            else if (longestSide > 2600)
            {
                scaledBitmap = ScaleBitmap(sourceBitmap, 0.5f);
                attemptBitmaps.Add(scaledBitmap);
            }

            foreach (Bitmap attemptBitmap in attemptBitmaps)
            {
                DecodeOutcome? outcome = TryDecodeOnce(attemptBitmap, useHybridBinarizer: true)
                    ?? TryDecodeOnce(attemptBitmap, useHybridBinarizer: false);
                if (outcome is not null)
                {
                    return outcome;
                }
            }

            return null;
        }
        finally
        {
            scaledBitmap?.Dispose();
        }
    }

    /// <summary>
    /// 1枚の画像に対して、指定した二値化方式で読み取りを1回試します。
    /// </summary>
    private static DecodeOutcome? TryDecodeOnce(Bitmap bitmap, bool useHybridBinarizer)
    {
        try
        {
            GrayscaleLuminanceSource luminanceSource = CreateLuminanceSource(bitmap);
            Binarizer binarizer = useHybridBinarizer
                ? new HybridBinarizer(luminanceSource)
                : new GlobalHistogramBinarizer(luminanceSource);
            BinaryBitmap binaryBitmap = new(binarizer);

            MultiFormatReader reader = new();
            Dictionary<DecodeHintType, object> hints = new()
            {
                [DecodeHintType.TRY_HARDER] = true,
                [DecodeHintType.ALSO_INVERTED] = true,
                [DecodeHintType.POSSIBLE_FORMATS] = SupportedFormats,
                [DecodeHintType.CHARACTER_SET] = "UTF-8",
            };

            Result? result = reader.decode(binaryBitmap, hints);
            return result is null
                ? null
                : new DecodeOutcome(result.Text, result.BarcodeFormat.ToString());
        }
        catch (ReaderException)
        {
            return null;
        }
    }

    /// <summary>
    /// 画像を倍率指定で拡大・縮小します。QRコードのモジュールがぼやけないよう、
    /// 補間なしの最近傍で描画します。
    /// </summary>
    private static Bitmap ScaleBitmap(Bitmap sourceBitmap, float scaleFactor)
    {
        int scaledWidth = Math.Max(1, (int)Math.Round(sourceBitmap.Width * scaleFactor));
        int scaledHeight = Math.Max(1, (int)Math.Round(sourceBitmap.Height * scaleFactor));
        Bitmap scaledBitmap = new(scaledWidth, scaledHeight, PixelFormat.Format32bppArgb);
        using Graphics graphics = Graphics.FromImage(scaledBitmap);
        graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
        graphics.DrawImage(sourceBitmap, 0, 0, scaledWidth, scaledHeight);
        return scaledBitmap;
    }

    /// <summary>
    /// Bitmapの各ピクセルを輝度値へ変換し、ZXingへ渡せる形にします。
    /// </summary>
    private static GrayscaleLuminanceSource CreateLuminanceSource(Bitmap sourceBitmap)
    {
        int width = sourceBitmap.Width;
        int height = sourceBitmap.Height;
        byte[] luminanceValues = new byte[width * height];

        using Bitmap convertedBitmap = sourceBitmap.Clone(
            new Rectangle(0, 0, width, height),
            PixelFormat.Format32bppArgb);
        BitmapData bitmapData = convertedBitmap.LockBits(
            new Rectangle(0, 0, width, height),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb);
        try
        {
            int stride = Math.Abs(bitmapData.Stride);
            byte[] pixelBytes = new byte[stride * height];
            Marshal.Copy(bitmapData.Scan0, pixelBytes, 0, pixelBytes.Length);

            for (int y = 0; y < height; y++)
            {
                int sourceRowOffset = bitmapData.Stride >= 0
                    ? y * stride
                    : (height - 1 - y) * stride;
                int destinationRowOffset = y * width;
                for (int x = 0; x < width; x++)
                {
                    int pixelOffset = sourceRowOffset + (x * 4);
                    byte blue = pixelBytes[pixelOffset];
                    byte green = pixelBytes[pixelOffset + 1];
                    byte red = pixelBytes[pixelOffset + 2];
                    // 人間の目に近い重み付けで明るさへ変換する。
                    luminanceValues[destinationRowOffset + x] =
                        (byte)((red * 0.299f) + (green * 0.587f) + (blue * 0.114f));
                }
            }
        }
        finally
        {
            convertedBitmap.UnlockBits(bitmapData);
        }

        return new GrayscaleLuminanceSource(luminanceValues, width, height);
    }

    /// <summary>
    /// 輝度値の配列をZXingのLuminanceSourceとして渡すための小さなクラスです。
    /// </summary>
    private sealed class GrayscaleLuminanceSource : LuminanceSource
    {
        private readonly byte[] luminanceValues;

        /// <summary>
        /// 輝度値の配列と画像サイズを受け取ります。
        /// </summary>
        internal GrayscaleLuminanceSource(byte[] luminanceValues, int width, int height)
            : base(width, height)
        {
            this.luminanceValues = luminanceValues;
        }

        /// <summary>輝度値の配列全体です。</summary>
        public override byte[] Matrix => luminanceValues;

        /// <summary>
        /// 指定した行の輝度値を返します。
        /// </summary>
        /// <param name="y">行番号です。</param>
        /// <param name="row">再利用する配列です。短い場合は新しく作ります。</param>
        /// <returns>その行の輝度値です。</returns>
        public override byte[] getRow(int y, byte[] row)
        {
            if (row is null || row.Length < Width)
            {
                row = new byte[Width];
            }

            Array.Copy(luminanceValues, y * Width, row, 0, Width);
            return row;
        }
    }
}
