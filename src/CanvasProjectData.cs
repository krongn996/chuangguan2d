using GameUI.Control.Data;
using GameUI.Control.Data.Struct;
using GameUI.Enum;
using ControlData = GameUI.Control.Data.GameDataControl;
using UIData = GameUI.Data.GameDataGameUI;

namespace GameEntry;

/// <summary>页面、画布和 UI 的代码数编。游戏模式、玩家配置由 editor/data 中的 JSON 管理。</summary>
public sealed class CanvasProjectData : IGameClass
{
    public static readonly GameLink<UIData, UIData> UI = new("Canvas2D.GameUI");
    public static readonly GameLink<ControlData, GameDataControlPage> MainPage = new("Canvas2D.MainPage");
    public static readonly GameLink<ControlData, GameDataControlCanvas> GameCanvas = new("Canvas2D.GameCanvas");
    public static readonly GameLink<ControlData, GameDataControlPanel> UILayer = new("Canvas2D.UILayer");

    public static void OnRegisterGameClass()
    {
        Game.OnGameDataInitialization += Initialize;
    }

    private static void Initialize()
    {
        _ = new GameDataControlCanvas(GameCanvas)
        {
            Name = "GameCanvas",
            Layout = FillParent(),
            IsStatic = false,
            ZIndex = 0,
        };
        _ = new GameDataControlPanel(UILayer)
        {
            Name = "UILayer",
            Layout = FillParent(),
            IsStatic = true, // 容器自身不拦截输入，未来添加的按钮等子控件仍可交互。
            ZIndex = 1,
        };
        _ = new GameDataControlPage(MainPage)
        {
            Name = "MainPage",
            Layout = FillParent(),
            Children = [GameCanvas, UILayer],
        };
        _ = new UIData(UI)
        {
            Name = "画布项目 UI",
            DesignResolutionWidth = CanvasProjectSettings.DesignWidth,
            DesignResolutionHeight = CanvasProjectSettings.DesignHeight,
            ScaleMode = CanvasProjectSettings.Scaling,
            DefaultUI = [MainPage],
        };
    }

    private static Layout FillParent() => new()
    {
        PositionType = UIPositionType.Relative,
        Width = 0,
        Height = 0,
        WidthStretchRatio = 1,
        HeightStretchRatio = 1,
        WidthCompactRatio = 0,
        HeightCompactRatio = 0,
        HorizontalAlignment = GameUI.Enum.HorizontalAlignment.Stretch,
        VerticalAlignment = GameUI.Enum.VerticalAlignment.Stretch,
        HorizontalContentAlignment = GameUI.Enum.HorizontalContentAlignment.Left,
        VerticalContentAlignment = GameUI.Enum.VerticalContentAlignment.Top,
    };
}
