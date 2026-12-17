// 用語ガイド:
// - JSON: 設定をテキストで保存するための形式。メモ帳でも中身を確認できる。

using System.Text.Json;

namespace QrScreenScan;

/// <summary>
/// アプリの設定です。ユーザーのローカルアプリデータへJSONで保存します。
/// 設定ファイルがない場合は、既定値 (常駐オフ、自動コピーオン) を使います。
/// </summary>
internal sealed class AppSettings
{
    /// <summary>閉じるボタンで終了せず、タスクトレイに常駐するかどうかです。</summary>
    public bool StayInTray { get; set; }

    /// <summary>読み取り成功時に結果を自動でコピーするかどうかです。</summary>
    public bool AutoCopyResult { get; set; } = true;

    /// <summary>設定ファイルの保存先です。</summary>
    internal static string SettingsFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "QrScreenScan",
        "settings.json");

    /// <summary>
    /// 設定を読み込みます。ファイルがない、または壊れている場合は既定値を返します。
    /// </summary>
    internal static AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                return new AppSettings();
            }

            string settingsJson = File.ReadAllText(SettingsFilePath);
            AppSettings? loadedSettings = JsonSerializer.Deserialize<AppSettings>(settingsJson);
            return loadedSettings ?? new AppSettings();
        }
        catch (Exception exception)
        {
            AppLog.Write($"settings load failed: {exception.GetType().Name}");
            return new AppSettings();
        }
    }

    /// <summary>
    /// 設定を保存します。保存に失敗してもアプリは止めません。
    /// </summary>
    internal void Save()
    {
        try
        {
            string? directoryPath = Path.GetDirectoryName(SettingsFilePath);
            if (!string.IsNullOrEmpty(directoryPath))
            {
                Directory.CreateDirectory(directoryPath);
            }

            var serializerOptions = new JsonSerializerOptions { WriteIndented = true };
            string settingsJson = JsonSerializer.Serialize(this, serializerOptions);
            File.WriteAllText(SettingsFilePath, settingsJson);
        }
        catch (Exception exception)
        {
            AppLog.Write($"settings save failed: {exception.GetType().Name}");
        }
    }
}
