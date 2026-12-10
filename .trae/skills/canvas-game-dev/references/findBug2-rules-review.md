# findBug2 — 开发规则清单漏洞与语义澄清

> 来源：对"重要事项清单"本身做独立审查时发现的 10 个漏洞。这份清单要长期维护，每次新增规则后也要过一遍。

---

### 🔴 V-1 ~ V-5：清单关键规则缺失

| 编号 | 缺失内容 | 正确表述 |
|------|----------|----------|
| V-1 | 素材双目录同步规则已过时 | **res/pic 已废弃**，所有图片只在 `ui/image/pic/` 一处。用户新图流程：丢根目录 → AI 看文件名/内容判分类 → 移动到 `common`/`equip`/`monster`/`people` → 透明化裁剪 → 更新代码引用路径 |
| V-2 | 只说"双端编译必过"，没说生成步骤 | **数据修改流程**：`editor/data 改 JSON → 编辑器或 Headless 生成 → config.ini 同步数据 → 再编译 Client-Debug / Server-Debug`，跳过生成步骤等于数据没进 config.ini，运行时读旧值 |
| V-3 | 顶部栏和引导白框有精确常量但清单没写 | **顶部栏**：`LevelBarCenterX=540, LevelBarGap=40, LevelTextWidth=330, LevelLockSlotWidth=68`；**强化引导白框**：`guideBoxLeft=465, top=512, w=540, h=330`；**面板宽高**：EnhancePanel=1000×1300，ProfilePanel=1000×1300 |
| V-4 | 没说清哪些配置在 JSON、哪些硬编码 | **JSON 来源**：GameData 类（editor/data/**）、玩家配置、地图配置、关卡配置；**硬编码**：强化费用基础值 10、怪物属性增长 ×1.2、反击伤害比例 50%、装备基础属性、引导台词、UI 布局常量。不要把硬编码常量搬到 JSON 也不要反过来 |
| V-5 | 强化防御体系只在 findBug1 里，清单没完整引用 | 任何改强化逻辑的操作必须先读 findBug1 的完整防御链：GetCostForLevel → CalcEnhanceBatch → TryEnhance → DrawEnhanceBox → DrawEnhancePanel 右边框预览 → OpenEnhance 重置 → phase 重置 |

### 🟡 V-6 ~ V-8：语义模糊

| 编号 | 模糊原文 | 应该改成 |
|------|----------|----------|
| V-6 | "不要自动启动编辑器/游戏" | **只有用户明确要求（如"运行一次"/"启动游戏"/"跑一遍"）才启动**；默认改完只做双端编译，0 警告 0 错误后等用户自行在星火编辑器里自测 |
| V-7 | "强化费用从 EnhanceLevel 反推" | EnhanceCost 字段**保留但废弃为核心数据源**，仅在 TryEnhance 执行后 `EnhanceCost = GetCostForLevel(EnhanceLevel)` 同步一下（展示用）；所有计算函数（CalcEnhanceBatch、TryEnhance、DrawEnhanceCostText）**不读 EnhanceCost**，完全从 EnhanceLevel 反推 |
| V-8 | "双端编译必过" | dotnet 路径是 **硬编码绝对路径** `F:\星火编辑器\Update\editor-alpha.spark.xd.com\res\wasm\dotnet_sdk_lite\dotnet.exe`，PATH 里没有 dotnet |

### 🟠 V-9 ~ V-10：防御缺口

| 编号 | 缺口 | 应补的防御 |
|------|------|----------|
| V-9 | coinCount 爆 long.MaxValue 时 UI 层 FormatCoin 可能溢出 | Draw 每帧开头除了 `coinCount < 0 → 0`，还要加 `coinCount > long.MaxValue - 1000000 → long.MaxValue - 1000000`（防极端值传入格式化） |
| V-10 | 引导阶段强制单级的触发条件没写 | 强化引导强制 x1 条件 = `enhanceGuideActive && CurrentWeapon.EnhanceLevel < EnhanceGuideTargetLevel`（目前 EnhanceGuideTargetLevel=3），改引导逻辑时必须同步改 CanShowBatchButtons 属性里的判断 |
