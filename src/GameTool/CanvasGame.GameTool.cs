#if CLIENT
using GameUI.Control;
using GameUI.Control.Struct;
namespace GameEntry;

using static CanvasGame;
using static GameTool;
using static SaveSystem;
using static EnemySystem;
using static SkillSystem;
using static PlayerSystem;
using static EffectSystem;
using static UISystem;

/// <summary>CanvasGame 拆分出的职责模块（方法体逐字搬运，行为不变）。</summary>
internal static class GameTool
{
    // FormatNumber 的换算单位：下标即除 10000 的次数。
    private static readonly string[] NumberUnits = { "", "万", "亿", "兆", "京" };

    // 升级消耗突破水晶：展示等级 5 起每 5 级 +1（1~4 级 1 个，5~9 级 2 个，10~14 级 3 个）。
    internal static int GetLevelUpCost() => (playerUpgradeLevel + 1) / 5 + 1;

    /// <summary>累计升级消耗的突破水晶数：第 k 次升级（0 起）消耗 (k+1)/5+1 个。</summary>
    internal static long TotalLevelUpCrystalsSpent(int upgrades)
    {
        if (upgrades <= 0) return 0;
        long q = upgrades / 5;
        long r = upgrades % 5;
        return upgrades + 5 * q * (q - 1) / 2 + q + q * r;
    }

    /// <summary>角色升级累计消耗的水晶数（按当前升级次数推导）。</summary>
    internal static long LevelUpCrystalsSpent => TotalLevelUpCrystalsSpent(playerUpgradeLevel);

    /// <summary>角色升级加成乘数：每消耗 1 个突破水晶 +10% 总属性（累加）。</summary>
    internal static float LevelBonusMultiplier => 1f + LevelUpCrystalsSpent * 0.1f;
    // 升阶消耗碎片：以人物实时等级 L 为基准，每高一级 ×10（G=L-2→1、G=L-1→10、G=L→100、G>L 继续 ×10），下限 1。
    internal static int GetGradeUpCost(int weaponGrade)
    {
        var exp = weaponGrade - PlayerDisplayLevel + 2;
        if (exp <= 0) return 1;
        if (exp >= 10) return int.MaxValue; // 10^10 起超出 int 范围，饱和处理
        return (int)Math.Pow(10, exp);
    }

    internal static float ClampMapScroll(float v) => Math.Clamp(v, MaxMapScroll, 0f);

    /// <summary>读取平台账号的用户 ID 与显示名；当前环境没有平台账号时返回 false。</summary>
    internal static bool TryGetPlatformUser(out long userId, out string? userName)
    {
        userId = 0;
        userName = null;
        try
        {
            var user = GameCore.PlayerAndUsers.Player.LocalPlayer?.User;
            if (user is null) return false;
            userId = user.UserId;
            userName = user.Name;
            return true;
        }
        catch (Exception ex)
        {
            Game.Logger.LogWarning("读取平台账号失败: " + ex.Message);
            return false;
        }
    }

    // 设置项：跳过宝箱动画，直接展示奖励入包。


    /// <summary>
    /// 纯函数：从 EnhanceLevel 反推"下一次强化"需要多少金币。
    /// 费用公式：起始 EnhanceBaseCost，每次 cost = max(cost+1, floor(cost*1.1))。
    /// 完全不依赖 EnhanceCost 字段，避免损坏的缓存值。
    /// </summary>
    internal static long GetCostForLevel(int level)
    {
        if (level <= 0) return EnhanceBaseCost;
        if (level > 100000) return long.MaxValue;
        long cost = EnhanceBaseCost;
        const long Cap = long.MaxValue / 12;
        for (int i = 0; i < level; i++)
        {
            if (cost >= Cap) { cost = long.MaxValue; break; }
            cost = Math.Max(cost + 1, (long)Math.Floor(cost * 1.1));
            if (cost < 0) { cost = long.MaxValue; break; }
        }
        return cost;
    }


    /// <summary>点击主角立绘区域打开个人信息面板。</summary>
    internal static bool IsInsidePlayerPortrait(float x, float y)
    {
        return x >= PlayerImageX && x <= PlayerImageX + PlayerImageWidth &&
               y >= PlayerImageY && y <= PlayerImageY + PlayerImageHeight;
    }


    /// <summary>MatchWidth 下的视口布局：宽度恒为 1080，高度随屏幕比例自适应（≥1920）。
    /// 内容顶部对齐，多出的高度由 PaperPaint 铺满，因此不需要任何坐标偏移。</summary>
    internal static (float OffsetX, float OffsetY, float ViewW, float ViewH) GetViewportLayout()
    {
        var viewport = GameUI.Device.ScreenViewport.Primary.Size;
        var viewW = viewport.Width > 0f ? viewport.Width : DesignWidth;
        var viewH = viewport.Height > 0f ? viewport.Height : DesignHeight;
        return (0f, 0f, viewW, viewH);
    }


    internal static bool TryGetDesignPoint(Canvas target, PointerEventArgs e, out float x, out float y)
    {
        x = 0f;
        y = 0f;
        if (!e.HasPosition)
        {
            return false;
        }
        // MatchWidth 下画布坐标系与设计布局一致（原点对齐、宽度 1080），指针坐标可直接使用。
        x = e.X;
        y = e.Y;
        return true;
    }


    internal static bool IsInsideCircle(float x, float y, float centerX, float centerY, float radius)
    {
        var dx = x - centerX;
        var dy = y - centerY;
        return dx * dx + dy * dy <= radius * radius;
    }


    internal static float ToDegrees(float radians)
    {
        return radians * (180f / MathF.PI);
    }


    internal static float ClampEnhanceScroll(float offset)
    {
        const float pad = 20f;
        float visible = EnhanceBackpackHeight - pad * 2;
        float total = EnhanceGridTotalHeight(ownedEquipment.Count);
        float min = total > visible ? -(total - visible) : 0f;
        if (offset > 0) offset = 0;
        if (offset < min) offset = min;
        return offset;
    }


    internal static float SmoothStep(float t)
    {
        return t * t * (3f - 2f * t);
    }


    internal static PointF Lerp(PointF from, PointF to, float t)
    {
        return new PointF(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t);
    }


    /// <summary>按最大宽度折行绘制文本（中文字符按一个字号宽度估算）。</summary>
    internal static void DrawWrappedText(
        Canvas target,
        string text,
        float centerX,
        float startY,
        float fontSize,
        Color color,
        float maxWidth,
        float lineHeight)
    {
        var maxChars = Math.Max(1, (int)(maxWidth / fontSize));
        var lineY = startY;
        for (var index = 0; index < text.Length; index += maxChars)
        {
            var length = Math.Min(maxChars, text.Length - index);
            DrawText(target, text.Substring(index, length), centerX, lineY, fontSize, color);
            lineY += lineHeight;
        }
    }


    /// <summary>
    /// 按实际测量宽度居中绘制文本（左侧对齐 + 手动偏移），
    /// 不依赖对齐标志，保证任意分辨率与缩放比例下都严格居中。
    /// </summary>
    internal static void DrawCenteredText(Canvas target, string text, float centerX, float y, float fontSize, Color color)
    {
        if (fontId < 0)
        {
            return;
        }

        target.FontFaceId(fontId);
        target.FontSize = fontSize;
        target.TextAlign = TextAlign.Left | TextAlign.Middle;
        target.FillPaint = color;
        var advance = target.MeasureText(0f, 0f, text).advance;
        target.DrawText(centerX - advance / 2f, y, text);
    }


    /// <summary>
    /// 按实测墨迹框中心绘制文本：水平用 Center 对齐（x 即文本中心），
    /// 垂直用基线 + 实测墨迹上下边界反推，落点只由目标中心决定，
    /// 不依赖 TextAlign.Middle 的行盒换算，也不会因绘制时机不同而上下移动。
    /// </summary>
    internal static void DrawInkCenteredText(Canvas target, string text, float centerX, float centerY, float fontSize, Color color)
    {
        if (fontId < 0)
        {
            return;
        }

        target.FontFaceId(fontId);
        target.FontSize = fontSize;
        target.TextAlign = TextAlign.Left;
        target.FillPaint = color;
        var metrics = target.MeasureText(0f, 0f, text);
        var inkCenterOffset = metrics.bounds.Top + metrics.bounds.Height / 2f;
        target.TextAlign = TextAlign.Center;
        target.DrawText(centerX, centerY - inkCenterOffset, text);
    }


    /// <summary>
    /// 等比 contain 绘制图片：在以 (centerX, centerY) 为中心的 maxW×maxH 框内，
    /// 按原图比例 imgW:imgH 缩放后居中绘制，绝不拉长变形。任意分辨率/缩放比例下比例恒定。
    /// </summary>
    internal static void DrawImageContain(Canvas target, GameCore.ResourceType.Image image,
        float imgW, float imgH, float centerX, float centerY, float maxW, float maxH)
    {
        if (imgW <= 0f || imgH <= 0f) return;
        float scale = Math.Min(maxW / imgW, maxH / imgH);
        float drawW = imgW * scale;
        float drawH = imgH * scale;
        target.DrawImage(image, centerX - drawW / 2f, centerY - drawH / 2f, drawW, drawH);
    }


    internal static void DrawText(Canvas target, string text, float x, float y, float fontSize, Color color)
    {
        if (fontId < 0)
        {
            return;
        }

        target.FontFaceId(fontId);
        target.FontSize = fontSize;
        target.TextAlign = TextAlign.Center | TextAlign.Middle;
        target.FillPaint = color;
        target.DrawText(x, y, text);
    }


    /// <summary>
    /// 左对齐绘制文本：按实测宽度把 Center 对齐换算成左边缘。
    /// 引擎在 Left 对齐时仍把 x 当文本中心，所以不能直接用 Left 拼接多段文字。
    /// </summary>
    internal static void DrawTextLeft(Canvas target, string text, float leftX, float y, float fontSize, Color color)
    {
        if (fontId < 0)
        {
            return;
        }

        target.FontFaceId(fontId);
        target.FontSize = fontSize;
        target.TextAlign = TextAlign.Center | TextAlign.Middle;
        target.FillPaint = color;
        var advance = target.MeasureText(0f, 0f, text).advance;
        target.DrawText(leftX + advance / 2f, y, text);
    }


    /// <summary>测量文本在设计坐标下的宽度，用于让图标/文字按实际宽度排布。</summary>
    internal static float MeasureTextWidth(Canvas target, string text, float fontSize)
    {
        if (fontId < 0)
        {
            return 0f;
        }

        target.FontFaceId(fontId);
        target.FontSize = fontSize;
        return target.MeasureText(0f, 0f, text).advance;
    }


    internal static void DrawTextRight(Canvas target, string text, float rightX, float y, float fontSize, Color color)    {
        if (fontId < 0)
        {
            return;
        }

        target.FontFaceId(fontId);
        target.FontSize = fontSize;
        target.TextAlign = TextAlign.Right | TextAlign.Middle;
        target.FillPaint = color;
        target.DrawText(rightX, y, text);
    }


    /// <summary>大数值显示：一万以上按万/亿/兆/京换算，最多保留两位小数。</summary>
    internal static string FormatNumber(long value)
    {
        if (value < 10000)
        {
            return value.ToString();
        }

        var scaled = (double)value;
        var unit = 0;
        while (scaled >= 10000 && unit < NumberUnits.Length - 1)
        {
            scaled /= 10000;
            unit++;
        }

        return scaled.ToString("0.##") + NumberUnits[unit];
    }
}
#endif
