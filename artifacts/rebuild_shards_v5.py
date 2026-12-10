"""
碎片合成 v5：piece 透明化后内外 alpha 都是 0，用双种子点 floodfill 区分内外。
外部从 (0,0) fill 1，内部从中心 fill 2，mask_solid = != 1。
"""
from PIL import Image, ImageDraw
import os

BASE = r"c:\Users\LIUJIA\Documents\SCE Projects\chuangguan2d\ui\image\pic\equip"

piece_path = os.path.join(BASE, "piece", "piece.png")
piece = Image.open(piece_path).convert("RGBA")
pw, ph = piece.size

# —— 构建 mask_solid（拼图形状内=255，外=0）——
# piece 透明化后只有黑线 alpha>0，内外 alpha=0。用双种子点区分。
alpha = piece.split()[3]  # alpha 通道

# 1. 从外部左上角 (0,0) floodfill → 外部标记为 1
bw = alpha.copy()
ImageDraw.floodfill(bw, (0, 0), value=1)

# 2. 从内部中心偏上 floodfill → 内部空区标记为 2
# 拼图形状：上方大矩形 + 下方凸起 + 右侧凸起。中心大概在中间。
ImageDraw.floodfill(bw, (pw // 2, ph // 2), value=2)

# 3. 现在：外部=1，内部空区=2，黑线(alpha>0)=0
# 内部和黑线都在拼图形状内 → mask_solid = p != 1 （外部）
# 黑线单独处理：alpha>0 的也在形状内
# 所以 mask = (bw != 1) OR (alpha > 0)
mask_solid = Image.new("L", (pw, ph), 0)
ba = bw.load()
aa = alpha.load()
ma = mask_solid.load()
for y in range(ph):
    for x in range(pw):
        if ba[x, y] != 1 or aa[x, y] > 0:
            ma[x, y] = 255

print(f"mask_solid 拼图内像素: {sum(1 for y in range(ph) for x in range(pw) if ma[x,y] == 255)}")

# —— 拼图内部铺浅色底 ——
bg = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
bg.paste((248, 248, 248, 255), mask=mask_solid)

# —— 合成武器 cover ——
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
    print(f"碎片: {shard_name}")

print("\n✅ v5 完成（双种子 floodfill + 浅灰底）")
