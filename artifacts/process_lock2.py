"""lock2.png 白底透明化 + 裁剪多余透明边距"""
from PIL import Image
import os

input_path = r"c:\Users\LIUJIA\Documents\SCE Projects\chuangguan2d\ui\image\pic\common\lock2.png"
out_path = input_path  # 覆盖原文件

img = Image.open(input_path).convert("RGBA")
print(f"原始尺寸: {img.size}")

# 泛洪去白底：把接近纯白的像素设为全透明
threshold = 240  # 灰度 >=240 视为白
pixels = img.load()
w, h = img.size
for y in range(h):
    for x in range(w):
        r, g, b, a = pixels[x, y]
        # 接近纯白且 alpha 较高
        if a > 200 and r >= threshold and g >= threshold and b >= threshold:
            avg = (r + g + b) // 3
            # 纯白 (255) → 完全透明；接近白 (240-254) → 按亮度算透明度
            alpha = max(0, min(255, 255 - (avg - threshold) * 17))
            if avg >= 250:
                alpha = 0
            pixels[x, y] = (r, g, b, alpha)

# 裁剪透明边距
bbox = img.getbbox()
if bbox:
    left, top, right, bottom = bbox
    # 留 4% 安全边距
    pad_x = int((right - left) * 0.04)
    pad_y = int((bottom - top) * 0.04)
    left = max(0, left - pad_x)
    top = max(0, top - pad_y)
    right = min(w, right + pad_x)
    bottom = min(h, bottom + pad_y)
    img = img.crop((left, top, right, bottom))

print(f"输出尺寸: {img.size}")
img.save(out_path, "PNG")
print(f"已保存到: {out_path}")
