// 用語ガイド:
// - DIB (Device Independent Bitmap): Windowsのクリップボードで使われる
//   ビットマップ形式。BMPファイルからファイルヘッダーを除いた形をしている。
// - JFIF: JPEG画像のクリップボード形式名。ブラウザなどが使う。

using System.Runtime.InteropServices;

namespace QrScreenScan;

/// <summary>
/// クリップボードから画像を取り出します。
/// コピー元のアプリによって置かれる形式が違うため、
/// PNGなどの画像ストリーム、DIB、Bitmapの順に全部試します。
/// </summary>
internal static class ClipboardImageReader
{
    /// <summary>画像ストリームとしてそのまま読めるクリップボード形式です。</summary>
    private static readonly string[] ImageStreamFormatNames =
    {
        "PNG",
        "JFIF",
        "JPEG",
        "GIF",
        "TIFF",
    };

    /// <summary>
    /// クリップボードの画像をBitmapとして取り出します。
    /// </summary>
    /// <param name="bitmap">取り出せた画像です。呼び出し側で破棄してください。</param>
    /// <param name="usedFormatName">実際に使えたクリップボード形式名です。</param>
    /// <param name="availableFormatNames">クリップボードにあった形式名の一覧です。</param>
    /// <returns>画像を取り出せたらtrueです。</returns>
    internal static bool TryRead(
        out Bitmap? bitmap,
        out string usedFormatName,
        out string availableFormatNames)
    {
        bitmap = null;
        usedFormatName = "-";
        IDataObject? clipboardData = Clipboard.GetDataObject();
        availableFormatNames = clipboardData is null
            ? "-"
            : string.Join(",", clipboardData.GetFormats());
        if (clipboardData is null)
        {
            return false;
        }

        // PNGなどの画像ストリーム形式を先に試す。
        // Bitmap形式は、形式があるように見えてもGetDataがnullを返すことがあるため後回しにする。
        foreach (string formatName in ImageStreamFormatNames)
        {
            if (TryReadImageStream(clipboardData, formatName, out bitmap))
            {
                usedFormatName = formatName;
                return true;
            }
        }

        // ペイントなどが置くDIB形式を試す。
        if (TryReadDib(clipboardData, out bitmap))
        {
            usedFormatName = DataFormats.Dib;
            return true;
        }

        // Bitmap形式を試す。
        try
        {
            if (clipboardData.GetData(DataFormats.Bitmap) is Image bitmapImage)
            {
                bitmap = new Bitmap(bitmapImage);
                usedFormatName = DataFormats.Bitmap;
                return true;
            }
        }
        catch (Exception)
        {
            // 形式変換に失敗するアプリもあるため、次の方法へ進む。
        }

        // 最後にWinForms標準の取得方法を試す。
        try
        {
            if (Clipboard.GetImage() is Image clipboardImage)
            {
                bitmap = new Bitmap(clipboardImage);
                usedFormatName = "Clipboard.GetImage";
                return true;
            }
        }
        catch (Exception)
        {
            // 取得できなければ画像なしとして扱う。
        }

        return false;
    }

    /// <summary>
    /// PNGやJFIFなどの画像ストリーム形式からBitmapを作ります。
    /// </summary>
    private static bool TryReadImageStream(
        IDataObject clipboardData,
        string formatName,
        out Bitmap? bitmap)
    {
        bitmap = null;
        try
        {
            if (!clipboardData.GetDataPresent(formatName, autoConvert: false))
            {
                return false;
            }

            if (clipboardData.GetData(formatName, autoConvert: false) is not Stream imageStream)
            {
                return false;
            }

            if (imageStream.CanSeek)
            {
                imageStream.Position = 0;
            }

            using MemoryStream copiedStream = new();
            imageStream.CopyTo(copiedStream);
            copiedStream.Position = 0;
            using Bitmap decodedBitmap = new(copiedStream);
            bitmap = new Bitmap(decodedBitmap);
            return true;
        }
        catch (Exception exception)
        {
            AppLog.Write($"clipboard stream read failed: format={formatName} error={exception.GetType().Name}");
            bitmap?.Dispose();
            bitmap = null;
            return false;
        }
    }

    /// <summary>
    /// DIB形式のデータにBMPファイルヘッダーを付けてBitmapを作ります。
    /// </summary>
    private static bool TryReadDib(IDataObject clipboardData, out Bitmap? bitmap)
    {
        bitmap = null;

        // WinForms経由では、他アプリが置いたDIB形式のGetDataがnullになることがある。
        // そのためWindowsのクリップボードAPIから直接バイト列を取り出す。
        foreach (uint clipboardFormat in new[] { ClipboardFormatDibV5, ClipboardFormatDib })
        {
            byte[]? dibBytes = ReadClipboardBytes(clipboardFormat);
            if (dibBytes is not null && TryCreateBitmapFromDib(dibBytes, out bitmap))
            {
                return true;
            }
        }

        try
        {
            if (!clipboardData.GetDataPresent(DataFormats.Dib, autoConvert: false))
            {
                AppLog.Write("clipboard DIB not present");
                return false;
            }

            object? dibData = clipboardData.GetData(DataFormats.Dib, autoConvert: false);
            if (dibData is not Stream dibStream)
            {
                AppLog.Write($"clipboard DIB data is not a stream: type={dibData?.GetType().Name ?? "null"}");
                return false;
            }

            if (dibStream.CanSeek)
            {
                dibStream.Position = 0;
            }

            using MemoryStream copiedStream = new();
            dibStream.CopyTo(copiedStream);
            byte[] dibBytes = copiedStream.ToArray();
            return TryCreateBitmapFromDib(dibBytes, out bitmap);
        }
        catch (Exception exception)
        {
            AppLog.Write($"clipboard DIB read failed: error={exception.GetType().Name}");
            bitmap?.Dispose();
            bitmap = null;
            return false;
        }
    }

    /// <summary>Windowsのクリップボード形式番号です (CF_DIB)。</summary>
    private const uint ClipboardFormatDib = 8;

    /// <summary>Windowsのクリップボード形式番号です (CF_DIBV5)。</summary>
    private const uint ClipboardFormatDibV5 = 17;

    /// <summary>
    /// DIB形式のバイト列にBMPファイルヘッダーを付けてBitmapを作ります。
    /// </summary>
    private static bool TryCreateBitmapFromDib(byte[] dibBytes, out Bitmap? bitmap)
    {
        bitmap = null;
        try
        {
            if (dibBytes.Length < 40)
            {
                AppLog.Write($"clipboard DIB too short: length={dibBytes.Length}");
                return false;
            }

            int headerSize = BitConverter.ToInt32(dibBytes, 0);
            short bitsPerPixel = BitConverter.ToInt16(dibBytes, 14);
            int compression = BitConverter.ToInt32(dibBytes, 16);
            int colorsUsed = BitConverter.ToInt32(dibBytes, 32);
            if (headerSize < 40 || headerSize > dibBytes.Length)
            {
                return false;
            }

            int colorTableEntryCount = 0;
            if (bitsPerPixel <= 8)
            {
                colorTableEntryCount = colorsUsed > 0 ? colorsUsed : 1 << bitsPerPixel;
            }

            // 圧縮形式がビットフィールド (3) でヘッダーが40バイトの場合は、
            // ヘッダーの直後に色マスクが3つ (12バイト) 続く。
            int bitFieldsByteCount = compression == 3 && headerSize == 40 ? 12 : 0;
            int pixelDataOffset = 14 + headerSize + colorTableEntryCount * 4 + bitFieldsByteCount;
            if (pixelDataOffset > 14 + dibBytes.Length)
            {
                return false;
            }

            using MemoryStream bitmapFileStream = new();
            using (BinaryWriter writer = new(bitmapFileStream, System.Text.Encoding.ASCII, leaveOpen: true))
            {
                writer.Write((byte)'B');
                writer.Write((byte)'M');
                writer.Write(14 + dibBytes.Length);
                writer.Write((short)0);
                writer.Write((short)0);
                writer.Write(pixelDataOffset);
                writer.Write(dibBytes);
            }

            bitmapFileStream.Position = 0;
            using Bitmap decodedBitmap = new(bitmapFileStream);
            bitmap = new Bitmap(decodedBitmap);
            return true;
        }
        catch (Exception exception)
        {
            AppLog.Write($"clipboard DIB convert failed: error={exception.GetType().Name}");
            bitmap?.Dispose();
            bitmap = null;
            return false;
        }
    }

    /// <summary>
    /// WindowsのクリップボードAPIで、指定形式のデータをバイト列として取り出します。
    /// </summary>
    private static byte[]? ReadClipboardBytes(uint clipboardFormat)
    {
        if (!IsClipboardFormatAvailable(clipboardFormat))
        {
            return null;
        }

        // 他のアプリがクリップボードを開いている間は開けないため、少し待って再試行する。
        bool clipboardOpened = false;
        for (int attempt = 0; attempt < 10 && !clipboardOpened; attempt++)
        {
            clipboardOpened = OpenClipboard(IntPtr.Zero);
            if (!clipboardOpened)
            {
                Thread.Sleep(50);
            }
        }

        if (!clipboardOpened)
        {
            AppLog.Write("clipboard open failed");
            return null;
        }

        try
        {
            IntPtr dataHandle = GetClipboardData(clipboardFormat);
            if (dataHandle == IntPtr.Zero)
            {
                return null;
            }

            IntPtr dataPointer = GlobalLock(dataHandle);
            if (dataPointer == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                int dataSize = checked((int)GlobalSize(dataHandle));
                byte[] dataBytes = new byte[dataSize];
                Marshal.Copy(dataPointer, dataBytes, 0, dataSize);
                return dataBytes;
            }
            finally
            {
                GlobalUnlock(dataHandle);
            }
        }
        catch (Exception exception)
        {
            AppLog.Write($"clipboard raw read failed: error={exception.GetType().Name}");
            return null;
        }
        finally
        {
            CloseClipboard();
        }
    }

    /// <summary>クリップボードに指定形式のデータがあるか確認します。</summary>
    [DllImport("user32.dll")]
    private static extern bool IsClipboardFormatAvailable(uint clipboardFormat);

    /// <summary>クリップボードを開きます。</summary>
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(IntPtr newOwnerWindowHandle);

    /// <summary>クリップボードを閉じます。</summary>
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseClipboard();

    /// <summary>クリップボードから指定形式のデータハンドルを取得します。</summary>
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetClipboardData(uint clipboardFormat);

    /// <summary>グローバルメモリをロックしてポインターを取得します。</summary>
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalLock(IntPtr memoryHandle);

    /// <summary>グローバルメモリのロックを解除します。</summary>
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalUnlock(IntPtr memoryHandle);

    /// <summary>グローバルメモリのサイズを取得します。</summary>
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nuint GlobalSize(IntPtr memoryHandle);
}
