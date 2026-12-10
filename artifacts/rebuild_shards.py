"""
重合成碎片：武器放大 cover 模式填满拼图块，超出部分用 piece 的 alpha 遮罩裁掉。
piece 底图铺底层，武器叠上层，再用 piece alpha 遮罩掉拼图块形状外的武器像素。
"""
from PIL import Image
import os

BASE = r"c:\Users\LIUJIA\Documents\SCE Projects\chuangguan2d\ui\image\pic\equip"

piece_path = os.path.join(BASE, "piece", "piece.png")
piece = Image.open(piece_path).convert("RGBA")
pw, ph = piece.size
piece_mask = piece.split()[3]  # alpha 通道做遮罩

weapons = [
    ("xsj.png", "xsj_shard.png"),
    ("mfz.png", "mfz_shard.png"),
    ("gun.png", "gun_shard.png"),
]

for wname, shard_name in weapons:
    wpath = os.path.join(BASE, "weapon", wname)
    if not os.path.exists(wpath):
        print(f"跳过: {wname} 不存在")
        continue

    weapon = Image.open(wpath).convert("RGBA")
    ww, wh = weapon.size

    # cover 模式：等比放大，确保武器能完全盖过 piece 区域（含拼图凸起）
    scale = max(pw / ww, ph / wh) * 1.08  # 再放大约 8%，确保边缘也盖满
    nw = int(ww * scale)
    nh = int(wh * scale)
    weapon = weapon.resize((nw, nh), Image.LANCZOS)

    # 居中贴到 piece 大小的透明画布上
    ox = (pw - nw) // 2
    oy = (ph - nh) // 2
    canvas = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
    canvas.paste(weapon, (ox, oy), weapon)

    # 用 piece alpha 遮罩掉拼图块形状之外的武器
    canvas.putalpha(piece_mask)

    # 先贴 piece 底图（这样拼图黑线也在）
    final = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
    final.paste(piece, (0, 0), piece)  # 底图：拼图黑线
    final.paste(canvas, (0, 0), canvas)  # 上层：武器（已被 piece alpha 裁好）

    out_path = os.path.join(BASE, "shard", shard_name)
    final.save(out_path, "PNG")
    print(f"生成: {shard_name}  {final.size}  武器放大 {scale:.2f}x  原武器 {ww}x{wh} → {nw}x{nh}")

print("\n✅ 碎片重新合成完成")
