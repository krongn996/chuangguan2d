# 2D 画布项目

新建后直接调试即可看到一个圆形，点击或触摸画布会将圆形移到该位置。
模板没有场景、场景列表或演示触发器，保留正常的双端启动流程。

## 从哪里开始

- 游戏绘图与输入：修改 src/CanvasGame.cs 的 Draw 和 MoveMarker。
- 页面与 UI：修改 src/CanvasProjectData.cs。MainPage、GameCanvas、UILayer 和 UI 配置均为代码数编。
- 按钮、文字、弹窗：添加到 UILayer 下。它位于 Canvas 上方，自身不接收输入，子控件可以正常交互。
- 玩家与队伍：通过数据编辑器修改 GameDataPlayerSettings/PlayerSettings，保存后同步到 config.ini。
- 游戏模式：通过数据编辑器修改 GameDataGameMode/MapGameMode，默认没有场景。

默认页面结构：

    MainPage（正式 Page，全屏）
    ├─ GameCanvas（铺满，绘制游戏内容）
    └─ UILayer（铺满的 Panel，预留普通 UI）

CanvasProjectData 在 OnGameDataInitialization 中注册代码数编。
CanvasGame 在 OnGameUIInitialization 中通过代码 UI 配置创建并挂载 MainPage，
退出时解除事件并销毁页面。JSON 游戏模式的 GameUI 留空，避免重复创建页面。
删除 CanvasGame 的 Draw、MoveMarker 及对应事件绑定即可移除小圆形示例并保留页面启动。

## 横竖屏与设计分辨率

| 设置 | 修改位置 | 默认值 |
| --- | --- | --- |
| 横屏或竖屏 | 编辑器地图配置，或 config.ini 的 map.is_landscape | 1 横屏；改为 0 竖屏 |
| 设计宽度 | src/CanvasProjectSettings.cs → DesignWidth | 1920 |
| 设计高度 | 同一文件的 DesignHeight | 1080 |
| 缩放策略 | 同一文件的 Scaling | ScaleMode.Contain |

方向沿用编辑器地图配置，不在代码中重复维护。设计尺寸和缩放策略集中在代码配置入口。
设计分辨率是 UI 和绘图的坐标基准，不会强制修改设备物理分辨率。
框架使用长边和短边生成横竖屏两套设计尺寸：默认横屏 1920×1080、竖屏 1080×1920；
修改为 1280 和 720 后，对应横屏 1280×720、竖屏 720×1280。
仅交换设计宽高不会切换设备方向；设备方向由 is_landscape 决定。修改后重新调试生效。

Contain 等比缩放并保证设计区域完整可见。在不同屏幕比例下，实际可见区域可能更大。
MainPage、Canvas 和 UILayer 始终铺满视口；Canvas.ActualSize 返回当前可用设计尺寸。
Canvas 使用 DesignResolution 坐标模式。输入示例把屏幕像素转为画布本地设计坐标，
绘图与输入使用同一坐标系，无需再手工乘设备像素比。

## 数据归属与编译

游戏模式和玩家配置的唯一来源是 editor/data 下的 JSON，保存后由编辑器生成代码和配置。
UI 的唯一来源是 CanvasProjectData.cs，不要再创建同名的 JSON 数编或修改生成代码。
界面编辑器可检查代码 UI 的运行结果；结构和属性请回到 C# 源码修改。
修改玩家槽位时使用数据编辑器的玩家配置，并保存同步 config.ini，避免双方槽位不一致。

普通调试会生成数据并编译两端。只改代码时也可以使用：

    dotnet build src/GameEntry.csproj -c Client-Debug
    dotnet build src/GameEntry.csproj -c Server-Debug

DataGenerated、TriggerGenerated、Metadata.json 和 EntryInfo.json 由编辑器生成，不要手工维护。
