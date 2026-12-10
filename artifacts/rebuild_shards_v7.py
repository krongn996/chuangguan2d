"""
碎片合成 v7：contain 模式，武器缩放到拼图内部居中，留空看清形状。
比例：武器最大宽/高 = piece 宽 * 0.62 / piece 高 * 0.62。
"""
from PIL import Image, ImageDraw
import os

BASE = r"c:\Users\LIUJIA\Documents\SCE Projects\chuangguan2d\ui\image\pic\equip"

piece = Image.open(os.path.join(BASE, "piece", "piece.png")).convert("RGBA")
pw, ph = piece.size

# mask_solid（拼图内=255，外=0）
alpha = piece.split()[3]
bw = alpha.copy()
ImageDraw.floodfill(bw, (0, 0), value=1)
ImageDraw.floodfill(bw, (pw // 2, ph // 2), value=2)
mask_solid = Image.new("L", (pw, ph), 0)
ba = bw.load(); aa = alpha.load(); ma = mask_solid.load()
for y in range(ph):
    for x in range(pw):
        if ba[x, y] != 1 or aa[x, y] > 0:
            ma[x, y] = 255
outer_mask = mask_solid.point(lambda p: 0 if p > 0 else 255)

# 浅灰底
bg = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
bg.paste((248, 248, 248, 255), mask=mask_solid)

# contain 缩放比例：武器占拼图内部约 62%
MAX_W_RATIO = 0.62
MAX_H_RATIO = 0.62

weapons = [("xsj.png", "xsj_shard.png"), ("mfz.png", "mfz_shard.png"), ("gun.png", "gun_shard.png")]
for wname, shard_name in weapons:
    wpath = os.path.join(BASE, "weapon", wname)
    weapon = Image.open(wpath).convert("RGBA")
    ww, wh = weapon.size

    # contain: 等比缩放，完全放入 maxW × maxH
    maxW = pw * MAX_W_RATIO
    maxH = ph * MAX_H_RATIO
    scale = min(maxW / ww, maxH / wh)
    nw, nh = int(ww * scale), int(wh * scale)
    weapon_big = weapon.resize((nw, nh), Image.LANCZOS)

    # 居中贴
    weapon_layer = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
    ox, oy = (pw - nw) // 2, (ph - nh) // 2
    weapon_layer.paste(weapon_big, (ox, oy), weapon_big)

    # 拼图外 alpha 清 0
    weapon_alpha = weapon_layer.split()[3]
    weapon_alpha.paste(0, mask=outer_mask)
    weapon_layer.putalpha(weapon_alpha)

    final = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
    final.paste(bg, (0, 0), bg)
    final.paste(weapon_layer, (0, 0), weapon_layer)
    final.paste(piece, (0, 0), piece)

    final.save(os.path.join(BASE, "shard", shard_name), "PNG")
    print(f"碎片: {shard_name}  weapon {ww}x{wh} → {nw}x{nh}  scale={scale:.2f}x")

print("\n✅ v7 contain 模式完成")
