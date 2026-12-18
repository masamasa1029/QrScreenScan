// 用語ガイド:
// - オーバーレイ: 画面全体に重ねて表示する、範囲選択専用のウィンドウ。
// - 仮想スクリーン: 複数モニターを1つの大きな座標空間として扱った範囲。

namespace QrScreenScan;

/// <summary>
/// 撮影済みの画面全体を表示し、ドラッグで読み取り範囲を選ぶウィンドウです。
/// 選択範囲は元の撮影画像から切り取るため、案内文字などが結果に混ざりません。
/// </summary>
internal sealed class RegionSelectForm : Form
{
    private readonly Bitmap screenshotBitmap;
    private Point dragStartPoint;
    private Rectangle selectionRectangle;
    private bool isDragging;

    /// <summary>
    /// 撮影済み画面を受け取って、範囲選択ウィンドウを作ります。
    /// </summary>
    /// <param name="screenshotBitmap">仮想スクリーン全体の撮影画像です。このウィンドウが所有します。</param>
    internal RegionSelectForm(Bitmap screenshotBitmap)
    {
        this.screenshotBitmap = screenshotBitmap;

        // 範囲選択は仮想スクリーンの物理ピクセル座標で扱うため、
        // DPIによる自動拡大の対象から外して座標系を変えない。
        AutoScaleMode = AutoScaleMode.None;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = SystemInformation.VirtualScreen;
        TopMost = true;
        ShowInTaskbar = false;
        KeyPreview = true;
        Cursor = Cursors.Cross;
        DoubleBuffered = true;
        Text = "QrScreenScan 範囲選択";
    }

    /// <summary>選択範囲を切り取った画像です。キャンセル時はnullです。</summary>
    internal Bitmap? SelectedBitmap { get; private set; }

    /// <summary>
    /// 撮影画像を暗く表示し、選択範囲だけ明るく描画します。
    /// </summary>
    protected override void OnPaint(PaintEventArgs paintEventArgs)
    {
        base.OnPaint(paintEventArgs);
        Graphics graphics = paintEventArgs.Graphics;

        graphics.DrawImage(screenshotBitmap, ClientRectangle);
        using SolidBrush dimBrush = new(Color.FromArgb(120, Color.Black));
        graphics.FillRectangle(dimBrush, ClientRectangle);

        if (selectionRectangle.Width > 0 && selectionRectangle.Height > 0)
        {
            Rectangle sourceRectangle = ConvertClientRectangleToBitmapRectangle(selectionRectangle);
            graphics.DrawImage(
                screenshotBitmap,
                selectionRectangle,
                sourceRectangle,
                GraphicsUnit.Pixel);
            using Pen borderPen = new(Color.DeepSkyBlue, 2);
            graphics.DrawRectangle(borderPen, selectionRectangle);

            string sizeText = $"{sourceRectangle.Width} x {sourceRectangle.Height}";
            SizeF textSize = graphics.MeasureString(sizeText, Font);
            RectangleF textBackground = new(
                selectionRectangle.Left,
                Math.Max(0, selectionRectangle.Top - textSize.Height - 4),
                textSize.Width + 8,
                textSize.Height + 4);
            using SolidBrush textBackgroundBrush = new(Color.FromArgb(200, Color.Black));
            graphics.FillRectangle(textBackgroundBrush, textBackground);
            graphics.DrawString(sizeText, Font, Brushes.White, textBackground.Left + 4, textBackground.Top + 2);
        }

        const string instructionText = "ドラッグでQRコードやバーコードの範囲を選択 / Escでキャンセル";
        SizeF instructionSize = graphics.MeasureString(instructionText, Font);
        RectangleF instructionBackground = new(12, 12, instructionSize.Width + 16, instructionSize.Height + 10);
        using SolidBrush instructionBrush = new(Color.FromArgb(210, Color.Black));
        graphics.FillRectangle(instructionBrush, instructionBackground);
        graphics.DrawString(instructionText, Font, Brushes.White, 20, 17);
    }

    /// <summary>
    /// ドラッグ開始位置を記録します。
    /// </summary>
    protected override void OnMouseDown(MouseEventArgs mouseEventArgs)
    {
        base.OnMouseDown(mouseEventArgs);
        if (mouseEventArgs.Button == MouseButtons.Left)
        {
            isDragging = true;
            dragStartPoint = mouseEventArgs.Location;
            selectionRectangle = new Rectangle(dragStartPoint, Size.Empty);
            Invalidate();
        }
        else if (mouseEventArgs.Button == MouseButtons.Right)
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }
    }

    /// <summary>
    /// ドラッグ中の選択範囲を更新します。
    /// </summary>
    protected override void OnMouseMove(MouseEventArgs mouseEventArgs)
    {
        base.OnMouseMove(mouseEventArgs);
        if (!isDragging)
        {
            return;
        }

        selectionRectangle = CreateNormalizedRectangle(dragStartPoint, mouseEventArgs.Location);
        Invalidate();
    }

    /// <summary>
    /// ドラッグ終了時に、選択範囲を撮影画像から切り取ります。
    /// </summary>
    protected override void OnMouseUp(MouseEventArgs mouseEventArgs)
    {
        base.OnMouseUp(mouseEventArgs);
        if (!isDragging || mouseEventArgs.Button != MouseButtons.Left)
        {
            return;
        }

        isDragging = false;
        selectionRectangle = CreateNormalizedRectangle(dragStartPoint, mouseEventArgs.Location);
        if (selectionRectangle.Width < 10 || selectionRectangle.Height < 10)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            return;
        }

        Rectangle sourceRectangle = ConvertClientRectangleToBitmapRectangle(selectionRectangle);
        SelectedBitmap = new Bitmap(sourceRectangle.Width, sourceRectangle.Height);
        using Graphics graphics = Graphics.FromImage(SelectedBitmap);
        graphics.DrawImage(
            screenshotBitmap,
            new Rectangle(0, 0, sourceRectangle.Width, sourceRectangle.Height),
            sourceRectangle,
            GraphicsUnit.Pixel);

        DialogResult = DialogResult.OK;
        Close();
    }

    /// <summary>
    /// Escキーで範囲選択をキャンセルします。
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs keyEventArgs)
    {
        base.OnKeyDown(keyEventArgs);
        if (keyEventArgs.KeyCode == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }
    }

    /// <summary>
    /// 2点から、左上を起点にした矩形を作ります。
    /// </summary>
    private static Rectangle CreateNormalizedRectangle(Point firstPoint, Point secondPoint)
    {
        int left = Math.Min(firstPoint.X, secondPoint.X);
        int top = Math.Min(firstPoint.Y, secondPoint.Y);
        int width = Math.Abs(firstPoint.X - secondPoint.X);
        int height = Math.Abs(firstPoint.Y - secondPoint.Y);
        return new Rectangle(left, top, width, height);
    }

    /// <summary>
    /// ウィンドウ上の座標を、撮影画像上の座標へ変換します。
    /// DPIスケーリングで表示サイズと画像サイズがずれる場合にも対応します。
    /// </summary>
    private Rectangle ConvertClientRectangleToBitmapRectangle(Rectangle clientRectangle)
    {
        float horizontalScale = (float)screenshotBitmap.Width / Math.Max(1, ClientSize.Width);
        float verticalScale = (float)screenshotBitmap.Height / Math.Max(1, ClientSize.Height);

        int left = Math.Clamp((int)Math.Round(clientRectangle.Left * horizontalScale), 0, screenshotBitmap.Width - 1);
        int top = Math.Clamp((int)Math.Round(clientRectangle.Top * verticalScale), 0, screenshotBitmap.Height - 1);
        int width = Math.Clamp(
            (int)Math.Round(clientRectangle.Width * horizontalScale),
            1,
            screenshotBitmap.Width - left);
        int height = Math.Clamp(
            (int)Math.Round(clientRectangle.Height * verticalScale),
            1,
            screenshotBitmap.Height - top);
        return new Rectangle(left, top, width, height);
    }

    /// <summary>
    /// 撮影画像を破棄します。切り取った選択画像は呼び出し側が所有します。
    /// </summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            screenshotBitmap.Dispose();
        }

        base.Dispose(disposing);
    }
}
