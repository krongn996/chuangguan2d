"""
碎片合成 v4：拼图内部铺浅色背景（否则 piece 内部 alpha=0 透出游戏底色）。
顺序：浅灰底 → 武器 cover 填满（用实心拼图遮罩裁超边）→ piece 原黑线叠层。
"""
from PIL import Image, ImageDraw
import os

BASE = r"c:\Users\LIUJIA\Documents\SCE Projects\chuangguan2d\ui\image\pic\equip"

piece_path = os.path.join(BASE, "piece", "piece.png")
piece = Image.open(piece_path).convert("RGBA")
pw, ph = piece.size

# —— 制作实心拼图形状遮罩 ——
gray = piece.convert("L")
bw = gray.point(lambda p: 255 if p > 10 else 0)
ImageDraw.floodfill(bw, (0, 0), value=1)
mask_solid = bw.point(lambda p: 255 if p != 1 else 0)

# —— 拼图内部铺浅色底 ——
# 新建画布，内部用浅灰（Paper 色），形状外透明
bg = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
bg.paste((248, 248, 248, 255), mask=mask_solid)  # #F8F8F8 接近游戏 Paper 色

weapons = [
    ("xsj.png", "xsj_shard.png"),
    ("mfz.png", "mfz_shard.png"),
    ("gun.png", "gun_shard.png"),
]

for wname, shard_name in weapons:
    wpath = os.path.join(BASE, "weapon", wname)
    if not os.path.exists(wpath):
        print(f"跳过: {wname}")
        continue

    weapon = Image.open(wpath).convert("RGBA")
    ww, wh = weapon.size

    # cover 放大填满
    scale = max(pw / ww, ph / wh) * 1.05
    nw, nh = int(ww * scale), int(wh * scale)
    weapon_big = weapon.resize((nw, nh), Image.LANCZOS)

    # 居中贴画布 → 实心遮罩裁超边
    weapon_layer = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
    ox, oy = (pw - nw) // 2, (ph - nh) // 2
    weapon_layer.paste(weapon_big, (ox, oy), weapon_big)
    weapon_layer.putalpha(mask_solid)

    # 合成：浅灰底 → 武器 → piece 黑线
    final = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
    final.paste(bg, (0, 0), bg)          # 底层：浅灰填充
    final.paste(weapon_layer, (0, 0), weapon_layer)  # 中层：武器（已遮罩）
    final.paste(piece, (0, 0), piece)    # 顶层：原 piece 黑线

    out_path = os.path.join(BASE, "shard", shard_name)
    final.save(out_path, "PNG")
    print(f"生成: {shard_name}")

print("\n✅ 碎片合成完成（浅灰底 + cover 武器 + 黑线叠层）")
