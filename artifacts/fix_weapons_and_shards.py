"""处理所有武器图的白底，然后重合成碎片"""
from PIL import Image
import os

BASE = r"c:\Users\LIUJIA\Documents\SCE Projects\chuangguan2d\ui\image\pic\equip"

# —— 1. 处理武器图白底 ——
weapons_to_process = ["xsj.png", "mfz.png", "gun.png"]
for fname in weapons_to_process:
    path = os.path.join(BASE, "weapon", fname)
    img = Image.open(path).convert("RGBA")
    w, h = img.size
    print(f"\n处理武器: {fname}  原尺寸 {w}x{h}")
    print(f"  原图 alpha>0 像素: {sum(1 for px in img.getdata() if px[3] > 0)}")

    # 白底泛洪去底：灰度≥240 视为白 → 透明
    threshold = 240
    px = img.load()
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            if a > 200 and r >= threshold and g >= threshold and b >= threshold:
                avg = (r + g + b) // 3
                if avg >= 250:
                    px[x, y] = (r, g, b, 0)
                else:
                    alpha = max(0, min(255, 255 - (avg - threshold) * 17))
                    px[x, y] = (r, g, b, alpha)

    # 裁剪透明边距
    bbox = img.getbbox()
    if bbox:
        l, t, r, b = bbox
        pad_x = int((r - l) * 0.04)
        pad_y = int((b - t) * 0.04)
        l, t = max(0, l - pad_x), max(0, t - pad_y)
        r, b = min(w, r + pad_x), min(h, b + pad_y)
        img = img.crop((l, t, r, b))

    img.save(path, "PNG")
    print(f"  处理后尺寸: {img.size}")

# —— 2. 合成碎片（复用重建脚本逻辑）——
piece_path = os.path.join(BASE, "piece", "piece.png")
piece = Image.open(piece_path).convert("RGBA")
pw, ph = piece.size

from PIL import ImageDraw
gray = piece.convert("L")
bw = gray.point(lambda p: 255 if p > 10 else 0)
ImageDraw.floodfill(bw, (0, 0), value=1)
mask_solid = bw.point(lambda p: 255 if p != 1 else 0)

bg = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
bg.paste((248, 248, 248, 255), mask=mask_solid)

weapons = [("xsj.png", "xsj_shard.png"), ("mfz.png", "mfz_shard.png"), ("gun.png", "gun_shard.png")]
for wname, shard_name in weapons:
    wpath = os.path.join(BASE, "weapon", wname)
    weapon = Image.open(wpath).convert("RGBA")
    ww, wh = weapon.size

    scale = max(pw / ww, ph / wh) * 1.05
    nw, nh = int(ww * scale), int(wh * scale)
    weapon_big = weapon.resize((nw, nh), Image.LANCZOS)

    weapon_layer = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
    ox, oy = (pw - nw) // 2, (ph - nh) // 2
    weapon_layer.paste(weapon_big, (ox, oy), weapon_big)
    weapon_layer.putalpha(mask_solid)

    final = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
    final.paste(bg, (0, 0), bg)
    final.paste(weapon_layer, (0, 0), weapon_layer)
    final.paste(piece, (0, 0), piece)

    out_path = os.path.join(BASE, "shard", shard_name)
    final.save(out_path, "PNG")
    print(f"\n碎片: {shard_name}")

print("\n✅ 全部完成")
