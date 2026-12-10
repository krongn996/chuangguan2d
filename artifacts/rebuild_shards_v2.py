"""
正确的碎片合成逻辑：
1. piece → 内部填充 → 实心拼图形状 alpha 遮罩（拼图内=255，外=0）
2. 武器 cover 填满拼图区域
3. 遮罩武器：去掉拼图范围外的部分
4. 叠 piece 原黑线底图
"""
from PIL import Image, ImageDraw
import os

BASE = r"c:\Users\LIUJIA\Documents\SCE Projects\chuangguan2d\ui\image\pic\equip"

piece_path = os.path.join(BASE, "piece", "piece.png")
piece = Image.open(piece_path).convert("RGBA")
pw, ph = piece.size

# —— 制作实心拼图形状遮罩 ——
# piece 目前只有黑线 alpha>0，内部白色是 alpha=0
# 要得到实心形状：把 piece 转 L（灰度），把所有非零像素变白（255），内部填充
gray = piece.convert("L")
# 二值化：线条→白(255)，其他→黑(0)
bw = gray.point(lambda p: 255 if p > 10 else 0)
# flood fill 内部：从中心种子点开始，把黑色内部填成白色
# 拼图块中心大概在 pw/2, ph/2
mask = Image.new("L", (pw, ph), 0)
mask_draw = ImageDraw.Draw(mask)
# 从拼图内部某点开始 flood fill
import sys
sys.setrecursionlimit(100000)

def flood_fill(img, x, y, new_val):
    stack = [(x, y)]
    old_val = img.getpixel((x, y))
    while stack:
        cx, cy = stack.pop()
        if cx < 0 or cx >= img.size[0] or cy < 0 or cy >= img.size[1]:
            continue
        if img.getpixel((cx, cy)) != old_val:
            continue
        img.putpixel((cx, cy), new_val)
        stack.extend([(cx+1, cy), (cx-1, cy), (cx, cy+1), (cx, cy-1)])

# 从 piece 内部中心偏上（避开凸起/凹陷）开始填
flood_fill(bw, pw // 2, ph // 3, 200)
# 再次 flood fill 把所有剩余的黑色内部也填上
# 外部也是黑，要区分——从左上外部开始，把外部标记为 0
flood_fill(bw, 0, 0, 0)
# 现在：外部是 0，内部是 200，线条是 255
# 统一：非 0 的都变成 255 作为实心遮罩
mask_solid = bw.point(lambda p: 255 if p > 0 else 0)
# 加一点柔化边缘（可选）
print(f"遮罩实心像素: {mask_solid.getchannel('A') if 'A' in mask_solid.getbands() else sum(1 for v in mask_solid.getdata() if v > 0)}")

# —— 合成每个武器 ——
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

    # cover 模式：等比放大完全盖过拼图块
    scale = max(pw / ww, ph / wh) * 1.05
    nw = int(ww * scale)
    nh = int(wh * scale)
    weapon_big = weapon.resize((nw, nh), Image.LANCZOS)

    # 居中贴到画布
    ox = (pw - nw) // 2
    oy = (ph - nh) // 2
    canvas = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
    canvas.paste(weapon_big, (ox, oy), weapon_big)

    # 用实心拼图遮罩掉拼图范围外的武器
    canvas.putalpha(mask_solid)

    # 叠 piece 原黑线底图（黑线条在武器上层）
    final = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
    final.paste(canvas, (0, 0), canvas)   # 下层：武器（已遮罩）
    final.paste(piece, (0, 0), piece)    # 上层：原 piece 黑线

    out_path = os.path.join(BASE, "shard", shard_name)
    final.save(out_path, "PNG")
    print(f"生成: {shard_name}  武器放大 {scale:.2f}x")

print("\n✅ 碎片合成完成（实心遮罩 + piece 黑线叠层）")
