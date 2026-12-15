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
internal static class SaveSystem
{

    /// <summary>记录通关并检查是否解锁了新皮肤；返回 true 表示有新解锁。</summary>
    internal static bool TryRecordLevelClear(int ch, int lv)
    {
        var flag = ch * 100 + lv;
        if (!clearedLevelFlags.Add(flag)) return false;

        var newlyUnlocked = false;
        foreach (var def in AvatarList)
        {
            if (def.UnlockType == 1 && def.UnlockArg == flag && unlockedAvatarIds.Add(def.Id))
            {
                newlyUnlocked = true;
            }
        }
        return newlyUnlocked;
    }

    // ========== 存档系统 ==========


    internal static SaveData CaptureSaveData()
    {
        var data = new SaveData
        {
            playerImageIndex = playerImageIndex,
            unlockedAvatarIds = new HashSet<int>(unlockedAvatarIds),
            clearedLevelFlags = new HashSet<int>(clearedLevelFlags),
            chapter = isMineDungeon ? mainChapter : chapter,
            levelIndex = isMineDungeon ? mainLevelIndex : levelIndex,
            coinCount = coinCount,
            diamondCount = diamondCount,
            crystalCount = crystalCount,
            playerUpgradeLevel = playerUpgradeLevel,
            playerAttack = playerAttack,
            playerMaxHp = playerMaxHp,
            playerHp = playerHp,
            enhanceGuideDone = enhanceGuideDone,
            levelLocked = levelLocked,
            maxUnlockedLevel = maxUnlockedLevel,
            crystalMilestones = crystalMilestones,
            fastestClearMs = new Dictionary<int, long>(fastestClearMs),
            weaponEnhanceLevels = ownedEquipment.ToDictionary(w => w.Id, w => w.EnhanceLevel),
            weaponGrades = ownedEquipment.ToDictionary(w => w.Id, w => w.Grade),
            weaponInfusionLevels = ownedEquipment.ToDictionary(w => w.Id, w => w.InfusionLevel),
            weaponInfusionPercents = ownedEquipment.ToDictionary(w => w.Id, w => w.InfusionPercent),
            equippedWeaponIds = new int?[5],
            ownedWeaponIds = new HashSet<int>(),
            slotAmplifyLevels = new int[5],
            amplifyCrystalCount = amplifyCrystalCount,
            skipChestAnimation = skipChestAnimation,
            soundVolume = soundVolume,
            sfxVolume = sfxVolume,
            weaponShardCounts = new Dictionary<int, int>(weaponShardCounts),
            mineDungeonLevel = mineDungeonLevel,
            chapterProgress = new Dictionary<int, int>(chapterProgress),
            nickname = playerNickname,
            userId = playerUserId,
            nicknameFreeChangeUsed = nicknameFreeChangeUsed,
            mails = new List<Mail>(mails),
            redeemedCodes = new HashSet<string>(redeemedCodes),
        };
        for (var i = 0; i < equippedSlots.Length; i++)
        {
            data.equippedWeaponIds[i] = equippedSlots[i]?.Id;
        }
        foreach (var w in ownedEquipment)
        {
            data.ownedWeaponIds.Add(w.Id);
        }
        for (var i = 0; i < slotAmplifyLevels.Length; i++)
        {
            data.slotAmplifyLevels[i] = slotAmplifyLevels[i];
        }
        return data;
    }


    internal static void ApplySaveData(SaveData data)
    {
        // 上下界都要校验：负数会让 PlayerImages[i] / AvatarList[i] 越界崩溃。
        playerImageIndex = Math.Clamp(data.playerImageIndex, 0, AvatarList.Length - 1);
        unlockedAvatarIds.Clear();
        foreach (var id in data.unlockedAvatarIds) unlockedAvatarIds.Add(id);
        if (unlockedAvatarIds.Count == 0) { foreach (var id in new[] { 0, 1, 2, 3 }) unlockedAvatarIds.Add(id); }
        clearedLevelFlags.Clear();
        foreach (var f in data.clearedLevelFlags) clearedLevelFlags.Add(f);
        chapter = data.chapter;
        levelIndex = data.levelIndex;
        isMineDungeon = false;
        mineDungeonLevel = data.mineDungeonLevel;
        chapterProgress.Clear();
        if (data.chapterProgress != null)
        {
            foreach (var pair in data.chapterProgress)
            {
                chapterProgress[pair.Key] = pair.Value;
            }
        }
        coinCount = data.coinCount;
        diamondCount = data.diamondCount;
        crystalCount = data.crystalCount;
        playerUpgradeLevel = data.playerUpgradeLevel;
        playerAttack = data.playerAttack == 0 ? BasePlayerAttack : data.playerAttack;
        playerMaxHp = data.playerMaxHp == 0 ? BasePlayerMaxHp : data.playerMaxHp;
        playerHp = Math.Clamp(data.playerHp, 0, playerMaxHp);
        enhanceGuideDone = data.enhanceGuideDone;
        levelLocked = data.levelLocked;
        maxUnlockedLevel = data.maxUnlockedLevel;
        // 里程碑以「已发放数」和「按通关记录应得数」取大，兼容旧存档且避免重复补发。
        crystalMilestones = Math.Max(data.crystalMilestones, clearedLevelFlags.Count(f => f / 100 >= 1) / 5);
        fastestClearMs.Clear();
        if (data.fastestClearMs != null)
        {
            foreach (var pair in data.fastestClearMs)
            {
                if (pair.Value > 0)
                {
                    fastestClearMs[pair.Key] = pair.Value;
                }
            }
        }
        // 先清所有武器的强化等级（防止旧存档的武器在 ownedEquipment 之外也带着脏等级）。
        foreach (var w in AllWeapons)
        {
            w.EnhanceLevel = 0;
            w.EnhanceCost = EnhanceBaseCost;
            w.Grade = 0;
            w.InfusionLevel = 0;
            w.InfusionPercent = 0f;
        }
        // 恢复拥有的武器
        foreach (var id in data.ownedWeaponIds)
        {
            var w = WeaponById(id);
            if (w != null && !ownedEquipment.Contains(w)) ownedEquipment.Add(w);
        }
        // 再按存档遍历 ownedEquipment 恢复各自强化等级（只遍历 ownedEquipment 最准确）。
        foreach (var w in ownedEquipment)
        {
            if (data.weaponEnhanceLevels.TryGetValue(w.Id, out var lv))
            {
                w.EnhanceLevel = lv;
                w.EnhanceCost = GetCostForLevel(lv);
            }
            if (data.weaponGrades.TryGetValue(w.Id, out var g))
            {
                w.Grade = g;
            }
            if (data.weaponInfusionLevels != null &&
                data.weaponInfusionLevels.TryGetValue(w.Id, out var infusionLevel))
            {
                w.InfusionLevel = Math.Clamp(infusionLevel, 0, w.Grade);
            }
            if (w.InfusionLevel < w.Grade &&
                data.weaponInfusionPercents != null &&
                data.weaponInfusionPercents.TryGetValue(w.Id, out var infusionPercent))
            {
                w.InfusionPercent = Math.Clamp(infusionPercent, 0f, 99.9f);
            }
        }
        // 清装备槽，避免残留旧数据。
        Array.Clear(equippedSlots);
        // 恢复装备位置
        if (data.equippedWeaponIds != null)
        {
            for (var i = 0; i < data.equippedWeaponIds.Length && i < equippedSlots.Length; i++)
            {
                var id = data.equippedWeaponIds[i];
                if (id.HasValue)
                {
                    var w = WeaponById(id.Value);
                    if (w != null && ownedEquipment.Contains(w)) equippedSlots[i] = w;
                }
            }
        }
        // 增幅
        if (data.slotAmplifyLevels != null)
        {
            for (var i = 0; i < data.slotAmplifyLevels.Length && i < slotAmplifyLevels.Length; i++)
            {
                slotAmplifyLevels[i] = data.slotAmplifyLevels[i];
            }
        }
        amplifyCrystalCount = data.amplifyCrystalCount;
        skipChestAnimation = data.skipChestAnimation;
        soundVolume = Math.Clamp(data.soundVolume, 0, 100);
        sfxVolume = Math.Clamp(data.sfxVolume, 0, 100);
        // 碎片恢复
        weaponShardCounts.Clear();
        if (data.weaponShardCounts != null)
        {
            foreach (var kv in data.weaponShardCounts)
                weaponShardCounts[kv.Key] = kv.Value;
        }
        // 昵称与账号 ID：旧存档为空时由 EnsurePlayerIdentity 补齐。
        playerNickname = data.nickname ?? "";
        playerUserId = data.userId;
        nicknameFreeChangeUsed = data.nicknameFreeChangeUsed;
        // 邮件与已用兑换码：旧存档缺字段时保持为空列表。
        mails.Clear();
        if (data.mails != null)
        {
            foreach (var mail in data.mails)
            {
                if (mail != null)
                {
                    mails.Add(mail);
                }
            }
        }
        redeemedCodes.Clear();
        if (data.redeemedCodes != null)
        {
            foreach (var code in data.redeemedCodes)
            {
                redeemedCodes.Add(code);
            }
        }
    }


    /// <summary>写存档。失败静默忽略（WASM 下或首次启动存档文件可能不可写）。</summary>
    internal static bool TrySave()
    {
        try
        {
            var data = CaptureSaveData();
            var json = System.Text.Json.JsonSerializer.Serialize(data, SaveJsonOptions);
            GameCore.Files.GameFiles.WriteAllText(SaveFilePath, json);
            return true;
        }
        catch (Exception ex)
        {
            Game.Logger.LogWarning("存档失败: " + ex.Message);
            return false;
        }
    }


    /// <summary>读存档。失败或文件不存在返回 false，调用方应走 ResetPlayer 流程。</summary>
    internal static bool TryLoad()
    {
        try
        {
            if (!GameCore.Files.GameFiles.Exists(SaveFilePath)) return false;
            var json = GameCore.Files.GameFiles.ReadAllText(SaveFilePath);
            if (string.IsNullOrWhiteSpace(json)) return false;
            var data = System.Text.Json.JsonSerializer.Deserialize<SaveData>(json, SaveJsonOptions);
            if (data == null) return false;
            // 版本不一致不再直接丢弃存档：旧档缺失的新字段由 SaveData 默认值补齐，
            // 新档多余字段应被忽略，避免升级一次版本就把玩家进度清空。
            if (data.Version != SaveDataVersion)
            {
                Game.Logger.LogWarning("存档版本不一致: " + data.Version + " -> " + SaveDataVersion + "，按兼容方式读取");
                // 兼容读取前先备份原始存档，读写出错时仍可人工恢复。
                try
                {
                    GameCore.Files.GameFiles.WriteAllText(SaveFilePath + ".bak", json);
                }
                catch (Exception backupEx)
                {
                    Game.Logger.LogWarning("存档备份失败: " + backupEx.Message);
                }
            }

            ApplySaveData(data);
            return true;
        }
        catch (Exception ex)
        {
            Game.Logger.LogWarning("读档失败: " + ex.Message);
            return false;
        }
    }
}
#endif
