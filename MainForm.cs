// 用語ガイド:
// - タスクトレイ: Windows画面右下の通知領域。ホットキー待ち受けのため常駐する場所。
// - バルーン通知: タスクトレイ付近に出る小さな通知表示。

using System.Runtime.InteropServices;

namespace QrScreenScan;

/// <summary>
/// QrScreenScanのメイン画面です。範囲選択、クリップボード画像の読み取り、
/// 結果のコピーとURLを開く操作を提供します。
/// </summary>
internal sealed class MainForm : Form
{
    private const int HotKeyId = 1;
    private const int WmHotKey = 0x0312;
    private const uint ModifierControl = 0x0002;
    private const uint ModifierShift = 0x0004;
    private const uint ModifierNoRepeat = 0x4000;
    private const uint VirtualKeyQ = 0x51;

    private readonly Label statusLabel = new();
    private readonly TextBox resultTextBox = new();
    private readonly Button openUrlButton = new();
    private readonly NotifyIcon trayIcon = new();
    private readonly AppSettings settings = AppSettings.Load();
    private readonly CheckBox stayInTrayCheckBox = new();
    private readonly CheckBox autoCopyCheckBox = new();
    private readonly ToolTip settingsToolTip = new();

    private bool exitRequested;
    private bool captureInProgress;
    private bool hotKeyRegistered;
    private bool trayHintShown;

    /// <summary>
    /// メイン画面の部品を組み立てます。
    /// </summary>
    internal MainForm()
    {
        // 部品を組み立て終わるまでレイアウトを止める。止めないと、
        // 下の基準設定の瞬間に自動スケーリングが走って基準値が
        // 実行時のDPIへ上書きされ、ウィンドウが拡大されなくなる。
        SuspendLayout();

        // この画面はコードで組み立てるため、デザイナーが通常書く
        // 「設計時の基準」を明示する。96dpi (拡大率100%) を基準にすると、
        // 4Kなど高DPI環境ではウィンドウ自体もフォントと同じ倍率で
        // 拡大され、文字だけが大きくなって右へはみ出す崩れを防げる。
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;

        Text = $"QrScreenScan v{Program.VersionText}";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(580, 440);
        MinimumSize = new Size(500, 380);
        Font = new Font("Yu Gothic UI", 10);
        Icon = LoadApplicationIcon();

        TableLayoutPanel rootLayout = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            Padding = new Padding(14),
        };
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        // 列は常に画面幅いっぱいに広げ、ラベルの折り返し幅を決める。
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(rootLayout);

        Label instructionLabel = new()
        {
            AutoSize = true,
            // 左右両方へ固定すると列幅で折り返し、右へはみ出さない。
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Text = "画面上のQRコードやバーコードを読み取ります。\r\n" +
                   "ホットキーは Ctrl + Shift + Q です。",
            Margin = new Padding(0, 0, 0, 10),
        };
        rootLayout.Controls.Add(instructionLabel, 0, 0);

        FlowLayoutPanel actionButtonPanel = new()
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 8),
        };
        Button regionCaptureButton = CreateButton("範囲選択して読み取る", async (_, _) => await StartRegionCaptureAsync());
        Button clipboardButton = CreateButton("クリップボード画像を読み取る", (_, _) => DecodeClipboardImage());
        actionButtonPanel.Controls.AddRange(new Control[]
        {
            regionCaptureButton,
            clipboardButton,
        });
        rootLayout.Controls.Add(actionButtonPanel, 0, 1);

        FlowLayoutPanel settingsPanel = new()
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 8),
        };
        stayInTrayCheckBox.Text = "タスクトレイに常駐";
        stayInTrayCheckBox.AutoSize = true;
        stayInTrayCheckBox.Checked = settings.StayInTray;
        stayInTrayCheckBox.Margin = new Padding(0, 0, 16, 0);
        settingsToolTip.SetToolTip(
            stayInTrayCheckBox,
            "閉じるボタンで終了せず、タスクトレイに残ります。");
        stayInTrayCheckBox.CheckedChanged += (_, _) =>
        {
            settings.StayInTray = stayInTrayCheckBox.Checked;
            settings.Save();
            trayIcon.Visible = settings.StayInTray;
            AppLog.Write($"setting changed: stayInTray={settings.StayInTray}");
        };
        autoCopyCheckBox.Text = "結果を自動コピー";
        autoCopyCheckBox.AutoSize = true;
        autoCopyCheckBox.Checked = settings.AutoCopyResult;
        settingsToolTip.SetToolTip(
            autoCopyCheckBox,
            "読み取り成功時に結果をクリップボードへコピーします。");
        autoCopyCheckBox.CheckedChanged += (_, _) =>
        {
            settings.AutoCopyResult = autoCopyCheckBox.Checked;
            settings.Save();
            AppLog.Write($"setting changed: autoCopyResult={settings.AutoCopyResult}");
        };
        settingsPanel.Controls.Add(stayInTrayCheckBox);
        settingsPanel.Controls.Add(autoCopyCheckBox);
        rootLayout.Controls.Add(settingsPanel, 0, 2);

        statusLabel.AutoSize = true;
        // 長い結果メッセージでも列幅で折り返し、右へはみ出さない。
        statusLabel.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        statusLabel.Text = "待機中です。";
        statusLabel.Margin = new Padding(0, 0, 0, 8);
        rootLayout.Controls.Add(statusLabel, 0, 3);

        resultTextBox.Dock = DockStyle.Fill;
        resultTextBox.Multiline = true;
        resultTextBox.ScrollBars = ScrollBars.Vertical;
        resultTextBox.PlaceholderText = "読み取り結果がここに表示されます。";
        rootLayout.Controls.Add(resultTextBox, 0, 4);

        FlowLayoutPanel resultButtonPanel = new()
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            WrapContents = true,
            Margin = new Padding(0, 10, 0, 0),
        };
        Button copyButton = CreateButton("結果をコピー", (_, _) => CopyResultText());
        openUrlButton.Text = "URLを開く";
        openUrlButton.AutoSize = true;
        openUrlButton.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        openUrlButton.Enabled = false;
        openUrlButton.Click += (_, _) => OpenResultUrl();
        resultButtonPanel.Controls.Add(copyButton);
        resultButtonPanel.Controls.Add(openUrlButton);
        rootLayout.Controls.Add(resultButtonPanel, 0, 5);

        // 組み立てが終わったのでレイアウトを再開する。この時点で
        // 96dpi基準との比ぶん、ウィンドウと部品がまとめて拡大される。
        ResumeLayout(false);
        PerformLayout();

        SetupTrayIcon();
        AppLog.Write("application started");
    }

    /// <summary>
    /// ウィンドウが作られたら、Ctrl+Shift+Qのホットキーを登録します。
    /// </summary>
    protected override void OnHandleCreated(EventArgs eventArgs)
    {
        base.OnHandleCreated(eventArgs);
        hotKeyRegistered = RegisterHotKey(
            Handle,
            HotKeyId,
            ModifierControl | ModifierShift | ModifierNoRepeat,
            VirtualKeyQ);
        if (!hotKeyRegistered)
        {
            statusLabel.Text = "Ctrl+Shift+Qは他のアプリが使用中のため登録できませんでした。ボタンから読み取れます。";
            AppLog.Write("hotkey registration failed");
        }
        else
        {
            AppLog.Write("hotkey registered: Ctrl+Shift+Q");
        }
    }

    /// <summary>
    /// ホットキーが押されたら範囲選択を開始します。
    /// </summary>
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == WmHotKey && message.WParam.ToInt32() == HotKeyId)
        {
            _ = StartRegionCaptureAsync();
        }

        base.WndProc(ref message);
    }

    /// <summary>
    /// 常駐設定がオンのときは、閉じるボタンでは終了せずタスクトレイへ隠れます。
    /// オフのときはそのまま終了します。
    /// </summary>
    protected override void OnFormClosing(FormClosingEventArgs formClosingEventArgs)
    {
        if (!exitRequested && settings.StayInTray)
        {
            formClosingEventArgs.Cancel = true;
            Hide();
            if (!trayHintShown)
            {
                trayHintShown = true;
                trayIcon.ShowBalloonTip(
                    3000,
                    "QrScreenScan",
                    "タスクトレイに常駐しています。Ctrl+Shift+Qで読み取れます。",
                    ToolTipIcon.Info);
            }
        }

        base.OnFormClosing(formClosingEventArgs);
    }

    /// <summary>
    /// 終了時にホットキーとトレイアイコンを片付けます。
    /// </summary>
    protected override void OnFormClosed(FormClosedEventArgs formClosedEventArgs)
    {
        if (hotKeyRegistered)
        {
            UnregisterHotKey(Handle, HotKeyId);
        }

        trayIcon.Visible = false;
        trayIcon.Dispose();
        AppLog.Write("application exited");
        base.OnFormClosed(formClosedEventArgs);
    }

    /// <summary>
    /// 文字に合わせたサイズのボタンを作ります。
    /// </summary>
    private static Button CreateButton(string buttonText, EventHandler clickHandler)
    {
        Button button = new()
        {
            Text = buttonText,
            AutoSize = true,
            // 既定のGrowOnlyだと、高DPIで組み立て時に実測された大きさが
            // 自動スケーリングで更に拡大され、ボタンが膨らんでしまう。
            // GrowAndShrinkなら実行時の文字サイズに合わせて縮み直す。
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(8, 4, 8, 4),
            Margin = new Padding(0, 0, 8, 6),
        };
        button.Click += clickHandler;
        return button;
    }

    /// <summary>
    /// タスクトレイアイコンと右クリックメニューを用意します。
    /// </summary>
    private void SetupTrayIcon()
    {
        ContextMenuStrip trayMenu = new();
        trayMenu.Items.Add("範囲選択して読み取る", null, async (_, _) => await StartRegionCaptureAsync());
        trayMenu.Items.Add("メイン画面を表示", null, (_, _) => ShowMainForm());
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("終了", null, (_, _) => ExitApplication());

        trayIcon.Icon = LoadApplicationIcon();
        trayIcon.Text = "QrScreenScan (Ctrl+Shift+Q)";
        trayIcon.ContextMenuStrip = trayMenu;
        trayIcon.Visible = settings.StayInTray;
        trayIcon.DoubleClick += (_, _) => ShowMainForm();
    }

    /// <summary>
    /// exeへ埋め込んだアプリアイコンを読み込みます。
    /// </summary>
    private static Icon LoadApplicationIcon()
    {
        using Stream? iconStream = typeof(MainForm).Assembly
            .GetManifestResourceStream("QrScreenScan.app.ico");
        return iconStream is null ? SystemIcons.Application : new Icon(iconStream);
    }

    /// <summary>
    /// メイン画面を表示して前面へ出します。
    /// </summary>
    private void ShowMainForm()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    /// <summary>
    /// アプリケーションを本当に終了します。
    /// </summary>
    private void ExitApplication()
    {
        exitRequested = true;
        Close();
    }

    /// <summary>
    /// 画面全体を撮影し、範囲選択ウィンドウで選ばれた部分を読み取ります。
    /// </summary>
    private async Task StartRegionCaptureAsync()
    {
        if (captureInProgress)
        {
            return;
        }

        captureInProgress = true;
        bool mainFormWasVisible = Visible;
        try
        {
            Hide();
            await Task.Delay(200);

            Rectangle virtualScreenBounds = SystemInformation.VirtualScreen;
            using Bitmap screenshotBitmap = new(
                virtualScreenBounds.Width,
                virtualScreenBounds.Height);
            using (Graphics graphics = Graphics.FromImage(screenshotBitmap))
            {
                graphics.CopyFromScreen(
                    virtualScreenBounds.Location,
                    Point.Empty,
                    virtualScreenBounds.Size);
            }

            // RegionSelectFormが撮影画像の所有権を受け取るため、複製を渡す。
            using RegionSelectForm regionSelectForm = new((Bitmap)screenshotBitmap.Clone());
            DialogResult dialogResult = regionSelectForm.ShowDialog();
            if (dialogResult != DialogResult.OK || regionSelectForm.SelectedBitmap is null)
            {
                statusLabel.Text = "範囲選択をキャンセルしました。";
                AppLog.Write("region capture canceled");
                return;
            }

            using Bitmap selectedBitmap = regionSelectForm.SelectedBitmap;
            DecodeOutcome? outcome = BarcodeDecoder.TryDecode(selectedBitmap);
            HandleDecodeOutcome(outcome, "範囲選択");
        }
        catch (Exception exception)
        {
            statusLabel.Text = $"読み取り中にエラーが発生しました: {exception.Message}";
            AppLog.Write($"region capture failed: {exception.GetType().Name}");
        }
        finally
        {
            captureInProgress = false;
            if (mainFormWasVisible || resultTextBox.TextLength > 0)
            {
                ShowMainForm();
            }
        }
    }

    /// <summary>
    /// クリップボードに入っている画像を読み取ります。
    /// コピー元のアプリで形式が違うため、取得はClipboardImageReaderに任せます。
    /// </summary>
    private void DecodeClipboardImage()
    {
        bool imageFound = ClipboardImageReader.TryRead(
            out Bitmap? clipboardBitmap,
            out string usedFormatName,
            out string availableFormatNames);
        if (!imageFound || clipboardBitmap is null)
        {
            statusLabel.Text = "クリップボードに画像がありません。";
            AppLog.Write($"clipboard image not found: formats={availableFormatNames}");
            return;
        }

        AppLog.Write($"clipboard image retrieved: format={usedFormatName}");
        using (clipboardBitmap)
        {
            DecodeOutcome? outcome = BarcodeDecoder.TryDecode(clipboardBitmap);
            HandleDecodeOutcome(outcome, "クリップボード画像");
        }
    }

    /// <summary>
    /// 読み取り結果を画面とクリップボードへ反映します。
    /// </summary>
    private void HandleDecodeOutcome(DecodeOutcome? outcome, string sourceName)
    {
        if (outcome is null)
        {
            statusLabel.Text = $"{sourceName}からコードを見つけられませんでした。範囲を少し広げて試してください。";
            ShowTrayBalloonTip("コードを見つけられませんでした。", ToolTipIcon.Warning);
            AppLog.Write($"decode not found: source={sourceName}");
            return;
        }

        resultTextBox.Text = outcome.Text;
        openUrlButton.Enabled = TryGetHttpUrl(outcome.Text, out _);
        if (settings.AutoCopyResult)
        {
            Clipboard.SetText(outcome.Text);
            statusLabel.Text = $"{sourceName}から {outcome.FormatName} を読み取り、結果をコピーしました。";
            ShowTrayBalloonTip($"{outcome.FormatName}を読み取り、結果をコピーしました。", ToolTipIcon.Info);
        }
        else
        {
            statusLabel.Text = $"{sourceName}から {outcome.FormatName} を読み取りました。";
            ShowTrayBalloonTip($"{outcome.FormatName}を読み取りました。", ToolTipIcon.Info);
        }
        AppLog.Write($"decode succeeded: source={sourceName} format={outcome.FormatName} length={outcome.Text.Length}");
    }

    /// <summary>
    /// 常駐設定がオンのときだけ、タスクトレイのバルーン通知を出します。
    /// </summary>
    private void ShowTrayBalloonTip(string balloonText, ToolTipIcon balloonIcon)
    {
        if (!settings.StayInTray)
        {
            return;
        }

        trayIcon.ShowBalloonTip(3000, "QrScreenScan", balloonText, balloonIcon);
    }

    /// <summary>
    /// 結果欄の文字列をクリップボードへコピーします。
    /// </summary>
    private void CopyResultText()
    {
        if (resultTextBox.TextLength == 0)
        {
            statusLabel.Text = "コピーする結果がありません。";
            return;
        }

        Clipboard.SetText(resultTextBox.Text);
        statusLabel.Text = "結果をコピーしました。";
    }

    /// <summary>
    /// 結果がhttpまたはhttpsのURLなら、既定のブラウザで開きます。
    /// </summary>
    private void OpenResultUrl()
    {
        if (!TryGetHttpUrl(resultTextBox.Text.Trim(), out Uri? url) || url is null)
        {
            statusLabel.Text = "結果はURLではありません。";
            return;
        }

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = url.ToString(),
            UseShellExecute = true,
        });
    }

    /// <summary>
    /// 文字列がhttpまたはhttpsのURLかどうかを判定します。
    /// </summary>
    private static bool TryGetHttpUrl(string text, out Uri? url)
    {
        bool isUrl = Uri.TryCreate(text.Trim(), UriKind.Absolute, out url)
            && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps);
        if (!isUrl)
        {
            url = null;
        }

        return isUrl;
    }

    /// <summary>
    /// Windowsへホットキーを登録します。
    /// </summary>
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr windowHandle, int hotKeyId, uint modifiers, uint virtualKey);

    /// <summary>
    /// Windowsへ登録したホットキーを解除します。
    /// </summary>
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr windowHandle, int hotKeyId);
}
