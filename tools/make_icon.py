"""生成应用图标 app.ico（与界面头部 logo 一致的蓝底白色秤形）。

用法：python tools/make_icon.py
"""
import os

from PIL import Image, ImageDraw

ACCENT = (37, 99, 235, 255)        # #2563EB
WHITE = (255, 255, 255, 255)
OUT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
                   "src", "ScaleSimulator", "app.ico")


def render(size: int) -> Image.Image:
    scale = 8
    n = size * scale
    img = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    pad = int(n * 0.04)
    radius = int(n * 0.22)
    d.rounded_rectangle([pad, pad, n - pad, n - pad], radius=radius, fill=ACCENT)

    # 白色秤形：顶部横梁 + 中柱 + 底座
    lw = max(2, int(n * 0.055))
    top_y = int(n * 0.30)
    bot_y = int(n * 0.74)
    cx = n // 2
    arm = int(n * 0.20)

    d.line([cx - arm, top_y, cx + arm, top_y], fill=WHITE, width=lw)
    d.line([cx, top_y, cx, bot_y], fill=WHITE, width=lw)
    d.line([cx - arm, bot_y, cx + arm, bot_y], fill=WHITE, width=lw)

    # 两个秤盘
    pan_w = int(n * 0.13)
    for px in (cx - arm, cx + arm):
        d.line([px, top_y, px, top_y + int(n * 0.07)], fill=WHITE, width=lw)
        d.line([px - pan_w // 2, top_y + int(n * 0.07), px + pan_w // 2, top_y + int(n * 0.07)],
               fill=WHITE, width=lw)

    return img.resize((size, size), Image.LANCZOS)


def main() -> None:
    sizes = [16, 24, 32, 48, 64, 128, 256]
    base = render(256)
    base.save(OUT, format="ICO", sizes=[(s, s) for s in sizes])
    print("saved", OUT, os.path.getsize(OUT), "bytes")


if __name__ == "__main__":
    main()
