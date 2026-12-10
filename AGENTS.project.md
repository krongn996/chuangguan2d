# 2D 画布项目约定

这是无场景的 2D Canvas 游戏模板。不要自动创建地形、英雄、摇杆或演示触发器。

- 默认游戏模式与玩家配置以 editor/data 下的 JSON 为唯一来源，保存、生成后同步 config.ini。
- Page、Canvas、UILayer 和 GameDataGameUI 配置以 src/CanvasProjectData.cs 为唯一来源，不再创建同名 JSON。
- CanvasGame 在 UI 初始化时通过代码配置创建页面；JSON 游戏模式的 GameUI 留空，避免重复创建。
- src/CanvasGame.cs 包含最小绘图与点击示例，绘图和输入采用画布本地设计坐标。
- 方向由 config.ini 的 map.is_landscape 管理；设计尺寸与缩放由 CanvasProjectSettings.cs 管理。
- 保留正常双端结构。新增玩法状态同步时沿用框架双端事件与消息机制。
- 图片素材约定：所有游戏图片必须为透明背景（去除纯白/浅灰底色）并裁剪掉多余透明边距，只保留少量安全边距；**所有图片只在 `ui/image/pic/` 一处分类存放**（`res/pic` 已废弃），新增或替换图片时先按此规则处理，然后更新代码引用路径。
- 数据修改后使用编辑器或 Headless 生成，再编译 Client-Debug 和 Server-Debug。
