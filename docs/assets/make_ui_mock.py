"""Generate a UI layout mockup for the simulated scale app (planning stage, v1.2).

Default spec: 5 kg capacity / 0.01 g division, display unit g.
"""
from PIL import Image, ImageDraw, ImageFont

W, H = 1080, 760
BG = "#EDF0F5"
CARD = "#FFFFFF"
BORDER = "#E2E6EF"
TEXT = "#1C2430"
MUTED = "#6B7686"
ACCENT = "#2F6BFF"
LCD = "#0D131A"
DIGIT = "#62E6A8"
LCD_MUTED = "#5C7086"
GREEN_FG = "#12784B"
BTN = "#F3F5F9"
BTN_BORDER = "#DFE4EE"
CRLF = "\\r\\n"

F = {
    "title": ImageFont.truetype("C:/Windows/Fonts/msyhbd.ttc", 20),
    "card": ImageFont.truetype("C:/Windows/Fonts/msyhbd.ttc", 14),
    "bold": ImageFont.truetype("C:/Windows/Fonts/msyhbd.ttc", 14),
    "label": ImageFont.truetype("C:/Windows/Fonts/msyh.ttc", 13),
    "small": ImageFont.truetype("C:/Windows/Fonts/msyh.ttc", 12),
    "tiny": ImageFont.truetype("C:/Windows/Fonts/msyh.ttc", 11),
    "digit": ImageFont.truetype("C:/Windows/Fonts/consolab.ttf", 92),
    "mono": ImageFont.truetype("C:/Windows/Fonts/consola.ttf", 12),
    "monob": ImageFont.truetype("C:/Windows/Fonts/consolab.ttf", 13),
    "unit": ImageFont.truetype("C:/Windows/Fonts/msyhbd.ttc", 24),
}

img = Image.new("RGB", (W, H), BG)
d = ImageDraw.Draw(img)


def rr(x, y, w, h, r=10, fill=None, outline=None, width=1):
    d.rounded_rectangle([x, y, x + w - 1, y + h - 1], radius=r, fill=fill, outline=outline, width=width)


def t(x, y, s, font, fill=TEXT, anchor="la"):
    d.text((x, y), s, font=font, fill=fill, anchor=anchor)


def card(x, y, w, h, title=None):
    rr(x, y, w, h, 12, CARD, BORDER)
    if title:
        t(x + 18, y + 15, title, F["card"])


def combo(x, y, w, text, h=30, font=None):
    font = font or F["label"]
    rr(x, y, w, h, 8, BTN, BTN_BORDER)
    t(x + 9, y + h / 2, text, font, TEXT, "lm")
    t(x + w - 12, y + h / 2, "▾", F["small"], MUTED, "mm")


def button(x, y, w, text, h=30, primary=False):
    if primary:
        rr(x, y, w, h, 8, ACCENT)
        t(x + w / 2, y + h / 2, text, F["bold"], "#FFFFFF", "mm")
    else:
        rr(x, y, w, h, 8, BTN, BTN_BORDER)
        t(x + w / 2, y + h / 2, text, F["label"], TEXT, "mm")


def radio(x, y, label, on=False):
    d.ellipse([x, y + 3, x + 15, y + 18], outline=ACCENT if on else "#B9C2D0", width=2, fill="#FFFFFF")
    if on:
        d.ellipse([x + 4, y + 7, x + 11, y + 14], fill=ACCENT)
    t(x + 22, y + 11, label, F["label"], TEXT, "lm")


def slider(x, y, w, frac, ticks=()):
    d.rounded_rectangle([x, y - 3, x + w, y + 3], radius=3, fill="#E3E8F1")
    d.rounded_rectangle([x, y - 3, x + int(w * frac), y + 3], radius=3, fill=ACCENT)
    kx = x + int(w * frac)
    d.ellipse([kx - 8, y - 8, kx + 8, y + 8], fill="#FFFFFF", outline=ACCENT, width=2)
    for tf, label in ticks:
        tx = x + int(w * tf)
        t(tx, y + 16, label, F["tiny"], MUTED, "ma")


# ---------- header ----------
d.rectangle([0, 0, W, 63], fill="#FFFFFF")
d.line([0, 63, W, 63], fill=BORDER)
d.rounded_rectangle([20, 16, 50, 46], radius=8, fill=ACCENT)
d.line([27, 24, 43, 24], fill="#FFFFFF", width=2)
d.line([35, 24, 35, 39], fill="#FFFFFF", width=2)
d.line([29, 40, 41, 40], fill="#FFFFFF", width=2)
t(62, 20, "电子秤模拟器", F["title"])
t(62, 44, "Scale Simulator v1.2", F["tiny"], MUTED)
rr(756, 18, 186, 28, 14, "#EAF7F0")
d.ellipse([770, 28, 780, 38], fill="#22A06B")
t(788, 32, "COM5 · 9600 8N1 · 已连接", F["small"], GREEN_FG, "lm")
button(954, 16, 44, "刷新")
button(1006, 16, 52, "设置")

# ---------- card A: weight ----------
ax, ay, aw, ah = 24, 88, 636, 312
card(ax, ay, aw, ah)
d.rounded_rectangle([ax + 18, ay + 18, ax + aw - 18, ay + 210], radius=12, fill=LCD)
d.rounded_rectangle([ax + 34, ay + 34, ax + 126, ay + 60], radius=13, fill="#15352A")
d.ellipse([ax + 44, ay + 42, ax + 54, ay + 52], fill=DIGIT)
t(ax + 62, ay + 47, "STABLE", F["tiny"], DIGIT, "lm")

value = "2345.67"
vx = ax + aw - 18 - 46
t(vx, ay + 192, value, F["digit"], DIGIT, "rs")
t(vx + 12, ay + 186, "g", F["unit"], "#8FA6BA", "ls")

t(ax + 36, ay + 100, "NET", F["monob"], LCD_MUTED)
t(ax + 36, ay + 124, "净重", F["small"], LCD_MUTED)
t(ax + 36, ay + 190, "毛重 2345.67 g   皮重 0.00 g", F["tiny"], LCD_MUTED, "ls")

slider(ax + 20, ay + 246, aw - 40, 0.47, [(0, "0"), (0.5, "2.5"), (1, "5 kg")])

ty = ay + 272
t(ax + 20, ty + 7, "目标重量", F["label"], MUTED)
button(ax + 92, ty, 34, "−")
rr(ax + 130, ty, 110, 30, 8, BTN, BTN_BORDER)
t(ax + 185, ty + 15, "2345.67", F["bold"], TEXT, "mm")
button(ax + 244, ty, 34, "+")
t(ax + 294, ty + 7, "步进", F["label"], MUTED)
combo(ax + 334, ty, 86, "0.01 g")
button(ax + 428, ty, 58, "去皮")
button(ax + 492, ty, 58, "清零")

# ---------- card B: simulation + specs ----------
bx, by, bw, bh = 24, 416, 636, 166
card(bx, by, bw, bh, "仿真与规格")
t(bx + 18, by + 42, "加料速度", F["label"], MUTED)
slider(bx + 100, by + 50, 110, 0.55)
t(bx + 18, by + 84, "噪声", F["label"], MUTED)
slider(bx + 100, by + 92, 110, 0.3)

t(bx + 18, by + 126, "稳定判定", F["label"], MUTED)
rr(bx + 96, by + 116, 56, 28, 8, BTN, BTN_BORDER)
t(bx + 124, by + 130, "300", F["label"], TEXT, "mm")
t(bx + 156, by + 130, "ms", F["small"], MUTED, "lm")

t(bx + 246, by + 42, "量程", F["label"], MUTED)
combo(bx + 288, by + 36, 100, "5 kg")
t(bx + 246, by + 84, "分度值", F["label"], MUTED)
combo(bx + 288, by + 78, 108, "0.01 g")

t(bx + 246, by + 126, "单位", F["label"], MUTED)
rr(bx + 288, by + 116, 116, 30, 8, "#EEF2F9", BORDER)
rr(bx + 346, by + 118, 56, 26, 7, "#FFFFFF")
t(bx + 317, by + 131, "kg", F["label"], MUTED, "mm")
t(bx + 374, by + 131, "g", F["label"], ACCENT, "mm")

button(bx + 452, by + 36, 96, "模拟超载")
button(bx + 452, by + 78, 96, "加载曲线")
t(bx + 452, by + 126, "双击数字可直接输入", F["tiny"], MUTED)

# ---------- card C: serial ----------
cx, cy, cw, ch = 684, 88, 372, 244
card(cx, cy, cw, ch, "串口设置")


def field(x, y, label, lx, cxx, cwid, text):
    t(x + lx, y + 7, label, F["label"], MUTED)
    combo(x + cxx, y, cwid, text)


field(cx, cy + 38, "端口", 18, 58, 150, "COM5")
button(cx + 216, cy + 38, 62, "查找")
rr(cx + 288, cy + 38, 66, 30, 8, "#FBEAEA", "#F2C9C9")
t(cx + 321, cy + 53, "已打开", F["small"], "#B4372F", "mm")

field(cx, cy + 78, "波特率", 18, 58, 100, "9600")
field(cx, cy + 78, "数据位", 168, 208, 46, "8")
field(cx, cy + 78, "停止位", 262, 302, 44, "1")

field(cx, cy + 118, "校验", 18, 58, 100, "None")
field(cx, cy + 118, "流控", 168, 208, 46, "无")
field(cx, cy + 118, "编码", 262, 302, 44, "GBK")

button(cx + 18, cy + 160, 150, "关闭串口", primary=True)
t(cx + 182, cy + 175, "已发送 128 帧", F["small"], MUTED)
t(cx + 18, cy + 208, "提示：勾选“自动重连”，串口拔出后可恢复", F["tiny"], MUTED)

# ---------- card D: output ----------
dx, dy, dw, dh = 684, 348, 372, 234
card(dx, dy, dw, dh, "输出设置")
radio(dx + 18, dy + 36, "按键输出")
radio(dx + 118, dy + 36, "连续输出", True)
radio(dx + 220, dy + 36, "稳定后输出")

t(dx + 18, dy + 72, "间隔", F["label"], MUTED)
rr(dx + 58, dy + 66, 66, 28, 8, BTN, BTN_BORDER)
t(dx + 91, dy + 80, "500", F["label"], TEXT, "mm")
t(dx + 128, dy + 80, "ms", F["small"], MUTED, "lm")
button(dx + 186, dy + 66, 84, "立即发送", primary=True)

t(dx + 18, dy + 110, "格式", F["label"], MUTED)
combo(dx + 58, dy + 104, 150, "通用 ST,GS")
t(dx + 216, dy + 118, "变量：{W} {S} {U}", F["tiny"], MUTED)

rr(dx + 18, dy + 142, 336, 28, 8, "#F7F9FC", BORDER)
t(dx + 30, dy + 156, "ST,GS,{W:0.00}g" + CRLF, F["mono"], "#334155", "lm")

t(dx + 18, dy + 180, "预览", F["tiny"], MUTED)
t(dx + 52, dy + 180, "ST,GS,2345.67g" + CRLF + "   |   17 B", F["mono"], "#0F766E")
t(dx + 18, dy + 204, "连续模式下按 500 ms 定时发送，窗口失焦仍生效", F["tiny"], MUTED)

# ---------- log ----------
lx, ly, lw, lh = 24, 600, 1032, 136
card(lx, ly, lw, lh)
t(lx + 18, ly + 14, "通信日志", F["card"])
button(lx + lw - 158, ly + 12, 56, "HEX", 26)
button(lx + lw - 96, ly + 12, 76, "清空", 26)
d.line([lx + 1, ly + 50, lx + lw - 1, ly + 50], fill=BORDER)
t(lx + 110, ly + 25, "TX 128  ·  RX 3  ·  错误 0", F["tiny"], MUTED, "lm")

rows = [
    ("20:31:02.113", "TX", "ST,GS,2345.67g " + CRLF, "17 B"),
    ("20:31:02.613", "TX", "ST,GS,2345.67g " + CRLF, "17 B"),
    ("20:31:03.010", "RX", "OK", "2 B"),
    ("20:31:03.113", "TX", "ST,GS,2345.68g " + CRLF, "17 B"),
]
y = ly + 60
for ts, direction, payload, size in rows:
    color = "#0F766E" if direction == "TX" else "#B45309"
    t(lx + 20, y, ts, F["mono"], MUTED, "lm")
    t(lx + 132, y, direction, F["monob"], color, "lm")
    t(lx + 176, y, payload, F["mono"], "#334155", "lm")
    t(lx + lw - 24, y, size, F["mono"], MUTED, "rm")
    y += 21

img.save("D:/Deepseek_Project/docs/assets/ui-mock.png")
print("saved", img.size)
