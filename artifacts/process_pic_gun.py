"""用 pic 根目录的 gun.png 覆盖 equip/gun.png + 白底透明化 + 裁剪"""
from PIL import Image
import os

src = r"c:\Users\LIUJIA\Documents\SCE Projects\chuangguan2d\ui\image\pic\gun.png"
dst = r"c:\Users\LIUJIA\Documents\SCE Projects\chuangguan2d\ui\image\pic\equip\gun.png"

img = Image.open(src).convert("RGBA")
print(f"原图: {img.size}")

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
