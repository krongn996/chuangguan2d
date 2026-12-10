using GameCore.GameSystem.Data;

namespace GameEntry;

public class GlobalConfig : IGameClass
{
    public static void OnRegisterGameClass()
    {
        // 注册可用的游戏模式。
        // 联机模式下服务器会发送游戏模式字符串，引擎据此选择对应模式。
        GameDataGlobalConfig.AvailableGameModes = new()
        {
            {"", ScopeData.GameDataGameMode.MapGameMode},
            {"MapGameMode", ScopeData.GameDataGameMode.MapGameMode},
        };
        GameDataGlobalConfig.TestGameMode = ScopeData.GameDataGameMode.MapGameMode;
        GameDataGlobalConfig.SinglePlayerTestSlotId = 1;
    }
}
