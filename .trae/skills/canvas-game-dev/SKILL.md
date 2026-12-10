---
name: canvas-game-dev
description: chuangguan2d 项目开发前置检查与规则清单。每次改 CanvasGame.cs 或处理素材前必须过一遍。涵盖代码硬约束、素材约定、强化系统防御链和已知漏洞清单。Do not use for new project scaffolding or unrelated repos.
---

# chuangguan2d 开发规则

项目是无场景 2D Canvas 竖屏闯关游戏，主逻辑全部集中在 `src/CanvasGame.cs`（164KB 单文件）。

---

## ⚡ 快速前置检查（10 秒过一遍）

每次动手改代码前，确认这 5 件事：

1. **dotnet 路径** — PATH 里没有，必须用绝对路径：
   `F:\星火编辑器\Update\editor-alpha.spark.xd.com\res\wasm\dotnet_sdk_lite\dotnet.exe`
2. **素材放哪里** — 只在 `ui/image/pic/` 一处分类，`res/pic` 已废弃不用
3. **要不要启动游戏** — 默认**不启动**，只有用户明确说"运行一次/启动游戏"才启动
4. **用户新图** — 丢到 `ui/image/pic/` 根目录 → AI 判分类 → 移到子文件夹 + 透明化裁剪
5. **双端编译** — 改完必须 Client-Debug + Server-Debug 都过，0 警告 0 错误

---

## 🔧 代码硬约束（踩过坑才知道）

| 规则 | 原因 |
|------|------|
| **旋转用 `RotateDegrees`，不要用 `Rotate`** | Rotate 是弧度制，旋转量异常 |
| **文本居中用 `DrawText`（内部 Center\|Middle）** | `TextAlign.Left` 时引擎仍把 x 当中心，手动 MeasureText 偏移会再偏半个行宽 |
| **关卡数字用 `DrawInkCenteredText`** | `TextAlign.Middle` 按行盒换算基线，宝箱阶段会漂移约 20px |
| **顶部栏帧末绘制 `ShouldDrawTopBarLate()` 必须包含 `amplifyOpen`** | 漏了面板后关卡栏会盖到面板上 |
| **Canvas 设计坐标 1080×1920，竖屏** | config.ini `[map] is_landscape = 0` |

---

## 🎨 素材约定

### 分类（子目录）

| 目录 | 放什么 | 例子 |
|------|--------|------|
| `common/` | 通用图标、装饰、金币、钻石、锁、箭头、设置、增幅水晶、宝箱、地图、强化入口、参考图 | `gold, diamond, lock, jtz, jty, set, zfsj, bx, zfrk` |
| `equip/` | 武器 + 武器特效 | `xsj, mfz, mfd` |
| `monster/` | 怪物 + 死亡替换图 | `slm, jyslm, sw` |
| `people/` | 主角 + 引导形象 | `zj, zj002~004, mf001` |

### 处理规则
- 新图必须透明背景 + 裁剪多余透明边距（留 ~4% 安全边距）
- **禁止代码自动生成或重绘素材**，用户提供的图片只做去白底、裁剪、对比度处理
- 代码路径格式：`image/pic/{分类}/{xxx}.png`（引擎自动拼 `ui/` 前缀）

---

## 📂 数据源唯一性

| 类型 | 来源 | 禁止 |
|------|------|------|
| GameData 数值 | `editor/data/**` JSON | 不要直接 patch `ScopeData.GameDataXxx.*.Data` |
| Page/Canvas/UILayer 配置 | `src/CanvasProjectData.cs` | 不要创建同名 JSON |
| 方向（横/竖） | `config.ini [map] is_landscape` | 不要硬编码在 C# 里 |
| 设计尺寸 | `CanvasProjectSettings.cs` | 不要随便改 |
| 强化费用 10、怪物 ×1.2、反击 50% | CanvasGame.cs 硬编码常量 | 不要搬到 JSON 也不要反过来 |

### 数据修改流程
```
editor/data 改 JSON → 编辑器或 Headless 生成 → config.ini 同步数据 → 再编译
```
跳过生成步骤 = 数据没进 config.ini = 运行时读旧值。

---

## ⚙️ 强化系统（改这里前必读 references/）

### 核心原则
- **EnhanceCost 字段保留但废弃为核心数据源**，仅展示用；所有计算从 EnhanceLevel 反推
- CalcEnhanceBatch 金币检查是 **`totalCost + nextCost > coinCount`**（累加检查），不是只比单次 cost
- 强化引导阶段强制 x1，倍率菜单不展开

### 批量档位
| 档位 | 含义 | 限制 |
|------|------|------|
| x10 / x100 | 最多升 10 / 100 级 | 金币不够时自动停在实际能升的级数 |
| MAX | 一直升到金币不够 | maxCount 用 int.MaxValue，但 CalcEnhanceBatch 有 level>100000 上限保护 |

### 防御链（改强化逻辑时必须同步检查）
```
GetCostForLevel(level)         ← 纯函数，level 有上限，不爆 long
CalcEnhanceBatch(weapon, max)  ← 入口 level 范围检查，累加溢出保护，金币累加检查
TryEnhance(count)              ← 三重铁壁：actual==0 / totalCost<=0 / totalCost>coinCount
DrawEnhanceBox                 ← 属性公式 = AttackBonus * level，不再多 +1
DrawEnhancePanel 右边框         ← 动态 CalcEnhanceBatch，与 TryEnhance 完全同源
OpenEnhance()                  ← 重置菜单/倍率/滚动
phase 切换                     ← ResetAllState 里重置 EnhanceLevel=0
Draw 每帧开头                  ← coinCount < 0 → 0；> MaxValue-1000000 → 封顶
```

---

## 🚫 禁止事项

1. **不要自动启动编辑器/游戏** — 只有用户明确说"运行一次/启动游戏"才启动
2. **不要自己画/替换用户素材** — 只能做去底、裁剪、对比度
3. **不要把硬编码常量搬进 JSON** — 强化费用、怪物增长、反击比例都是代码常量
4. **不要用 `Rotate`（弧度制）** — 旋转一律用 `RotateDegrees`
5. **不要只比单次 cost 做批量计算** — 累加 totalCost 一起检查

---

## 📎 引用

- [findBug1 — 强化系统已知漏洞清单](references/findBug1-enhancement-system.md) — BUG-1 到 BUG-8，每个都有触发条件和修复方式
- [findBug2 — 开发规则审查清单](references/findBug2-rules-review.md) — V-1 到 V-10，规则本身的漏洞 + 防御缺口
