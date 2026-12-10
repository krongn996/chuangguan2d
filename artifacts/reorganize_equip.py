"""
1. 创建 equip 子目录：weapon/ effect/ shard/ piece/
2. 分类移动：武器→weapon/，特效→effect/，piece→piece/
3. 合成碎片：piece 底图 + 武器缩略图 → shard/
4. 所有新处理图片做白底透明化 + 裁剪
"""
from PIL import Image
import os, shutil

BASE = r"c:\Users\LIUJIA\Documents\SCE Projects\chuangguan2d\ui\image\pic\equip"
PIC = r"c:\Users\LIUJIA\Documents\SCE Projects\chuangguan2d\ui\image\pic"

# —— 1. 创建目录 ——
for d in ["weapon", "effect", "shard", "piece"]:
    p = os.path.join(BASE, d)
    if not os.path.exists(p):
        os.makedirs(p)

# —— 2. 分类移动 ——
moves = [
    ("xsj.png", "weapon"),
    ("mfz.png", "weapon"),
    ("gun.png", "weapon"),
    ("mfd.png", "effect"),
    ("bullet.png", "effect"),
]
for fname, sub in moves:
    src = os.path.join(BASE, fname)
    dst = os.path.join(BASE, sub, fname)
    if os.path.exists(src):
        shutil.move(src, dst)
        print(f"移动: {fname} → {sub}/")
    elif os.path.exists(dst):
        print(f"已在: {sub}/{fname}")
    else:
        print(f"源不存在跳过: {fname}")

# piece.png 从 pic 根移到 equip/piece/
piece_src = os.path.join(PIC, "piece.png")
piece_dst = os.path.join(BASE, "piece", "piece.png")
if os.path.exists(piece_src):
    shutil.move(piece_src, piece_dst)
    print("移动: piece.png → equip/piece/")

# —— 3. 白底透明化 + 裁剪 ——
THRESHOLD = 240
def process_white_bg(path):
    img = Image.open(path).convert("RGBA")
    w, h = img.size
    px = img.load()
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            if a > 200 and r >= THRESHOLD and g >= THRESHOLD and b >= THRESHOLD:
                avg = (r + g + b) // 3
                if avg >= 250:
                    px[x, y] = (r, g, b, 0)
                else:
                    alpha = max(0, min(255, 255 - (avg - THRESHOLD) * 17))
                    px[x, y] = (r, g, b, alpha)
    bbox = img.getbbox()
    if bbox:
        l, t, r, b = bbox
        pad_x = int((r - l) * 0.04)
        pad_y = int((b - t) * 0.04)
        l, t = max(0, l - pad_x), max(0, t - pad_y)
        r, b = min(w, r + pad_x), min(h, b + pad_y)
        img = img.crop((l, t, r, b))
    img.save(path, "PNG")
    return img

# piece.png 处理
process_white_bg(piece_dst)

# 处理所有 weapon/ 和 effect/ 里的图
for sub in ["weapon", "effect"]:
    d = os.path.join(BASE, sub)
    for f in os.listdir(d):
        if f.endswith(".png"):
            p = os.path.join(d, f)
            before = Image.open(p).convert("RGBA").size
            process_white_bg(p)
            print(f"处理: {sub}/{f}")

# —— 4. 合成碎片：piece 底图 + 武器缩略图 ——
piece = Image.open(piece_dst).convert("RGBA")
piece_w, piece_h = piece.size

weapons = [
    ("xsj.png", "xsj_shard.png"),
    ("mfz.png", "mfz_shard.png"),
    ("gun.png", "gun_shard.png"),
]
for wname, shard_name in weapons:
    wpath = os.path.join(BASE, "weapon", wname)
    if not os.path.exists(wpath):
        print(f"跳过碎片合成，武器不存在: {wname}")
        continue

    weapon = Image.open(wpath).convert("RGBA")
    # 武器缩放到拼图块内部约 65% 大小
    target_w = int(piece_w * 0.65)
    ratio = target_w / weapon.size[0]
    target_h = int(weapon.size[1] * ratio)
    if target_h > piece_h * 0.65:
        ratio = (piece_h * 0.65) / weapon.size[1]
        target_w = int(weapon.size[0] * ratio)
        target_h = int(piece_h * 0.65)
    weapon = weapon.resize((target_w, target_h), Image.LANCZOS)

    # 新建透明画布 = piece 尺寸
    canvas = Image.new("RGBA", (piece_w, piece_h), (0, 0, 0, 0))
    canvas.paste(piece, (0, 0), piece)

    # 武器居中，底部略偏下（给拼图凸起留空间）
    ox = (piece_w - target_w) // 2
    oy = int((piece_h - target_h) * 0.35)
    canvas.paste(weapon, (ox, oy), weapon)

    out_path = os.path.join(BASE, "shard", shard_name)
    canvas.save(out_path, "PNG")
    print(f"合成碎片: {shard_name}  size={canvas.size}")

print("\n✅ 全部完成")
