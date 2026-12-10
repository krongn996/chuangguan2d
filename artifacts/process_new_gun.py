"""替换新 gun.png 并处理白底+裁剪"""
from PIL import Image
import os

src = r"c:\Users\LIUJIA\AppData\Roaming\Trae CN\User\workspaceStorage\01468bb59132d8835b063b56b6066ed4\paste-files\633c6f86-f476-486c-bb9c-4b39d8cac455_image.png"
dst = r"c:\Users\LIUJIA\Documents\SCE Projects\chuangguan2d\ui\image\pic\equip\gun.png"

img = Image.open(src).convert("RGBA")
print(f"原图: {img.size}")

# 泛洪去白底：灰度>=240 视为白
threshold = 240
pixels = img.load()
w, h = img.size
for y in range(h):
    for x in range(w):
        r, g, b, a = pixels[x, y]
        if a > 200 and r >= threshold and g >= threshold and b >= threshold:
            avg = (r + g + b) // 3
            alpha = max(0, min(255, 255 - (avg - threshold) * 17))
            if avg >= 250:
                alpha = 0
            pixels[x, y] = (r, g, b, alpha)

# 裁剪透明边距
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

print(f"输出: {img.size}")
img.save(dst, "PNG")
print(f"已保存到: {dst}")
