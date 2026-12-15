# 使い方: python3 build/make-icon.py <出力先フォルダ>（app.ico・Dj1.icns・app-icon.png を作る。Pillow が必要）
# app.ico は src/Dj1.App/Assets/、Dj1.icns は build/mac/ に置く。
# DJ1 のアイコン（暗い角丸の四角に、青と橙の 2 枚の円盤とクロスフェーダー）を作る
import sys
from PIL import Image, ImageDraw
S = 1024
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
d.rounded_rectangle([40, 40, S - 40, S - 40], radius=200, fill=(24, 26, 32, 255), outline=(60, 64, 76, 255), width=12)
def platter(cx, cy, r, color):
    d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=(14, 15, 19, 255), outline=color, width=36)
    for k in (0.72, 0.5):
        rr = int(r * k)
        d.ellipse([cx - rr, cy - rr, cx + rr, cy + rr], outline=(50, 54, 64, 255), width=8)
    d.ellipse([cx - 46, cy - 46, cx + 46, cy + 46], fill=color)
platter(300, 430, 185, (63, 197, 240, 255))
platter(724, 430, 185, (255, 154, 60, 255))
d.rounded_rectangle([250, 760, 774, 800], radius=20, fill=(50, 54, 64, 255))
d.rounded_rectangle([462, 712, 562, 848], radius=22, fill=(235, 238, 245, 255))
out = sys.argv[1]
img.save(out + "/app-icon.png")
img.save(out + "/app.ico", sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
img.save(out + "/Dj1.icns")
