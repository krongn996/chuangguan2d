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
            // 主线章节：每章一个生成器，新增章节只需在这里加 case，不再堆 if/else。
            switch (chapter)
            {
                case 1:
                    BuildChapterOneSlimes();
                    break;
                case 2:
                    BuildChapterTwoMonsters();
                    break;
                default:
                    // 第 3~6 章尚未设计，暂用第 1 章阵容占位。
                    BuildChapterOneSlimes();
                    break;
            }
        }
        phase = Phase.Idle;
        attackTarget = null;
        // 跨关保留标记位置：下一关默认选同样位置的怪物；该位置没有怪物则清空。
        markedTarget = markedMonsterIndex >= 0 && markedMonsterIndex < monsters.Count
            ? monsters[markedMonsterIndex]
            : null;
        attackImpactApplied = false;
        poisonTickAtMs = 0;
        playerBuffStartedMs.Clear();
        nextPlayerBuffStartMs = 0L;
        damageNumbers.Clear();
        // 进入新一波怪物时回满血量。
        playerHp = playerMaxHp;
        // 每关都从第一个武器栏开始释放技能。
        usedThisCycle.Clear();
        weaponCursor = 0;
        // 新关卡：清空效果类装备的运行时状态（先机临时效果、常驻效果）。
        effectBuffRounds.Clear();
        effectBurstStartedMs.Clear();
        permanentEffectActive = false;
        effectRoundStarted = false;
        effectCastPending = false;
        effectCastEndMs = 0L;
        nextAttackMs = Environment.TickCount64 + AutoAttackDelayMs;
    }

    /// <summary>第 1 章「初始之地」：史莱姆家族，数值沿用原有成长曲线。</summary>
    internal static void BuildChapterOneSlimes()
    {
        BuildMonsterLineup(SlimeSkins, ChapterOneSlimeAttack, ChapterOneSlimeMaxHp, ChapterOneEliteAttack, ChapterOneEliteMaxHp);
    }

    /// <summary>第 2 章：1-4 树精、5-9 狼，之后每 5 关交替循环。</summary>
    internal static void BuildChapterTwoMonsters()
    {
        var skins = IsTreantLevel(levelIndex) ? TreantSkins : WolfSkins;
        BuildMonsterLineup(skins, ChapterTwoSideAttack, ChapterTwoSideMaxHp, ChapterTwoMiddleAttack, ChapterTwoMiddleMaxHp);
    }

    /// <summary>第 2 章怪物家族：1-4 树精，5-9 狼，之后每 5 关轮换（树精/狼）。</summary>
    private static bool IsTreantLevel(int index)
    {
        var levelNumber = index + 1;
        if (levelNumber <= 4) return true;
        return ((levelNumber - 5) / 5) % 2 == 1;
    }

    /// <summary>通用阵容生成：数值按关卡成长放缩，外观按关卡分段取 4 级皮肤阶梯（两侧=当前级，中间=下一级）。</summary>
    internal static void BuildMonsterLineup(MonsterSkin[] skins, int sideAttack, int sideMaxHp, int middleAttack, int middleMaxHp)
    {
        // 默认每关增长 60%，每 5 关（第 5、10、15…关）这一步增长 100%。
        var growth = 1.0;
        for (var step = 1; step <= levelIndex; step++)
        {
            growth *= step % ChapterOneGrowthMilestone == 0
                ? ChapterOneMilestoneGrowth
                : ChapterOneStatGrowth;
        }

        var sideAtk = (int)Math.Round(sideAttack * growth, MidpointRounding.AwayFromZero);
        var sideHp = (int)Math.Round(sideMaxHp * growth, MidpointRounding.AwayFromZero);
        var midAtk = (int)Math.Round(middleAttack * growth, MidpointRounding.AwayFromZero);
        var midHp = (int)Math.Round(middleMaxHp * growth, MidpointRounding.AwayFromZero);

        // 皮肤分段：1-9 普通+精英 / 10-19 精英+王 / 20 起 王+皇帝。
        var levelNumber = levelIndex + 1;
        var tier = levelNumber <= 9 ? 0 : levelNumber <= 19 ? 1 : 2;
        var sideSkin = skins[tier];
        var middleSkin = skins[Math.Min(tier + 1, skins.Length - 1)];
        for (var i = 0; i < MonsterCentersX.Length; i++)
        {
            var isMiddle = i == 1;
            var skin = isMiddle ? middleSkin : sideSkin;
            monsters.Add(new Monster
            {
                CenterX = MonsterCentersX[i],
                IsElite = isMiddle,
                Image = skin.Image,
                ImgW = skin.ImgW,
                ImgH = skin.ImgH,
                Attack = isMiddle ? midAtk : sideAtk,
                MaxHp = isMiddle ? midHp : sideHp,
                Hp = isMiddle ? midHp : sideHp,
            });
        }
    }


    /// <summary>主线单关通关金币：第 1 章 1-1 起 300、第 2 章 2-1 起 2000，之后都是每关 +100；其他章节暂为 0。</summary>
    internal static long GetLevelCoinReward()
    {
        return chapter switch
        {
            1 => ChapterOneBaseCoinReward + ChapterOneCoinStep * levelIndex,
            2 => ChapterTwoBaseCoinReward + ChapterOneCoinStep * levelIndex,
            _ => 0L,
        };
    }


    /// <summary>击败单只怪物的金币：本关通关奖励的 20%，上下浮动 10%。</summary>
    internal static long GetMonsterKillCoinReward()
    {
        // 无尽矿坑只掉金币：第 1 关每只 100，之后每关递增 50%。
        if (isMineDungeon)
        {
            return GetMineDungeonCoinReward();
        }

        var levelReward = GetLevelCoinReward();
        if (levelReward <= 0L)
        {
            return 0L;
        }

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

        // 记录本关最短通关时长（毫秒）：从本关加载到怪物全灭，只保留最快一次。
        var clearElapsedMs = Environment.TickCount64 - levelClearTimerStartMs;
        if (clearElapsedMs > 0)
        {
            var clearFlag = chapter * 100 + levelIndex;
            if (!fastestClearMs.TryGetValue(clearFlag, out var bestClearMs) || clearElapsedMs < bestClearMs)
            {
                fastestClearMs[clearFlag] = clearElapsedMs;
            }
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
        var levelFlag = chapter * 100 + levelIndex;
        var firstClear = !clearedLevelFlags.Contains(levelFlag);
        TryRecordLevelClear(chapter, levelIndex);

        // 碎片掉落：第 1 章 1-7 起；第 2 章所有关卡都掉。只掉本池里已获得的武器。
        if (chapter >= 1 && (chapter != 1 || levelIndex >= 6))
        {
            TryDropRandomShard();
        }

        // 每次通关 10% 概率掉落本关武器池中尚未获得的一件；2-1 首通必掉森源长弓。
        TryDropWeaponOnClear(firstClear);

        // 突破水晶按累计通关数发放：从第 1 章起，每通过 5 关获得 1 个，重复通关不再重复发放。
        if (firstClear && chapter >= 1)
        {
            var clearedMainLevels = clearedLevelFlags.Count(flag => flag / 100 >= 1);
            var milestones = clearedMainLevels / 5;
            if (milestones > crystalMilestones)
            {
                var gain = milestones - crystalMilestones;
                crystalMilestones = milestones;
                amplifyCrystalCount += gain;
                amplifyGainAmount = gain;
                amplifyGainShownMs = Environment.TickCount64;
            }
        }
        TrySave();
    }


    /// <summary>本关所属章节的武器掉落池；未设计的章节为空池。</summary>
    internal static Equipment[] GetChapterWeaponPool()
    {
        return chapter switch
        {
            1 => ChapterOneWeaponPool,
            2 => ChapterTwoWeaponPool,
            _ => Array.Empty<Equipment>(),
        };
    }


    /// <summary>碎片掉落：只掉「本池中已获得的武器」；第 1 章到 1-7 时三件已齐，与改动前一致。</summary>
    internal static void TryDropRandomShard()
    {
        var pool = GetChapterWeaponPool().Where(weapon => ownedEquipment.Contains(weapon)).ToArray();
        if (pool.Length == 0)
        {
            return;
        }

        var pick = pool[CoinRandom.Next(pool.Length)];
        weaponShardCounts[pick.Id] = weaponShardCounts.TryGetValue(pick.Id, out var c) ? c + 1 : 1;

        // 飘字：右上角 +1 [武器名] 碎片（复用 coinGainShownMs 的显示节奏）。
        shardDropWeapon = pick;
        shardDropShownMs = Environment.TickCount64;
        TrySave();
    }


    /// <summary>通关武器掉落：2-1 首通必掉森源长弓；其余关卡每次通关 10% 概率掉本池未获得的武器。</summary>
    internal static void TryDropWeaponOnClear(bool firstClear)
    {
        var pool = GetChapterWeaponPool();
        if (pool.Length == 0)
        {
            return;
        }

        if (chapter == 2 && levelIndex == 0 && firstClear && !ownedEquipment.Contains(AncientBow))
        {
            GrantWeaponDrop(AncientBow);
            return;
        }

        if (WeaponDropRandom.NextDouble() >= WeaponDropChance)
        {
            return;
        }

        var unowned = pool.Where(weapon => !ownedEquipment.Contains(weapon)).ToArray();
        if (unowned.Length == 0)
        {
            return;
        }

        GrantWeaponDrop(unowned[WeaponDropRandom.Next(unowned.Length)]);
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
        // 未到达过的关卡不允许通过箭头进入；副本以已通过的最高层为上限，主线按当前章节进度。
        var selectableLimit = isMineDungeon
            ? Math.Max(mineDungeonLevel, levelIndex)
            : ChapterUnlockedIndex;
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
        poisonTickAtMs = 0;
        playerBuffStartedMs.Clear();
        nextPlayerBuffStartMs = 0L;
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

                // 玩家点击指定的目标：怪物上方显示向下的箭头（新箭头素材，按原比例缩放）。
                if (monster == markedTarget)
                {
                    const float markerWidth = 64f;
                    const float markerHeight = 46f;
                    var markerBottom = MonsterCenterY - renderH / 2f + dropOffset - 16f;
                    target.DrawImage(
                        MarkedTargetArrow,
                        monster.CenterX + shakeX - markerWidth / 2f,
                        markerBottom - markerHeight,
                        markerWidth,
                        markerHeight);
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


    /// <summary>受击后的横向衰减震动（按每只怪物各自的受击时间）。</summary>
    internal static float GetMonsterShakeOffset(Monster monster, long nowMs)
    {
        var elapsed = nowMs - monster.HitShakeStartedMs;
        if (elapsed < 0 || elapsed >= HitShakeDurationMs)
        {
            return 0f;
        }

        var t = elapsed / (float)HitShakeDurationMs;
        return MathF.Sin(t * MathF.PI * 9f) * 16f * (1f - t);
    }
}
#endif
