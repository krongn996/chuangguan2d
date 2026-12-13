using GameUI.Enum;

namespace GameEntry;

/// <summary>画布项目的设计坐标与缩放配置。修改后重新编译、调试。</summary>
public static class CanvasProjectSettings
{
    // 横竖屏方向在 config.ini 的 [map] is_landscape 中配置：1 横屏，0 竖屏。
    // 也可以通过编辑器地图配置修改；这里不重复维护一份方向值。

    // 横屏基准尺寸；框架在竖屏时自动使用 1080×1920。
    // 这是设计坐标，不是设备的物理像素尺寸。
    public const int DesignWidth = 1920;
    public const int DesignHeight = 1080;

    // MatchWidth：宽度精确匹配 1080，高度按屏幕比例自适应（主流竖屏手机均 ≥1920）。
    // 主流竖屏比例下左右不裁、上下不裁；画布坐标系 = 1080 × 实际高度，点击坐标与绘制一致。
    public const ScaleMode Scaling = ScaleMode.MatchWidth;
}
