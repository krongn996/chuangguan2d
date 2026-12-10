#if CLIENT
using GameGraph.NodeSystem;

namespace GameEntry;

/// <summary>
/// 显式选择带官方 PBR Neutral 色调映射的 3D RenderPath。
/// 项目不提供 Shader 源码，只引用引擎随包资源；无场景启动时也先绑定主视口。
/// </summary>
public sealed class GameRenderPipeline : IGameClass
{
    private const string RenderPath = "RenderPaths/PbrNeutral3D.xml";

    public static void OnRegisterGameClass()
    {
        Game.OnGameStart += Apply;
        Game.OnGameEnd += Reset;
    }

    private static void Apply()
    {
        if (Renderer.GetMainViewport() is not { } viewport)
        {
            Game.Logger.LogDebug("GameRenderPipeline: 主视口尚未创建，跳过 RenderPath 设置。");
            return;
        }

        if (!viewport.SetRenderPath(RenderPath))
        {
            Game.Logger.LogWarning("GameRenderPipeline: 无法加载 " + RenderPath);
        }
    }

    private static void Reset()
    {
        Game.OnGameStart -= Apply;
        Game.OnGameEnd -= Reset;
    }
}
#endif