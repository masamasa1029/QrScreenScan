// 用語ガイド:
// - タスクトレイ: Windows画面右下の通知領域。ホットキー待ち受けのため常駐する場所。
// - バルーン通知: タスクトレイ付近に出る小さな通知表示。

using System.Runtime.InteropServices;

namespace QrScreenScan;

/// <summary>
/// QrScreenScanのメイン画面です。範囲選択、クリップボード画像の読み取り、
/// テスト用QRコードの表示、結果のコピーとURLを開く操作を提供します。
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

    private bool exitRequested;
    private bool captureInProgress;
    private bool hotKeyRegistered;
    private bool trayHintShown;
    private Form? sampleForm;

    /// <summary>
    /// メイン画面の部品を組み立てます。
    /// </summary>
    internal MainForm()
    {
        Text = $"QrScreenScan v{Program.VersionText}";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(580, 440);
        MinimumSize = new Size(500, 380);
        Font = new Font("Yu Gothic UI", 10);

        TableLayoutPanel rootLayout = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(14),
        };
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(rootLayout);

        Label instructionLabel = new()
        {
            AutoSize = true,
            Text = "画面上のQRコードやバーコードを読み取ります。\r\n" +
                   "ホットキーは Ctrl + Shift + Q です。読み取り結果は自動でコピーされます。",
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
        Button sampleButton = CreateButton("テスト用QRを表示", (_, _) => ShowSampleForm());
        Button exitButton = CreateButton("終了", (_, _) => ExitApplication());
        actionButtonPanel.Controls.AddRange(new Control[]
        {
            regionCaptureButton,
            clipboardButton,
            sampleButton,
            exitButton,
        });
        rootLayout.Controls.Add(actionButtonPanel, 0, 1);

        statusLabel.AutoSize = true;
        statusLabel.Text = "待機中です。";
        statusLabel.Margin = new Padding(0, 0, 0, 8);
        rootLayout.Controls.Add(statusLabel, 0, 2);

        resultTextBox.Dock = DockStyle.Fill;
        resultTextBox.Multiline = true;
        resultTextBox.ScrollBars = ScrollBars.Vertical;
        resultTextBox.PlaceholderText = "読み取り結果がここに表示されます。";
        rootLayout.Controls.Add(resultTextBox, 0, 3);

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
        openUrlButton.Enabled = false;
        openUrlButton.Click += (_, _) => OpenResultUrl();
        resultButtonPanel.Controls.Add(copyButton);
        resultButtonPanel.Controls.Add(openUrlButton);
        rootLayout.Controls.Add(resultButtonPanel, 0, 4);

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
    /// 閉じるボタンでは終了せず、タスクトレイへ隠れます。
    /// 終了は「終了」ボタンかトレイメニューから行います。
    /// </summary>
    protected override void OnFormClosing(FormClosingEventArgs formClosingEventArgs)
    {
        if (!exitRequested)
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

        trayIcon.Icon = SystemIcons.Application;
        trayIcon.Text = "QrScreenScan (Ctrl+Shift+Q)";
        trayIcon.ContextMenuStrip = trayMenu;
        trayIcon.Visible = true;
        trayIcon.DoubleClick += (_, _) => ShowMainForm();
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
    /// Bitmap形式とPNG形式の両方を受け付けます。
    /// </summary>
    private void DecodeClipboardImage()
    {
        IDataObject? clipboardData = Clipboard.GetDataObject();
        Bitmap? clipboardBitmap = null;

        if (clipboardData is not null && clipboardData.GetDataPresent(DataFormats.Bitmap))
        {
            if (clipboardData.GetData(DataFormats.Bitmap) is Image clipboardImage)
            {
                clipboardBitmap = new Bitmap(clipboardImage);
            }
        }
        else if (clipboardData is not null && clipboardData.GetDataPresent("PNG"))
        {
            if (clipboardData.GetData("PNG") is MemoryStream pngStream)
            {
                using Bitmap pngBitmap = new(pngStream);
                clipboardBitmap = new Bitmap(pngBitmap);
            }
        }

        if (clipboardBitmap is null)
        {
            string formatNames = clipboardData is null
                ? "-"
                : string.Join(",", clipboardData.GetFormats());
            statusLabel.Text = "クリップボードに画像がありません。";
            AppLog.Write($"clipboard image not found: formats={formatNames}");
            return;
        }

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
            trayIcon.ShowBalloonTip(
                3000,
                "QrScreenScan",
                "コードを見つけられませんでした。",
                ToolTipIcon.Warning);
            AppLog.Write($"decode not found: source={sourceName}");
            return;
        }

        resultTextBox.Text = outcome.Text;
        statusLabel.Text = $"{sourceName}から {outcome.FormatName} を読み取り、結果をコピーしました。";
        openUrlButton.Enabled = TryGetHttpUrl(outcome.Text, out _);
        Clipboard.SetText(outcome.Text);
        trayIcon.ShowBalloonTip(
            3000,
            "QrScreenScan",
            $"{outcome.FormatName}を読み取り、結果をコピーしました。",
            ToolTipIcon.Info);
        AppLog.Write($"decode succeeded: source={sourceName} format={outcome.FormatName} length={outcome.Text.Length}");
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
    /// 読み取りテスト用のQRコードを表示する小さな画面を開きます。
    /// </summary>
    private void ShowSampleForm()
    {
        if (sampleForm is { IsDisposed: false })
        {
            sampleForm.Show();
            sampleForm.Activate();
            return;
        }

        const string sampleText = "QrScreenScan test https://example.com/";
        Bitmap sampleBitmap = BarcodeImageFactory.CreateQrCodeBitmap(sampleText, 420);

        sampleForm = new Form
        {
            Text = "QrScreenScan テスト用QR",
            StartPosition = FormStartPosition.CenterScreen,
            ClientSize = new Size(460, 560),
            Font = Font,
        };

        PictureBox samplePictureBox = new()
        {
            Dock = DockStyle.Top,
            Height = 440,
            SizeMode = PictureBoxSizeMode.Zoom,
            Image = sampleBitmap,
        };
        Label sampleLabel = new()
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(12, 8, 12, 4),
            Text = "このQRコードをCtrl+Shift+Qで範囲選択して読み取ってください。\r\n" +
                   $"内容: {sampleText}",
        };
        Button copySampleImageButton = CreateButton("QR画像をクリップボードへコピー", (_, _) =>
        {
            // Bitmap形式に加えてPNG形式も入れておくと、受け取る側のアプリで扱いやすい。
            DataObject clipboardData = new();
            clipboardData.SetImage(sampleBitmap);
            using MemoryStream pngStream = new();
            sampleBitmap.Save(pngStream, System.Drawing.Imaging.ImageFormat.Png);
            pngStream.Position = 0;
            clipboardData.SetData("PNG", pngStream);
            Clipboard.SetDataObject(clipboardData, copy: true);
            statusLabel.Text = "テスト用QR画像をクリップボードへコピーしました。";
            AppLog.Write("sample QR image copied to clipboard");
        });
        copySampleImageButton.Dock = DockStyle.Top;

        sampleForm.Controls.Add(copySampleImageButton);
        sampleForm.Controls.Add(sampleLabel);
        sampleForm.Controls.Add(samplePictureBox);
        sampleForm.FormClosed += (_, _) =>
        {
            sampleBitmap.Dispose();
            sampleForm = null;
        };
        sampleForm.Show();
        AppLog.Write("sample QR shown");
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
