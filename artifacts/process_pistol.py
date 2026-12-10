"""批量处理素材白底+裁剪"""
from PIL import Image
import os

THRESHOLD = 240  # 灰度>=240视为白

def process(path):
    img = Image.open(path).convert("RGBA")
    w, h = img.size
    pixels = img.load()
    for y in range(h):
        for x in range(w):
            r, g, b, a = pixels[x, y]
            if a > 200 and r >= THRESHOLD and g >= THRESHOLD and b >= THRESHOLD:
                avg = (r + g + b) // 3
                if avg >= 250:
                    pixels[x, y] = (r, g, b, 0)
                else:
                    alpha = max(0, min(255, 255 - (avg - THRESHOLD) * 17))
                    pixels[x, y] = (r, g, b, alpha)

    bbox = img.getbbox()
    if bbox:
        left, top, right, bottom = bbox
        pad_x = int((right - left) * 0.04)
        pad_y = int((bottom - top) * 0.04)
        left = max(0, left - pad_x)
        top = max(0, top - pad_y)
        right = min(w, right + pad_x)
        bottom = min(h, bottom + pad_y)
        img = img.crop((left, top, right, bottom))

    img.save(path, "PNG")
    print(f"{os.path.basename(path)}: {w}x{h} -> {img.size}")

base = r"c:\Users\LIUJIA\Documents\SCE Projects\chuangguan2d\ui\image\pic\equip"
for f in ["gun.png", "bullet.png"]:
    process(os.path.join(base, f))
