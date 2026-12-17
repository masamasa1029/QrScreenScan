namespace QrScreenScan;

/// <summary>
/// 動作確認用の小さなログを、ユーザーのローカルアプリデータへ残します。
/// 読み取った文字列そのものは記録しません。
/// </summary>
internal static class AppLog
{
    private static readonly object LogLock = new();

    /// <summary>ログファイル1つの上限サイズ (1MB) です。これを超えたら app.log.1 へ回します。</summary>
    private const long MaxLogFileSizeBytes = 1024 * 1024;

    /// <summary>ログファイルの保存先です。</summary>
    internal static string LogFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "QrScreenScan",
        "app.log");

    /// <summary>
    /// 1行のログを追記します。ログに失敗してもアプリは止めません。
    /// </summary>
    /// <param name="message">記録する内容です。</param>
    internal static void Write(string message)
    {
        try
        {
            lock (LogLock)
            {
                string? directoryPath = Path.GetDirectoryName(LogFilePath);
                if (!string.IsNullOrEmpty(directoryPath))
                {
                    Directory.CreateDirectory(directoryPath);
                }

                RotateLogFileIfNeeded();

                string logLine = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}";
                File.AppendAllText(LogFilePath, logLine);
            }
        }
        catch
        {
            // ログは補助機能なので、書けなくても読み取り自体は続ける。
        }
    }

    /// <summary>
    /// ログファイルが上限サイズに達していたら、app.log.1 へ退避します。
    /// 退避先が既にあれば上書きするので、ログは最大2ファイルに収まります。
    /// </summary>
    private static void RotateLogFileIfNeeded()
    {
        var logFileInfo = new FileInfo(LogFilePath);
        if (!logFileInfo.Exists || logFileInfo.Length < MaxLogFileSizeBytes)
        {
            return;
        }

        string rotatedLogFilePath = LogFilePath + ".1";
        File.Move(LogFilePath, rotatedLogFilePath, overwrite: true);
    }
}
