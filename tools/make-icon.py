"""QrScreenScanのアプリアイコン (app.ico) を生成する。

白地に黒のQRコード風パターンで、右下だけ青いアクセントを入れる。
小さい表示でもQRコードだと分かるよう、モジュールは粗めに描く。
使い方: python3 tools/make-icon.py
"""

from pathlib import Path

from PIL import Image, ImageDraw

# アイコンに含めるサイズ (ピクセル)
ICON_SIZES = [(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)]

# 描画の基準サイズ。ここで描いてから各サイズへ縮小する。
CANVAS_SIZE = 256
GRID_COUNT = 12  # QR風モジュールを並べるマスの数

BACKGROUND_COLOR = (255, 255, 255, 255)
MODULE_COLOR = (20, 20, 20, 255)
ACCENT_COLOR = (0, 110, 220, 255)


def draw_finder_pattern(draw, grid_x, grid_y, cell_size):
    """QRコードの角にある四角い目印 (ファインダーパターン) を描く。"""
    left = grid_x * cell_size
    top = grid_y * cell_size
    draw.rectangle(
        [left, top, left + cell_size * 3 - 1, top + cell_size * 3 - 1],
        fill=MODULE_COLOR,
    )
    draw.rectangle(
        [
            left + cell_size // 2,
            top + cell_size // 2,
            left + cell_size * 3 - cell_size // 2 - 1,
            top + cell_size * 3 - cell_size // 2 - 1,
        ],
        fill=BACKGROUND_COLOR,
    )
    draw.rectangle(
        [
            left + cell_size,
            top + cell_size,
            left + cell_size * 2 - 1,
            top + cell_size * 2 - 1,
        ],
        fill=MODULE_COLOR,
    )


def draw_module(draw, grid_x, grid_y, cell_size, color):
    """1マス分のモジュールを描く。"""
    left = grid_x * cell_size
    top = grid_y * cell_size
    draw.rectangle(
        [left, top, left + cell_size - 1, top + cell_size - 1],
        fill=color,
    )


def create_icon_image():
    """基準サイズのアイコン画像を作る。"""
    image = Image.new("RGBA", (CANVAS_SIZE, CANVAS_SIZE), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)
    draw.rounded_rectangle(
        [0, 0, CANVAS_SIZE - 1, CANVAS_SIZE - 1],
        radius=CANVAS_SIZE // 8,
        fill=BACKGROUND_COLOR,
    )

    # 余白を1マス分取り、内側にQR風パターンを描く
    margin = CANVAS_SIZE // (GRID_COUNT + 2)
    cell_size = (CANVAS_SIZE - margin * 2) // GRID_COUNT
    # パターンは別画像に描いてから余白の内側へ貼る
    pattern_image = Image.new("RGBA", (cell_size * GRID_COUNT, cell_size * GRID_COUNT), (0, 0, 0, 0))
    pattern_draw = ImageDraw.Draw(pattern_image)
    draw_finder_pattern(pattern_draw, 0, 0, cell_size)
    draw_finder_pattern(pattern_draw, GRID_COUNT - 3, 0, cell_size)
    draw_finder_pattern(pattern_draw, 0, GRID_COUNT - 3, cell_size)

    # その他のモジュールは、QRらしく見える固定配置にする
    module_positions = [
        (4, 0), (6, 0), (4, 2), (7, 2), (5, 3), (8, 3),
        (0, 4), (2, 4), (4, 4), (6, 4), (9, 4), (11, 4),
        (1, 5), (5, 5), (7, 5), (10, 5),
        (3, 6), (6, 6), (8, 6), (11, 6),
        (0, 7), (4, 7), (7, 7), (9, 7),
        (5, 8), (8, 8), (10, 8),
        (4, 9), (6, 9), (11, 9),
        (4, 10), (7, 10), (9, 10),
        (5, 11), (8, 11),
    ]
    for grid_x, grid_y in module_positions:
        draw_module(pattern_draw, grid_x, grid_y, cell_size, MODULE_COLOR)

    # 右下のアクセントは青い2x2マスにする
    for grid_x, grid_y in [(10, 10), (11, 10), (10, 11), (11, 11)]:
        draw_module(pattern_draw, grid_x, grid_y, cell_size, ACCENT_COLOR)

    image.alpha_composite(pattern_image, (margin, margin))
    return image


def main():
    """app.icoと確認用PNGを書き出す。"""
    project_directory = Path(__file__).resolve().parent.parent
    icon_image = create_icon_image()
    icon_image.save(project_directory / "app.ico", format="ICO", sizes=ICON_SIZES)
    icon_image.save(project_directory / "tools" / "app-icon-preview.png", format="PNG")
    print("app.ico written")


if __name__ == "__main__":
    main()
