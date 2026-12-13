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
internal static class EnemySystem
{

    internal static void LoadLevel(int index)
    {
        var prevLevel = (chapter, levelIndex);
        levelIndex = chapter == 0
            ? Math.Clamp(index, 0, TutorialLevelCount - 1)
            : Math.Max(0, index);
        // 切关（选关箭头、通关前进、锁定换关）后立即存档，防止意外关闭丢进度。
        if ((chapter, levelIndex) != prevLevel)
        {
            TrySave();
        }
        // 到达过的关卡视为已解锁，可用箭头选关；副本进度独立记录，不污染主线。
        if (isMineDungeon)
        {
            // 副本的已通过层数由 OnLevelCleared 记录，进入下一关不提前算作已通过。
        }
        else if (chapter == 1)
        {
            maxUnlockedLevel = Math.Max(maxUnlockedLevel, levelIndex);
        }
        else if (chapter > 1)
        {
            chapterProgress[chapter] = Math.Max(chapterProgress.GetValueOrDefault(chapter), levelIndex);
        }
        monsters.Clear();
        if (isMineDungeon)
        {
            // 无尽矿坑：固定 3 只金矿，攻击恒为 1；第 1 关每只 10 血，之后每关血量翻倍。
            // 体型按关卡分段：1~3 小、4~6 中、7~9 大、10 关起巨。
            var tier = levelIndex / GoldLevelsPerTier;
            var goldImage = tier switch
            {
                0 => GoldSmallImage,
                1 => GoldMediumImage,
                2 => GoldLargeImage,
                _ => GoldHugeImage,
            };
            var goldScale = tier switch
            {
                0 => 0.75f,
                1 => 0.95f,
                2 => 1.15f,
                _ => 1.35f,
            };
            // 每种金矿的源图尺寸：用于等比推导渲染高度，避免宽图被垂直压缩。
            var (goldImgW, goldImgH) = tier switch
            {
                0 => (GoldSmallImgW, GoldSmallImgH),
                1 => (GoldMediumImgW, GoldMediumImgH),
                2 => (GoldLargeImgW, GoldLargeImgH),
                _ => (GoldHugeImgW, GoldHugeImgH),
            };
            // long 计算后封顶，避免高关卡左移溢出。
            var goldHp = levelIndex >= 28
                ? int.MaxValue
                : (int)Math.Min(int.MaxValue, GoldBaseMaxHp * (1L << levelIndex));
            for (var i = 0; i < MonsterCentersX.Length; i++)
            {
                monsters.Add(new Monster
                {
                    CenterX = MonsterCentersX[i],
                    Image = goldImage,
                    ImgW = goldImgW,
                    ImgH = goldImgH,
                    RenderScale = goldScale,
                    Attack = GoldAttack,
                    MaxHp = goldHp,
                    Hp = goldHp,
                });
            }
        }
        else if (chapter == 0)
        {            // 怪物居中排列：1 只居中，2 只并列居中，3 只横向均分。
            var centers = levelIndex switch
            {
                0 => new[] { 540f },
                1 => new[] { 400f, 680f },
                _ => MonsterCentersX,
            };
            for (var i = 0; i < centers.Length; i++)
            {
                // 0-3 中间那只为精英史莱姆：攻击 50、生命 50。
                var isElite = levelIndex == 2 && i == 1;
                monsters.Add(new Monster
                {
                    CenterX = centers[i],
                    IsElite = isElite,
                    Attack = isElite ? EliteSlimeAttack : SlimeAttack,
                    MaxHp = isElite ? EliteSlimeMaxHp : SlimeMaxHp,
                    Hp = isElite ? EliteSlimeMaxHp : SlimeMaxHp,
                });
            }
        }
        else
        {
            // 初始之地：每关 2 只史莱姆 + 中间 1 只精英，默认每关增长 60%，
            // 每 5 关（第 5、10、15…关）这一步增长 100%。
            var growth = 1.0;
            for (var step = 1; step <= levelIndex; step++)
            {
                growth *= step % ChapterOneGrowthMilestone == 0
                    ? ChapterOneMilestoneGrowth
                    : ChapterOneStatGrowth;
            }

            var slimeAttack = (int)Math.Round(ChapterOneSlimeAttack * growth, MidpointRounding.AwayFromZero);
            var slimeMaxHp = (int)Math.Round(ChapterOneSlimeMaxHp * growth, MidpointRounding.AwayFromZero);
            var eliteAttack = (int)Math.Round(ChapterOneEliteAttack * growth, MidpointRounding.AwayFromZero);
            var eliteMaxHp = (int)Math.Round(ChapterOneEliteMaxHp * growth, MidpointRounding.AwayFromZero);
            for (var i = 0; i < MonsterCentersX.Length; i++)
            {
                var isElite = i == 1;
                monsters.Add(new Monster
                {
                    CenterX = MonsterCentersX[i],
                    IsElite = isElite,
                    Attack = isElite ? eliteAttack : slimeAttack,
                    MaxHp = isElite ? eliteMaxHp : slimeMaxHp,
                    Hp = isElite ? eliteMaxHp : slimeMaxHp,
                });
            }
        }
        phase = Phase.Idle;
        attackTarget = null;
        // 跨关保留标记位置：下一关默认选同样位置的怪物；该位置没有怪物则清空。
        markedTarget = markedMonsterIndex >= 0 && markedMonsterIndex < monsters.Count
            ? monsters[markedMonsterIndex]
            : null;
        attackImpactApplied = false;
        damageNumbers.Clear();
        // 进入新一波怪物时回满血量。
        playerHp = playerMaxHp;
        // 每关都从第一个武器栏开始释放技能。
        usedThisCycle.Clear();
        weaponCursor = 0;
        nextAttackMs = Environment.TickCount64 + AutoAttackDelayMs;
    }


    /// <summary>第 1 章击败单只怪物的金币：本关通关奖励的 20%，上下浮动 10%。</summary>
    internal static long GetMonsterKillCoinReward()
    {
        // 无尽矿坑只掉金币：第 1 关每只 100，之后每关递增 50%。
        if (isMineDungeon)
        {
            return GetMineDungeonCoinReward();
        }

        if (chapter != 1)
        {
            return 0L;
        }

        var levelReward = ChapterOneBaseCoinReward + ChapterOneCoinStep * levelIndex;
        var baseReward = levelReward * ChapterOneKillRewardRatio;
        var factor = 1.0 + (CoinRandom.NextDouble() * 2.0 - 1.0) * ChapterOneKillRewardVariance;
        return Math.Max(1L, (long)Math.Round(baseReward * factor, MidpointRounding.AwayFromZero));
    }


    /// <summary>无尽矿坑单关金币：第 1 关 100，之后每关递增 50%。击杀与通关奖励同值。</summary>
    internal static long GetMineDungeonCoinReward()
    {
        var reward = GoldBaseCoinReward * Math.Pow(GoldCoinGrowth, levelIndex);
        return Math.Max(1L, (long)Math.Round(reward, MidpointRounding.AwayFromZero));
    }


    /// <summary>击败怪物的金币直接加到余额，并在右上角显示 +N，不播放掉落动画。</summary>
    internal static void AwardMonsterKillCoins(long amount)
    {
        if (amount <= 0L)
        {
            return;
        }

        coinCount += amount;
        coinGainAmount = amount;
        coinGainShownMs = Environment.TickCount64;
        TrySave();
    }


    /// <summary>
    /// 关卡首次被清空时结算：解锁下一关（上锁后也允许点右箭头前进），
    /// 尾号为 5 或 0 的关卡首次通关额外获得 1 个增幅水晶，重复刷不再获得。
    /// 第 1 章 1-7 起，每次通关随机掉落 1 个武器碎片（三选一）。
    /// </summary>
    internal static void OnLevelCleared()
    {
        if (isMineDungeon)
        {
            // 无尽矿坑：只记录已通过的最高层，不参与主线碎片/水晶奖励。
            mineDungeonLevel = Math.Max(mineDungeonLevel, levelIndex);
            TrySave();
            return;
        }

        // 通关即视为到达，下一关解锁，即便当前处于上锁循环也能用右箭头前进。
        if (chapter == 1)
        {
            maxUnlockedLevel = Math.Max(maxUnlockedLevel, levelIndex + 1);
        }
        else if (chapter > 1)
        {
            chapterProgress[chapter] = Math.Max(chapterProgress.GetValueOrDefault(chapter), levelIndex + 1);
        }

        // 记录通关 + 检查皮肤解锁条件。
        TryRecordLevelClear(chapter, levelIndex);

        // 第 1 章 1-7 起，每次通关随机掉落 1 个碎片（三选一）。
        if (chapter == 1 && levelIndex >= 6)
        {
            TryDropRandomShard();
        }

        if (firstClearedLevels.Contains(levelIndex))
        {
            TrySave();
            return;
        }

        firstClearedLevels.Add(levelIndex);
        // 关卡编号（1 起）尾号为 5 或 0：1-5、1-10、1-15……
        if ((levelIndex + 1) % 5 == 0)
        {
            amplifyCrystalCount += 1;
            amplifyGainAmount = 1;
            amplifyGainShownMs = Environment.TickCount64;
        }
        TrySave();
    }


    /// <summary>三选一：剑/杖/手枪，随机给 +1 碎片。</summary>
    internal static void TryDropRandomShard()
    {
        var pool = new[] { NoviceSword, MagicWand, Pistol };
        var pick = pool[CoinRandom.Next(pool.Length)];
        weaponShardCounts[pick.Id] = weaponShardCounts.TryGetValue(pick.Id, out var c) ? c + 1 : 1;

        // 飘字：右上角 +1 [武器名] 碎片（复用 coinGainShownMs 的显示节奏）。
        shardDropWeapon = pick;
        shardDropShownMs = Environment.TickCount64;
        TrySave();
    }


    internal static void ReturnToPreviousLevel()
    {
        playerHp = playerMaxHp;
        LoadLevel(Math.Max(0, levelIndex - 1));
    }


    /// <summary>选关：当前怪物退场后切换到上一关/下一关。</summary>
    internal static void TrySwitchLevel(int delta)
    {
        // 已开始转场或已排队的关卡作为起点，保证连续快速点击可以继续切换。
        var baseIndex = phase == Phase.MonsterExit || phase == Phase.Walking || levelSwitchQueued
            ? pendingLevelIndex
            : levelIndex;
        var next = baseIndex + delta;
        // 章节内选关：第 0 章只有 0-1~0-3，第 1 章关卡数不限；不跨越章节。
        if (next < 0 || (chapter == 0 && next > TutorialLevelCount - 1))
        {
            return;
        }
        // 未到达过的关卡不允许通过箭头进入；副本以已通过的最高层为上限。
        var selectableLimit = isMineDungeon
            ? Math.Max(mineDungeonLevel, levelIndex)
            : maxUnlockedLevel;
        if (next == baseIndex || next > selectableLimit)
        {
            return;
        }

        // 宝箱与奖励阶段也可点箭头：先结算奖励，完成后再切换到目标关卡。
        if (phase == Phase.ChestDrop ||
            phase == Phase.ChestReady ||
            phase == Phase.ChestOpening ||
            phase == Phase.ItemReveal ||
            phase == Phase.ItemFly)
        {
            pendingLevelIndex = next;
            levelSwitchQueued = true;
            return;
        }

        // 其余战斗/移动阶段都可以选关（死亡与通关弹窗由外层拦截）。
        if (phase != Phase.Idle &&
            phase != Phase.Attacking &&
            phase != Phase.LevelClear &&
            phase != Phase.Walking &&
            phase != Phase.MonsterDrop &&
            phase != Phase.MonsterExit)
        {
            return;
        }

        pendingLevelIndex = next;
        levelSwitchQueued = false;
        attackTarget = null;
        attackImpactApplied = false;
        // 已经在退场时只更新目标关卡，避免连续点击不断重置退场动画。
        if (phase != Phase.MonsterExit)
        {
            phase = Phase.MonsterExit;
            monsterExitStartedMs = Environment.TickCount64;
        }
    }

    // 顶部整体栏在帧末用干净状态单独绘制，避免主场景的任何绘制状态影响它的位置。


    internal static float GetWalkProgress(long nowMs)
    {
        if (phase != Phase.Walking)
        {
            return 0f;
        }

        return Math.Clamp((nowMs - walkStartedMs) / (float)WalkDurationMs, 0f, 1f);
    }


    internal static float GetMonsterDropOffset(int index, long nowMs)
    {
        if (phase != Phase.MonsterDrop)
        {
            return 0f;
        }

        var progress = Math.Clamp(
            (nowMs - dropStartedMs - index * MonsterDropStaggerMs) / (float)MonsterDropDurationMs,
            0f,
            1f);
        var eased = 1f - (1f - progress) * (1f - progress);
        return -MonsterDropDistance * (1f - eased);
    }


    internal static float GetMonsterExitOffset(int index, long nowMs)
    {
        if (phase != Phase.MonsterExit)
        {
            return 0f;
        }

        var progress = Math.Clamp(
            (nowMs - monsterExitStartedMs - index * MonsterExitStaggerMs) / (float)MonsterExitDurationMs,
            0f,
            1f);
        return -MonsterExitDistance * progress * progress;
    }


    /// <summary>
    /// 怪物实际绘制/命中尺寸：保持宽度 = MonsterWidth * RenderScale 不变（不影响横向布局），
    /// 高度按源图比例推导，避免怪物被拉伸变形。绘制与命中判定必须共用此结果。
    /// </summary>
    internal static (float W, float H) GetMonsterRenderSize(Monster monster)
    {
        var w = MonsterWidth * monster.RenderScale;
        var h = MonsterWidth * (monster.ImgH / monster.ImgW) * monster.RenderScale;
        return (w, h);
    }


    /// <summary>点击怪物图标的命中判定，返回存活怪物索引；未命中返回 -1。</summary>
    internal static int HitTestMonster(float x, float y)
    {
        var nowMs = Environment.TickCount64;
        for (var i = 0; i < monsters.Count; i++)
        {
            var monster = monsters[i];
            if (!monster.IsAlive)
            {
                continue;
            }

            var offset = GetMonsterDropOffset(i, nowMs) + GetMonsterExitOffset(i, nowMs);
            var (hitW, hitH) = GetMonsterRenderSize(monster);
            var left = monster.CenterX - hitW / 2f;
            var top = MonsterCenterY - hitH / 2f + offset;
            if (x >= left && x <= left + hitW &&
                y >= top && y <= top + hitH)
            {
                return i;
            }
        }

        return -1;
    }


    internal static void DrawMonsters(Canvas target, long nowMs)
    {
        for (var i = 0; i < monsters.Count; i++)
        {
            var monster = monsters[i];
            var dropOffset = GetMonsterDropOffset(i, nowMs) + GetMonsterExitOffset(i, nowMs);
            var shakeX = GetMonsterShakeOffset(monster, nowMs);
            if (monster.IsAlive)
            {
                var (renderW, renderH) = GetMonsterRenderSize(monster);
                var x = monster.CenterX - renderW / 2f + shakeX;
                var y = MonsterCenterY - renderH / 2f + dropOffset;
                target.DrawImage(monster.Image, x, y, renderW, renderH);

                var barX = monster.CenterX - MonsterHpBarWidth / 2f + shakeX;
                var barY = MonsterCenterY + renderH / 2f + 18f + dropOffset;
                target.FillPaint = PaperPaint;
                target.FillRectangle(barX, barY, MonsterHpBarWidth, 14f);
                if (monster.Hp > 0)
                {
                    target.FillPaint = InkPaint;
                    target.FillRectangle(barX, barY, MonsterHpBarWidth * monster.Hp / monster.MaxHp, 14f);
                }
                target.StrokePaint = InkPaint;
                target.StrokeWidth = 2f;
                target.StrokeRectangle(barX, barY, MonsterHpBarWidth, 14f);
                // 血条下方显示：攻击 / 剩余血量。
                DrawText(target, monster.Attack + "/" + monster.Hp, monster.CenterX + shakeX, barY + 38f, 24f, Muted);

                // 玩家点击指定的目标：怪物上方显示向下的三角箭头。
                if (monster == markedTarget)
                {
                    const float markerWidth = 64f;
                    const float markerHeight = 44f;
                    var markerBottom = MonsterCenterY - renderH / 2f + dropOffset - 16f;
                    target.FillPaint = InkPaint;
                    target.FillTriangle(
                        monster.CenterX + shakeX - markerWidth / 2f,
                        markerBottom - markerHeight,
                        monster.CenterX + shakeX + markerWidth / 2f,
                        markerBottom - markerHeight,
                        monster.CenterX + shakeX,
                        markerBottom);
                }
            }
            else
            {
                target.DrawImage(
                    DefeatedImage,
                    monster.CenterX - 95f + shakeX,
                    MonsterCenterY - 80f + dropOffset,
                    190f,
                    158f);
            }
        }
    }


    /// <summary>受击后的横向衰减震动。</summary>
    internal static float GetMonsterShakeOffset(Monster monster, long nowMs)
    {
        if (monster != hitMonster)
        {
            return 0f;
        }

        var elapsed = nowMs - hitShakeStartedMs;
        if (elapsed < 0 || elapsed >= HitShakeDurationMs)
        {
            return 0f;
        }

        var t = elapsed / (float)HitShakeDurationMs;
        return MathF.Sin(t * MathF.PI * 9f) * 16f * (1f - t);
    }
}
#endif
