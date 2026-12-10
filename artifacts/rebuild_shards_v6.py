"""
碎片合成 v6 修正：outer_mask 反相 —— 拼图外=255 清 alpha，拼图内=0 保持武器自身 alpha。
"""
from PIL import Image, ImageDraw
import os

BASE = r"c:\Users\LIUJIA\Documents\SCE Projects\chuangguan2d\ui\image\pic\equip"

piece = Image.open(os.path.join(BASE, "piece", "piece.png")).convert("RGBA")
pw, ph = piece.size

# mask_solid: 拼图内=255，外=0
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

# outer_mask: 拼图外=255（清 alpha），拼图内=0（保持不动） —— mask_solid 反相
outer_mask = mask_solid.point(lambda p: 0 if p > 0 else 255)

# 浅灰底
bg = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
bg.paste((248, 248, 248, 255), mask=mask_solid)

# 合成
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

    # 拼图外 alpha 清 0（用 outer_mask，拼图外=255 → 清 0）
    weapon_alpha = weapon_layer.split()[3]
    weapon_alpha.paste(0, mask=outer_mask)
    weapon_layer.putalpha(weapon_alpha)

    final = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
    final.paste(bg, (0, 0), bg)
    final.paste(weapon_layer, (0, 0), weapon_layer)
    final.paste(piece, (0, 0), piece)

    final.save(os.path.join(BASE, "shard", shard_name), "PNG")
    print(f"碎片: {shard_name}")

print("\n✅ v6 fix 完成")
