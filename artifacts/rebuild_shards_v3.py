"""
正确的碎片合成逻辑 v3：用 ImageDraw.floodfill 做实心拼图遮罩
"""
from PIL import Image, ImageDraw
import os

BASE = r"c:\Users\LIUJIA\Documents\SCE Projects\chuangguan2d\ui\image\pic\equip"

piece_path = os.path.join(BASE, "piece", "piece.png")
piece = Image.open(piece_path).convert("RGBA")
pw, ph = piece.size

# —— 制作实心拼图形状遮罩 ——
# 1. piece 转灰度 → 二值化：线条=255，其他=0
gray = piece.convert("L")
bw = gray.point(lambda p: 255 if p > 10 else 0)

# 2. 从左上外部 floodfill 把外部标为 1（和内部 0 区分）
ImageDraw.floodfill(bw, (0, 0), value=1)

# 3. 现在：外部=1，内部空区=0，线条=255
# 把内部空区(0)和线条(255)都变成 255（实心拼图），外部(1)变 0
mask_solid = bw.point(lambda p: 255 if p != 1 else 0)

# —— 合成每个武器 ——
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

    # cover 放大填满 + 多 5% 保险
    scale = max(pw / ww, ph / wh) * 1.05
    nw, nh = int(ww * scale), int(wh * scale)
    weapon_big = weapon.resize((nw, nh), Image.LANCZOS)

    # 居中贴画布
    canvas = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
    ox, oy = (pw - nw) // 2, (ph - nh) // 2
    canvas.paste(weapon_big, (ox, oy), weapon_big)

    # 实心遮罩 → 裁掉拼图外的武器
    canvas.putalpha(mask_solid)

    # 再叠原 piece 黑线（线条在武器之上）
    final = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
    final.paste(canvas, (0, 0), canvas)
    final.paste(piece, (0, 0), piece)

    out_path = os.path.join(BASE, "shard", shard_name)
    final.save(out_path, "PNG")
    print(f"生成: {shard_name}  weapon {ww}x{wh} → {nw}x{nh}  scale={scale:.2f}x")

print("\n✅ done")
