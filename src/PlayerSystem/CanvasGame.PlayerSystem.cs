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
internal static class PlayerSystem
{
    internal static bool CanGradeUp(Equipment? weapon)
    {
        return weapon != null &&
               weaponShardCounts.TryGetValue(weapon.Id, out var n) &&
               n >= GetGradeUpCost(weapon.Grade);
    }

    internal static bool TryGradeUp(Equipment weapon)
    {
        if (weapon == null) return false;
        var cost = GetGradeUpCost(weapon.Grade);
        if (!weaponShardCounts.TryGetValue(weapon.Id, out var n) || n < cost) return false;
        weaponShardCounts[weapon.Id] = n - cost;
        weapon.Grade += 1;
        RecalculatePlayerStats();
        TrySave();
        return true;
    }

    internal static bool CanInfuse(Equipment? weapon)
    {
        return weapon != null &&
               weapon.Grade > 0 &&
               weapon.InfusionLevel < weapon.Grade &&
               weaponShardCounts.TryGetValue(weapon.Id, out var n) &&
               n >= InfusionCost;
    }

    /// <summary>自动注灵最小未满阶；溢出可进入下一阶，达到装备当前品阶后丢弃溢出。</summary>
    internal static bool TryInfuse(Equipment? weapon)
    {
        if (weapon == null || !CanInfuse(weapon)) return false;

        weaponShardCounts[weapon.Id] -= InfusionCost;
        // 进度条动画起点取当前显示值，连续点击时不会从旧值跳回。
        var animGrade = weapon.InfusionLevel + 1;
        var animFrom = GetInfusionDisplayPercent(animGrade, weapon.InfusionPercent);
        var animStartLevel = weapon.InfusionLevel;
        var currentTenths = Math.Clamp(
            (int)Math.Round(weapon.InfusionPercent * 10f, MidpointRounding.AwayFromZero),
            0, 999);
        var gainTenths = InfusionRandom.Next(InfusionMinGainTenths, InfusionMaxGainTenths + 1);
        var totalTenths = currentTenths + gainTenths;
        if (totalTenths >= 1000)
        {
            weapon.InfusionLevel += 1;
            weapon.InfusionPercent = weapon.InfusionLevel >= weapon.Grade
                ? 0f
                : (totalTenths - 1000) / 10f;
        }
        else
        {
            weapon.InfusionPercent = totalTenths / 10f;
        }

        // 本阶增长到新百分比；溢出到下一阶时本阶直接涨到 100%。
        infusionAnimGrade = animGrade;
        infusionAnimFrom = animFrom;
        infusionAnimTo = weapon.InfusionLevel > animStartLevel ? 100f : weapon.InfusionPercent;
        infusionAnimStartMs = Environment.TickCount64;

        RecalculatePlayerStats();
        TrySave();
        return true;
    }

    /// <summary>快速注灵：连续注灵直到当前目标阶注满 100%（或碎片不足）。返回本次注灵次数。</summary>
    internal static int TryRapidInfuse(Equipment? weapon)
    {
        if (weapon == null) return 0;
        // 目标阶注满时 InfusionLevel 会 +1，即到达停止条件。
        var startLevel = weapon.InfusionLevel;
        var animFrom = GetInfusionDisplayPercent(startLevel + 1, weapon.InfusionPercent);
        var count = 0;
        while (weapon.InfusionLevel == startLevel && CanInfuse(weapon) && count < 100)
        {
            if (!TryInfuse(weapon)) break;
            count++;
        }

        if (count > 0)
        {
            // 整段连续注灵合成一次动画：起始阶从点击时的显示值涨到最终值。
            infusionAnimGrade = startLevel + 1;
            infusionAnimFrom = animFrom;
            infusionAnimTo = weapon.InfusionLevel > startLevel ? 100f : weapon.InfusionPercent;
            infusionAnimStartMs = Environment.TickCount64;
        }
        return count;
    }


    /// <summary>读取平台账号 ID 与用户名；取不到时用本地生成的 ID 兜底，保证昵称与 ID 始终有值。</summary>
    internal static void EnsurePlayerIdentity()
    {
        if (playerUserId <= 0 || string.IsNullOrWhiteSpace(playerNickname))
        {
            if (GameTool.TryGetPlatformUser(out var platformId, out var platformName))
            {
                if (playerUserId <= 0 && platformId > 0)
                {
                    playerUserId = platformId;
                }
                if (string.IsNullOrWhiteSpace(playerNickname) && !string.IsNullOrWhiteSpace(platformName))
                {
                    playerNickname = platformName!.Trim();
                }
            }
        }

        if (playerUserId <= 0)
        {
            // 平台账号不可用时用本地 ID，保证展示稳定且不会每次启动都变。
            playerUserId = 800000000L + Environment.TickCount64 % 99999999L;
        }
        if (string.IsNullOrWhiteSpace(playerNickname))
        {
            playerNickname = "玩家" + PlayerIdSuffix;
        }
    }

    /// <summary>首次改名免费，之后每次消耗 100 钻石；昵称为空或缺少钻石时返回 false。</summary>
    internal static bool TryRenamePlayer(string? newName)
    {
        var name = (newName ?? "").Trim();
        if (name.Length == 0) return false;
        if (name.Length > NicknameMaxLength) name = name[..NicknameMaxLength];
        // 名字没变化时不扣费、也不消耗免费次数。
        if (name == PlayerNickname) return true;
        if (nicknameFreeChangeUsed)
        {
            if (diamondCount < NicknameChangeCost) return false;
            diamondCount -= NicknameChangeCost;
        }
        nicknameFreeChangeUsed = true;
        playerNickname = name;
        TrySave();
        return true;
    }


    /// <summary>死亡弹窗：重新挑战当前关 / 返回上一关 / 打开个人信息 / 打开强化面板。</summary>
    internal static void HandleDeadPressed(float x, float y)
    {
        for (var i = 0; i < DeadButtonTexts.Length; i++)
        {
            var buttonY = DeadButtonTop + i * (DeadButtonHeight + DeadButtonGap);
            if (x < DeadButtonX || x > DeadButtonX + DeadButtonWidth ||
                y < buttonY || y > buttonY + DeadButtonHeight)
            {
                continue;
            }

            if (i == 0)
            {
                // 重新挑战：满血重载当前关，怪物重新从上落下。
                LoadLevel(levelIndex);
                phase = Phase.MonsterDrop;
                dropStartedMs = Environment.TickCount64;
            }
            else if (i == 1)
            {
                ReturnToPreviousLevel();
            }
            else if (i == 2)
            {
                // 关闭个人信息后仍停留在死亡弹窗。
                OpenProfile();
            }
            else
            {
                // 关闭强化面板后仍停留在死亡弹窗。
                OpenEnhance();
            }
            return;
        }
    }


    /// <summary>进入第 1 章「初始之地」：从 1-1 开始，之后不能再回到第 0 章。</summary>
    internal static void EnterChapterOne()
    {
        chapter = 1;
        maxUnlockedLevel = 0;
        levelIndex = 0;
        pendingLevelIndex = 0;
        levelSwitchQueued = false;
        levelLocked = false;
        LoadLevel(0);
        // 1-1 开始前暂停，由魔法少女赠送简易魔法杖。
        phase = Phase.WeaponGiftGuide;
    }


    internal static void ResetPlayer()
    {
        chapter = 0;
        Array.Clear(equippedSlots);
        ownedEquipment.Clear();
        usedThisCycle.Clear();
        boltTargets.Clear();
        attackWeapon = null;
        poisonTickAtMs = 0;
        playerBuffStartedMs.Clear();
        nextPlayerBuffStartMs = 0L;
        markedTarget = null;
        markedMonsterIndex = -1;
        weaponCursor = 0;
        dragSlotIndex = -1;
        dragActive = false;
        dragFromProfile = false;
        weaponInfoSlot = -1;
        weaponInfoWeapon = null;
        backpackItemInfoKind = -1;
        backpackItemInfoWeapon = null;
        weaponPickerSlot = -1;
        damageNumbers.Clear();
        rewardKind = RewardKind.None;
        rewardCoins = 0;
        playerImageIndex = 1;
        coinCount = 0;
        diamondCount = 0;
        crystalCount = 0;
        playerUpgradeLevel = 0;
        playerNickname = "";
        playerUserId = 0;
        nicknameFreeChangeUsed = false;
        CloseNicknamePopup();
        // 邮件与兑换码记录属于账号数据，新档一并清空。
        mails.Clear();
        redeemedCodes.Clear();
        mailOpen = false;
        mailDragging = false;
        mailScrollOffset = 0f;
        CloseRedeemPopup();
        weaponShardCounts.Clear();
        // 所有武器强化等级一次性清回初始值（避免新增武器时漏加）。
        foreach (var w in AllWeapons)
        {
            w.EnhanceLevel = 0;
            w.EnhanceCost = EnhanceBaseCost;
            w.Grade = 0;
            w.InfusionLevel = 0;
            w.InfusionPercent = 0f;
        }
        enhanceGuideDone = false;
        levelLocked = false;
        maxUnlockedLevel = 0;
        pendingLevelIndex = 0;
        levelSwitchQueued = false;
        profileOpen = false;
        profileScroll = 0f;
        profileDragging = false;
        avatarPickerOpen = false;
        enhanceOpen = false;
        enhanceSelectedWeapon = null;
        infusionAnimGrade = -1;
        infusionRowFirstGrade = -1;
        infusionRowWeaponId = -1;
        infusionRowScrollStartMs = 0L;
        enhanceSelectedMultiplier = 1;
        enhanceMultiplierExpanded = false;
        amplifyOpen = false;
        amplifyCrystalCount = 0;
        amplifyGainAmount = 0;
        Array.Clear(slotAmplifyLevels);
        crystalMilestones = 0;
        fastestClearMs.Clear();
        settingsOpen = false;
        mapOpen = false;
        mapDragging = false;
        mapScrollOffset = 0f;
        Array.Clear(MapTileClickMs);
        skipChestAnimation = false;
        coinGainAmount = 0;
        playerAttack = BasePlayerAttack;
        playerMaxHp = BasePlayerMaxHp;
        playerHp = BasePlayerMaxHp;
        // 新档也要立刻拥有昵称与 ID，避免第一次存档写入空值。
        EnsurePlayerIdentity();
    }

    // ========== 皮肤解锁 ==========


    /// <summary>检查指定索引的皮肤是否已解锁。</summary>
    internal static bool IsAvatarUnlocked(int avatarIndex)
    {
        if (avatarIndex < 0 || avatarIndex >= AvatarList.Length) return false;
        return unlockedAvatarIds.Contains(AvatarList[avatarIndex].Id);
    }


    /// <summary>开新档：重置为初始状态，覆盖旧存档。</summary>
    internal static void StartNewRun()
    {
        ResetPlayer();
        TrySave();
    }


    /// <summary>开启第一关宝箱：获得并装备新手剑，属性加在主角面板上。</summary>
    internal static void AcquireNoviceSword()
    {
        if (!ownedEquipment.Contains(NoviceSword))
        {
            ownedEquipment.Add(NoviceSword);
        }

        if (!HasNoviceSword)
        {
            EquipWeaponToFirstEmptySlot(NoviceSword);
        }
    }


    internal static void AcquirePistol()
    {
        if (!ownedEquipment.Contains(Pistol))
        {
            ownedEquipment.Add(Pistol);
        }

        // 装备位排列：法杖(1) 剑(2) 手枪(3) 空 空
        // 如果法杖和剑已装备，直接装到槽位 2（0 基索引第3个）。
        // 否则尽量放到第3位（槽位索引 2）。
        if (!ownedEquipment.Contains(MagicWand))
        {
            // 还没有法杖，先不管顺序，放第一个空槽。
            EquipWeaponToFirstEmptySlot(Pistol);
        }
        else
        {
            // 法杖已有。确保槽位 0=法杖, 槽位 1=剑, 槽位 2=手枪
            EnsureSlot(0, MagicWand);
            EnsureSlot(1, NoviceSword);
            EnsureSlot(2, Pistol);
        }
        TrySave();
    }


    /// <summary>通关掉落武器：加入背包，并自动装到空槽位；没有空槽则只进背包。</summary>
    internal static void GrantWeaponDrop(Equipment weapon)
    {
        if (!ownedEquipment.Contains(weapon))
        {
            ownedEquipment.Add(weapon);
        }

        var alreadyEquipped = Array.IndexOf(equippedSlots, weapon) >= 0;
        if (!alreadyEquipped && equippedSlots.Any(slot => slot is null))
        {
            EquipWeaponToFirstEmptySlot(weapon);
        }

        TrySave();
    }


    /// <summary>将指定武器放到指定槽位；若已有其他武器在该槽，先移走它；目标武器若在其他槽则先移除原位置。</summary>
    internal static void EnsureSlot(int slot, Equipment weapon)
    {
        // 先确保 weapon 不在其他槽
        for (var i = 0; i < equippedSlots.Length; i++)
        {
            if (equippedSlots[i] == weapon && i != slot)
            {
                equippedSlots[i] = null;
            }
        }
        equippedSlots[slot] = weapon;
        var oldMaxHp = playerMaxHp;
        RecalculatePlayerStats();
        if (playerMaxHp > oldMaxHp)
        {
            playerHp += playerMaxHp - oldMaxHp;
        }
        usedThisCycle.Clear();
        weaponCursor = 0;
    }


    /// <summary>
    /// 把武器装备到指定槽位；若该武器已装备在其他槽位，则与目标槽位的武器交换位置
    /// （目标槽位为空时等同于移动）。
    /// </summary>
    internal static void EquipWeapon(Equipment weapon, int slotIndex)
    {
        var existing = Array.IndexOf(equippedSlots, weapon);
        if (existing >= 0 && existing != slotIndex)
        {
            equippedSlots[existing] = equippedSlots[slotIndex];
        }

        equippedSlots[slotIndex] = weapon;
        var oldMaxHp = playerMaxHp;
        RecalculatePlayerStats();
        playerHp = Math.Min(playerMaxHp, playerHp + Math.Max(0, playerMaxHp - oldMaxHp));
        usedThisCycle.Clear();
        weaponCursor = 0;
        TrySave();
    }


    internal static void EquipWeaponToFirstEmptySlot(Equipment weapon)
    {
        for (var i = 0; i < equippedSlots.Length; i++)
        {
            if (equippedSlots[i] is null)
            {
                EquipWeapon(weapon, i);
                return;
            }
        }
    }


    internal static void UnequipWeapon(int slotIndex)
    {
        if (equippedSlots[slotIndex] is null)
        {
            return;
        }

        equippedSlots[slotIndex] = null;
        RecalculatePlayerStats();
        usedThisCycle.Clear();
        weaponCursor = 0;
        TrySave();
    }


    internal static void SwapEquipmentSlots(int from, int to)
    {
        if (from == to)
        {
            return;
        }

        (equippedSlots[from], equippedSlots[to]) = (equippedSlots[to], equippedSlots[from]);
        // 增幅按槽位生效，交换后攻/血会变，必须重算面板数据。
        RecalculatePlayerStats();
        playerHp = Math.Min(playerHp, playerMaxHp);
        usedThisCycle.Clear();
        TrySave();
    }


    internal static void RecalculatePlayerStats()
    {
        var attack = BasePlayerAttack;
        var maxHp = BasePlayerMaxHp;
        for (var i = 0; i < equippedSlots.Length; i++)
        {
            var weapon = equippedSlots[i];
            if (weapon is null)
            {
                continue;
            }

            attack += GetEffectiveAttackBonus(weapon, i);
            maxHp += GetEffectiveMaxHpBonus(weapon, i);
        }

        // 未装备的装备按 10% 属性计入主角面板（增幅只对已装备生效）。
        foreach (var weapon in ownedEquipment)
        {
            if (Array.IndexOf(equippedSlots, weapon) >= 0)
            {
                continue;
            }

            attack += (int)Math.Round(weapon.EffectiveAttackBonus * UnequippedStatRatio);
            maxHp += (int)Math.Round(weapon.EffectiveMaxHpBonus * UnequippedStatRatio);
        }

        // 角色升级加成：每消耗 1 个突破水晶 +10% 总属性（累加，与武器/强化/增幅乘算）。
        var levelMult = LevelBonusMultiplier;
        if (levelMult != 1f)
        {
            attack = (int)Math.Round(attack * levelMult);
            maxHp = (int)Math.Round(maxHp * levelMult);
        }

        // 孤狼之戒（先机）：临时攻击加成只在本次先机效果生效期间有效。
        if (HasEffectBuff(LoneWolfRing))
        {
            attack = (int)Math.Round(attack * (1f + LoneWolfAttackRatio), MidpointRounding.AwayFromZero);
        }

        playerAttack = attack;
        playerMaxHp = maxHp;
        playerHp = Math.Min(playerHp, playerMaxHp);
    }


    /// <summary>确认赠杖：获得简易魔法杖，新手剑移到第 2 格，魔法杖放到第 1 格。</summary>
    internal static void GrantMagicWand()
    {
        if (!ownedEquipment.Contains(MagicWand))
        {
            ownedEquipment.Add(MagicWand);
        }

        var swordSlot = Array.IndexOf(equippedSlots, NoviceSword);
        if (swordSlot >= 0)
        {
            equippedSlots[swordSlot] = null;
        }

        equippedSlots[1] = NoviceSword;
        equippedSlots[0] = MagicWand;
        var oldMaxHp = playerMaxHp;
        RecalculatePlayerStats();
        playerHp = Math.Min(playerMaxHp, playerHp + Math.Max(0, playerMaxHp - oldMaxHp));
        usedThisCycle.Clear();
        weaponCursor = 0;
    }


    internal static void BeginWalking()
    {
        phase = Phase.Walking;
        walkStartedMs = Environment.TickCount64;
    }


    /// <summary>
    /// 计算从当前武器等级起，最多能强化多少级（上限 maxCount + 金币限制），
    /// 返回实际升级数和总花费。100% 基于 EnhanceLevel 纯函数，与 EnhanceCost 字段解耦。
    /// maxCount <= 0 表示 MAX：一直升到金币不够。
    /// </summary>
    internal static (int count, long cost) CalcEnhanceBatch(Equipment weapon, int maxCount)
    {
        if (maxCount <= 0) maxCount = int.MaxValue;
        int level = weapon.EnhanceLevel;
        if (level < 0 || level > 100000) return (0, 0);

        long totalCost = 0;
        int actual = 0;
        while (actual < maxCount)
        {
            long nextCost = GetCostForLevel(level + actual);
            if (nextCost <= 0 || nextCost >= long.MaxValue) break;
            if (totalCost > long.MaxValue - nextCost) break;
            if (totalCost + nextCost > coinCount) break;
            totalCost += nextCost;
            actual++;
        }
        return (actual, totalCost);
    }


    /// <summary>
    /// 批量强化：一次升 count 级，金币不够时自动停在能升的最大数量。
    /// count=0 表示 MAX：一直升到金币不够。
    /// </summary>
    internal static bool TryEnhance(int count = 1)
    {
        var target = EnhanceSelectedWeapon;
        if (target is null)
        {
            return false;
        }

        int requestedMax = count <= 0 ? int.MaxValue : count;
        var (actual, totalCost) = CalcEnhanceBatch(target, requestedMax);
        if (actual == 0 || totalCost <= 0 || totalCost > coinCount)
        {
            return false;
        }

        coinCount -= totalCost;
        target.EnhanceLevel += actual;
        // EnhanceCost 字段不再作为核心数据源，不更新。下一次计算完全由 EnhanceLevel 反推。
        target.EnhanceCost = GetCostForLevel(target.EnhanceLevel); // 仅同步为展示用
        var wasEquipped = equippedSlots.Contains(target);
        var oldMaxHp = playerMaxHp;
        RecalculatePlayerStats();
        // 回血取实际最大生命的增量（已含品阶、注灵、槽位增幅），
        // 不再用基础 MaxHpBonus，避免强化后回血比面板上限少一截。
        if (wasEquipped && playerMaxHp > oldMaxHp)
        {
            playerHp = Math.Min(playerMaxHp, playerHp + (playerMaxHp - oldMaxHp));
        }
        else
        {
            playerHp = Math.Min(playerHp, playerMaxHp);
        }
        enhanceSelectedWeapon = target;

        TrySave();

        // 引导目标达成：关闭强化面板并恢复游戏，继续前往下一关。
        if (phase == Phase.EnhanceGuide && NoviceSword.EnhanceLevel >= EnhanceGuideLevel)
        {
            enhanceGuideDone = true;
            enhanceOpen = false;
            BeginWalking();
        }
        return true;
    }


    internal static void OpenLevelUp()
    {
        profileOpen = false;
        enhanceOpen = false;
        amplifyOpen = false;
        levelUpOpen = true;
    }


    internal static void CloseLevelUp()
    {
        levelUpOpen = false;
        // 升级面板从个人信息打开，关闭后返回个人信息。
        profileOpen = true;
    }


    internal static void HandleLevelUpPressed(float x, float y)
    {
        // 关闭按钮（×）或面板外区域。
        if (IsInsideCircle(x, y, LevelUpPanelCloseCenterX, LevelUpPanelCloseCenterY, LevelUpPanelCloseHitR) ||
            x < LevelUpPanelX || x > LevelUpPanelX + LevelUpPanelWidth ||
            y < LevelUpPanelY || y > LevelUpPanelY + LevelUpPanelHeight)
        {
            CloseLevelUp();
            return;
        }

        // 确认按钮。
        if (x >= LevelUpConfirmX && x <= LevelUpConfirmX + LevelUpConfirmW &&
            y >= LevelUpConfirmY && y <= LevelUpConfirmY + LevelUpConfirmH)
        {
            TryLevelUp();
        }
    }


    internal static bool CanLevelUp() => crystalCount >= GetLevelUpCost();

    internal static void TryLevelUp()
    {
        var cost = GetLevelUpCost();
        if (crystalCount < cost) return;
        crystalCount -= cost;
        playerUpgradeLevel += 1;
        RecalculatePlayerStats();
        playerHp = Math.Min(playerHp + playerMaxHp / 10, playerMaxHp); // 升级顺便回 10% 血
        TrySave();
    }


    internal static void DrawPlayer(Canvas target, long nowMs)
    {
        var offset = GetPlayerOffset(nowMs);
        var walkBob = phase == Phase.Walking
            ? MathF.Sin(GetWalkProgress(nowMs) * MathF.PI * 6f) * 14f
            : 0f;
        target.DrawImage(PlayerImage, PlayerImageX + offset.X, PlayerImageY + offset.Y + walkBob, PlayerImageWidth, PlayerImageHeight);

        // 主角生命条
        const float barX = 455f;
        const float barY = 1242f;
        const float barWidth = 200f;
        const float barHeight = 16f;
        target.FillPaint = PaperPaint;
        target.FillRectangle(barX, barY, barWidth, barHeight);
        if (playerHp > 0)
        {
            target.FillPaint = InkPaint;
            target.FillRectangle(barX, barY, barWidth * playerHp / playerMaxHp, barHeight);
        }
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 2f;
        target.StrokeRectangle(barX, barY, barWidth, barHeight);

        DrawText(target, "生命 " + playerHp + "/" + playerMaxHp, DesignWidth / 2f, StatsTextY, 28f, Ink);
    }


    /// <summary>无装备攻击时主角撞向怪物；装备新手剑时第二段与剑一起撞向怪物，回收时一起返回。</summary>
    internal static PointF GetPlayerOffset(long nowMs)
    {
        if (phase != Phase.Attacking || attackTarget is null)
        {
            return default;
        }

        if (attackWeapon is null)
        {
            var progress = Math.Clamp((nowMs - attackStartedMs) / (float)AttackDurationMs, 0f, 1f);
            var strength = MathF.Sin(MathF.PI * progress);
            return new PointF(
                (attackTarget.CenterX - PlayerCenterX) * strength,
                (MonsterCenterY - PlayerCenterY) * strength);
        }

        if (attackWeapon.Range != EquipRange.Melee)
        {
            // 远程装备（法杖/手枪/牙刃/长弓/效果装备）主角原地施放，不做冲锋位移。
            return default;
        }

        var swordProgress = GetAttackProgress(nowMs);
        float swordStrength;
        if (swordProgress < SwordFirstEndProgress)
        {
            swordStrength = 0f;
        }
        else if (swordProgress < SwordImpactProgress)
        {
            swordStrength = SmoothStep(
                (swordProgress - SwordFirstEndProgress) / (SwordImpactProgress - SwordFirstEndProgress));
        }
        else
        {
            swordStrength = 1f - SmoothStep(Math.Clamp(
                (swordProgress - SwordImpactProgress) / (SwordReturnEndProgress - SwordImpactProgress),
                0f,
                1f));
        }

        return new PointF(
            (attackTarget.CenterX - PlayerCenterX) * swordStrength,
            (MonsterCenterY - PlayerCenterY) * swordStrength);
    }
}
#endif
