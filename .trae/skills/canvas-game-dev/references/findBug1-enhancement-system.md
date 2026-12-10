# findBug1 — 强化系统已知漏洞与防御清单

> 来源：开发过程中反复出现的金币超扣、死循环、显示错位等问题汇总，以后审查同类批量计算系统时可直接对照。

---

### 🔴 历史已发生的漏洞（必须防御）

| 编号 | 漏洞描述 | 触发条件 | 修复方式 |
|------|----------|----------|----------|
| BUG-1 | **金币超扣**：循环只比 `coinCount < nextCost`（单次 cost），不比累加 totalCost | EnhanceLevel 低时每级 cost 远小于 coinCount，循环一路冲满 maxCount | 改成 `if (totalCost + nextCost > coinCount) break;` |
| BUG-2 | **MAX 死循环**：`for(i < int.MaxValue)` 跑爆 + long 溢出导致 cost 变负数 + 金币检查彻底失效 | MAX 档位时 EnhanceCost 被写成负数或巨正数 | 用 `while (actual < maxCount)` + 前置 `runningCost > 0 && < long.MaxValue` 检查 + cost 封顶 |
| BUG-3 | **EnhanceCost 字段损坏**：cost 递增爆 long 变成负数/MaxValue，后续 CalcEnhanceBatch 读它直接返回 (0,0) | 任何一次 MAX 死循环后 | 彻底废弃 EnhanceCost 字段作为核心数据源，全部由 EnhanceLevel 反推 |
| BUG-4 | **GetCostForLevel 大 level 死循环**：没有 level 上限 | level 异常值（被修改器改坏 / 溢出）时循环卡爆 | `if (level > 100000) return long.MaxValue;` |
| BUG-5 | **CalcEnhanceBatch 里 `level + actual` 溢出 int** | EnhanceLevel 接近 int.MaxValue 时，`level + actual` 爆成负数 → `GetCostForLevel(负数)` 返回 10 → 误以为每级 10 金币，一路冲 int.MaxValue 卡死 | 入口加 `if (level < 0 || level > 100000) return (0, 0);` |
| BUG-6 | **关闭面板倍率/菜单状态不重置** | 关闭再打开面板，`enhanceSelectedMultiplier` 保留上次值（比如 MAX），容易误点大强化 | `OpenEnhance()` 里重置菜单展开 + 引导阶段强制 x1 |
| BUG-7 | **DrawEnhanceBox 属性公式多 +1** | 调用方传入的 `level` 已经是正确等级，但 DrawEnhanceBox 内部又多乘了一个 `(level+1)` | 改成直接用 `weapon.AttackBonus * level` |
| BUG-8 | **右边框固定 +1 显示** | DrawEnhancePanel 里右边框永远 `enhanceLevel + 1`，选 x100 时也只显示 +1 的属性 | 改成根据当前倍率调 `CalcEnhanceBatch`，显示 `enhanceLevel + actualCount` |

### 🟡 防御性检查清单（写任何批量计算函数都要过一遍）

```
□ 输入值上限：有没有 cap？负数、0、超大值怎么处理？
□ 累加溢出：a + b 会不会爆 long？先查 a > MaxValue - b 再加
□ 循环退出条件：金币/能量/次数耗尽时能自然停吗？还是会跑无穷？
□ 数据源唯一性：有没有"缓存字段 + 权威字段"两份数据？缓存会不会跟权威值漂移？
□ 函数纯性：批量计算函数能不能做到"输入→输出无副作用"？
□ UI 预览与执行同源：预览显示的数值和实际执行用的是不是同一个函数返回值？
□ 面板开关状态重置：关闭再打开时，临时状态（选中档位、菜单展开、滚动位置）要不要重置？
□ 引导阶段强制限制：引导期间有没有强制锁死在单级、单按钮？
```

### 🏗️ 当前强化系统防御体系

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
