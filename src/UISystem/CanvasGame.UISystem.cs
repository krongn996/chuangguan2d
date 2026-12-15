#if CLIENT
using GameUI.Control;
using GameUI.Control.Primitive;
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
internal static class UISystem
{

    /// <summary>
    /// 开始发放宝箱奖励：设置奖励类型与附带金币；
    /// 开启「跳过宝箱动画」时直接进入物品飞入动画，跳过宝箱与奖励弹窗。
    /// </summary>
    internal static void BeginChestReward(RewardKind kind, long coins, bool allowSkip, long nowMs)
    {
        rewardKind = kind;
        rewardCoins = coins;
        if (allowSkip && skipChestAnimation)
        {
            phase = Phase.ItemFly;
            itemFlyStartedMs = nowMs;
            return;
        }

        phase = Phase.ChestDrop;
        chestDropStartedMs = nowMs;
    }


    internal static void StartChestOpening()
    {
        phase = Phase.ChestOpening;
        chestOpeningStartedMs = Environment.TickCount64;
    }


    internal static void StartItemFly()
    {
        phase = Phase.ItemFly;
        itemFlyStartedMs = Environment.TickCount64;
    }


    internal static void OnPointerPressed(object? sender, PointerEventArgs e)
    {
        if (sender is not Canvas target)
        {
            return;
        }

        if (!TryGetDesignPoint(target, e, out var x, out var y))
        {
            return;
        }

        // 开局引导：点击任意处关闭引导并开始战斗。
        if (phase == Phase.IntroGuide)
        {
            phase = Phase.Idle;
            nextAttackMs = Environment.TickCount64 + AutoAttackDelayMs;
            return;
        }

        // 1-1 赠杖引导：点击任意处确认领取魔法杖并开始战斗。
        if (phase == Phase.WeaponGiftGuide)
        {
            GrantMagicWand();
            phase = Phase.MonsterDrop;
            dropStartedMs = Environment.TickCount64;
            return;
        }

        // 道具详情、武器详情与更换装备弹窗优先拦截点击。
        if (nicknamePopupOpen)
        {
            HandleNicknamePopupPressed(x, y);
            return;
        }

        if (backpackItemInfoKind >= 0)
        {
            HandleBackpackItemInfoPressed(x, y);
            return;
        }

        // 兑换码弹窗盖在设置面板之上；邮件面板是独立面板。
        if (redeemPopupOpen)
        {
            HandleRedeemPopupPressed(x, y);
            return;
        }

        if (mailOpen)
        {
            HandleMailPressed(target, e, x, y);
            return;
        }

        if (weaponInfoSlot >= 0 || weaponInfoWeapon is not null)
        {
            HandleWeaponInfoPressed(x, y);
            return;
        }

        if (weaponPickerSlot >= 0)
        {
            HandleWeaponPickerPressed(x, y);
            return;
        }

        // 个人信息面板打开时：点击空白处关闭，在背包区域拖动可下滑查看后续格子。
        if (profileOpen)
        {
            HandleProfilePressed(target, e, x, y);
            return;
        }

        if (levelUpOpen)
        {
            HandleLevelUpPressed(x, y);
            return;
        }

        if (amplifyOpen)
        {
            HandleAmplifyPressed(x, y);
            return;
        }

        if (enhanceOpen)
        {
            HandleEnhancePressed(x, y, target, e);
            return;
        }

        if (settingsOpen)
        {
            HandleSettingsPressed(x, y);
            return;
        }

        if (mapOpen)
        {
            HandleMapPressed(target, e, x, y);
            return;
        }

        // 锁与选关箭头：死亡/通关/奖励弹窗期间不响应，避免点击弹窗被立绘或按钮拦截。
        if (phase != Phase.Dead && phase != Phase.TutorialClear && phase != Phase.ItemReveal)
        {
            if (IsInsideCircle(x, y, LevelLockCenterX, LevelLockCenterY, LevelButtonHitRadius))
            {
                levelLocked = !levelLocked;
                return;
            }

            if (IsInsideCircle(x, y, LevelArrowLeftCenterX, LevelArrowCenterY, LevelButtonHitRadius))
            {
                TrySwitchLevel(-1);
                return;
            }

            if (IsInsideCircle(x, y, LevelArrowRightCenterX, LevelArrowCenterY, LevelButtonHitRadius))
            {
                TrySwitchLevel(1);
                return;
            }

            // 第 1 章起主界面右侧功能栏的设置图标。
            if (chapter >= 1 && !IsGuideFilterActive() &&
                IsInsideCircle(x, y, SettingsIconCenterX, SettingsIconCenterY, SideIconHitRadius))
            {
                OpenSettings();
                return;
            }

            // 点击怪物图标指定单体攻击目标；再点已标记的怪物则取消标记。
            if (!IsGuideFilterActive())
            {
                var monsterIndex = HitTestMonster(x, y);
                if (monsterIndex >= 0)
                {
                    if (markedMonsterIndex == monsterIndex && markedTarget == monsters[monsterIndex])
                    {
                        markedTarget = null;
                        markedMonsterIndex = -1;
                    }
                    else
                    {
                        markedTarget = monsters[monsterIndex];
                        markedMonsterIndex = monsterIndex;
                    }
                    return;
                }
            }

            // 黑色引导滤镜显示时禁止打开个人信息，避免遮挡引导。
            // 第 0 章（教程）也禁止打开个人信息，进入 1-1 后才开放。
            if (!IsGuideFilterActive() && chapter >= 1 && IsInsidePlayerPortrait(x, y))
            {
                OpenProfile();
                return;
            }

            if (IsInsideBottomButton(x, y, 0))
            {
                OpenEnhance();
                return;
            }

            if (IsInsideBottomButton(x, y, 1))
            {
                if (!IsButtonLocked(1))
                {
                    // 家园界面暂未实现，只弹提示。后续可接 OpenHome。
                }
                return;
            }

            if (IsInsideBottomButton(x, y, 2))
            {
                if (!IsButtonLocked(2))
                {
                    OpenMap();
                }
                return;
            }

            // 主界面装备栏：技能释放时也可以点击查看武器信息（仅不绘制飞行中的武器图）。
            var weaponSlot = IsGuideFilterActive() ? -1 : HitTestMainWeaponSlot(x, y);
            if (weaponSlot >= 0)
            {
                BeginWeaponInteraction(target, e, x, y, weaponSlot, false);
                return;
            }
        }

        switch (phase)
        {
            case Phase.ChestReady when e.HasPosition:
                StartChestOpening();
                break;
            case Phase.ItemReveal when e.HasPosition:
                StartItemFly();
                break;
            case Phase.Dead when e.HasPosition:
                HandleDeadPressed(x, y);
                break;
            case Phase.TutorialClear when e.HasPosition:
                EnterChapterOne();
                break;
        }
    }


    /// <summary>背包拖动滚动：按下时记录起点，移动时按设计坐标纵向位移滚动。</summary>
    internal static void OnPointerMoved(object? sender, PointerCapturedMoveEventArgs e)
    {
        if (sender is not Canvas target || !TryGetDesignPoint(target, e, out var x, out var y))
        {
            return;
        }

        if (dragSlotIndex >= 0)
        {
            dragX = x;
            dragY = y;
            if (!dragActive)
            {
                var dx = x - dragStartX;
                var dy = y - dragStartY;
                dragActive = dx * dx + dy * dy >= WeaponDragThreshold * WeaponDragThreshold;
            }
            return;
        }

        // 地图面板长条滚动（向上拖 = 看下面内容 = scrollOffset 更负）。
        if (mapOpen && mapDragging)
        {
            mapScrollOffset = ClampMapScroll(mapScrollOffset + (y - mapDragLastY));
            mapDragLastY = y;
            return;
        }

        // 强化面板背包拖动（向上拖 = 看后面的武器）。
        if (enhanceOpen && enhanceDragging)
        {
            enhanceBackpackScrollOffset = ClampEnhanceScroll(
                enhanceBackpackScrollOffset + (y - enhanceDragLastY));
            enhanceDragLastY = y;
            return;
        }

        // 邮件列表拖动滚动（向上拖 = 看后面的邮件）。
        if (mailOpen && mailDragging)
        {
            mailScrollOffset = ClampMailScroll(mailScrollOffset + (y - mailDragLastY));
            mailDragLastY = y;
            return;
        }

        if (!profileOpen || !profileDragging)
        {
            return;
        }

        profileScroll = Math.Clamp(profileScroll - (y - profileDragLastY), 0f, MaxProfileScroll);
        profileDragLastX = x;
        profileDragLastY = y;
    }


    internal static void OnPointerReleased(object? sender, PointerEventArgs e)
    {
        if (sender is not Canvas target)
        {
            return;
        }

        if (dragSlotIndex >= 0)
        {
            if (TryGetDesignPoint(target, e, out var x, out var y))
            {
                HandleWeaponDrop(x, y);
            }

            dragSlotIndex = -1;
            dragActive = false;
            target.ReleasePointer(e.PointerButtons);
            return;
        }

        // 地图面板拖动释放：位移 > 阈值算滑动，否则算点击地块。
        if (mapOpen && mapDragging)
        {
            mapDragging = false;
            target.ReleasePointer(e.PointerButtons);
            if (TryGetDesignPoint(target, e, out var x, out var y))
            {
                float dy = Math.Abs(y - mapDragStartY);
                if (dy <= MapDragThreshold)
                {
                    HandleMapTap(x, y);
                }
            }
            return;
        }

        // 邮件列表拖动释放。
        if (mailOpen && mailDragging)
        {
            mailDragging = false;
            target.ReleasePointer(e.PointerButtons);
            return;
        }

        // 强化面板背包拖动释放：位移很小当作"点击"切换武器。
        if (enhanceDragging)
        {
            target.ReleasePointer(e.PointerButtons);
            float dy = Math.Abs(enhanceDragLastY - enhanceDragStartY);
            const float Tol = 8f;
            if (dy <= Tol)
            {
                var enhanceWeapons = GetEnhanceWeaponList();
                for (var i = 0; i < enhanceWeapons.Count; i++)
                {
                    GetEnhanceGridSlot(i, out var sx, out var sy);
                    if (enhanceDragStartX >= sx && enhanceDragStartX <= sx + EnhanceSlotSize &&
                        enhanceDragStartY >= sy && enhanceDragStartY <= sy + EnhanceSlotSize)
                    {
                        HandleEnhanceWeaponTap(enhanceWeapons[i]);
                        break;
                    }
                }
            }
            enhanceDragging = false;
            return;
        }

        if (!profileDragging)
        {
            return;
        }

        var wasTap = Math.Abs(profileDragStartX - profileDragLastX) <= 8f &&
                     Math.Abs(profileDragStartY - profileDragLastY) <= 8f;
        profileDragging = false;
        target.ReleasePointer(e.PointerButtons);
        if (wasTap)
        {
            HandleProfileBackpackTap(profileDragStartX, profileDragStartY);
        }
    }


    internal static void HandleProfilePressed(Canvas target, PointerEventArgs e, float x, float y)
    {
        // 形象选择弹窗优先拦截：选完或点空白关闭，不影响下层面板。
        if (avatarPickerOpen)
        {
            HandleAvatarPickerPressed(x, y);
            return;
        }

        // 关闭按钮或面板外的空白处关闭面板。
        if (IsPanelClosePressed(
                x, y,
                ProfileCloseCenterX, ProfileCloseCenterY, ProfileCloseHitRadius,
                ProfilePanelX, ProfilePanelY, ProfilePanelWidth, ProfilePanelHeight))
        {
            CloseProfile();
            return;
        }

        // 点击角色立绘：弹出形象选择窗，而不是直接切换。
        if (x >= ProfilePortraitX && x <= ProfilePortraitX + ProfilePortraitWidth &&
            y >= ProfilePortraitY && y <= ProfilePortraitY + ProfilePortraitHeight)
        {
            avatarPickerOpen = true;
            return;
        }

        // 点击昵称：打开改名弹窗（首次免费，之后消耗钻石）。
        if (Math.Abs(x - (ProfileInfoX + ProfileInfoWidth / 2f)) <= ProfileNicknameHitWidth / 2f &&
            Math.Abs(y - ProfileNicknameCenterY) <= ProfileNicknameHitHeight / 2f)
        {
            OpenNicknamePopup();
            return;
        }

        // 个人信息里的武器栏：同样支持拖动交换、点击查看与空槽选择。
        var weaponSlot = HitTestProfileWeaponSlot(x, y);
        if (weaponSlot >= 0)
        {
            BeginWeaponInteraction(target, e, x, y, weaponSlot, true);
            return;
        }

        // 功能按钮栏：点击「增幅」打开增幅面板，不要触发背包拖动。
        if (HitTestAmplifyFunctionButton(x, y))
        {
            OpenAmplify();
            return;
        }

        if (HitTestLevelUpFunctionButton(x, y))
        {
            OpenLevelUp();
            return;
        }

        // 在背包区域内按住，开始拖动滚动。
        if (x >= ProfileBackpackX && x <= ProfileBackpackX + ProfileBackpackWidth &&
            y >= ProfileBackpackY && y <= ProfileBackpackY + ProfileBackpackHeight)
        {
            profileDragging = true;
            profileDragStartX = x;
            profileDragStartY = y;
            profileDragLastX = x;
            profileDragLastY = y;
            target.CapturePointer(e.PointerButtons);
        }
    }


    /// <summary>个人信息背包点击：根据滚动后的实际格子位置打开水晶或碎片详情。</summary>
    internal static void HandleProfileBackpackTap(float x, float y)
    {
        if (x < ProfileBackpackX || x > ProfileBackpackX + ProfileBackpackWidth ||
            y < ProfileBackpackY || y > ProfileBackpackY + ProfileBackpackHeight)
        {
            return;
        }

        var items = GetBackpackItems();
        GetBackpackGridOrigin(out var gridX, out var gridY);
        var step = BackpackSlotSize + BackpackSlotGap;
        for (var i = 0; i < items.Count; i++)
        {
            var slotX = gridX + (i % BackpackColumns) * step;
            var slotY = gridY + (i / BackpackColumns) * step - profileScroll;
            if (x < slotX || x > slotX + BackpackSlotSize ||
                y < slotY || y > slotY + BackpackSlotSize)
            {
                continue;
            }

            backpackItemInfoKind = items[i].Kind;
            backpackItemInfoWeapon = items[i].Weapon;
            return;
        }
    }


    /// <summary>按下装备槽：有武器时准备拖动，空槽时直接打开选择装备弹窗。</summary>
    internal static void BeginWeaponInteraction(Canvas target, PointerEventArgs e, float x, float y, int slotIndex, bool fromProfile)
    {
        if (equippedSlots[slotIndex] is null)
        {
            OpenWeaponPicker(slotIndex);
            return;
        }

        dragSlotIndex = slotIndex;
        dragFromProfile = fromProfile;
        dragActive = false;
        dragStartX = x;
        dragStartY = y;
        dragX = x;
        dragY = y;
        target.CapturePointer(e.PointerButtons);
    }


    /// <summary>松手：拖到其他槽位则交换，原地松手视为点击并打开武器详情。</summary>
    internal static void HandleWeaponDrop(float x, float y)
    {
        var targetSlot = dragFromProfile ? HitTestProfileWeaponSlot(x, y) : HitTestMainWeaponSlot(x, y);
        if (dragActive && targetSlot >= 0 && targetSlot != dragSlotIndex)
        {
            SwapEquipmentSlots(dragSlotIndex, targetSlot);
            return;
        }

        if (!dragActive && equippedSlots[dragSlotIndex] != null)
        {
            weaponInfoSlot = dragSlotIndex;
        }
    }


    internal static int HitTestMainWeaponSlot(float x, float y)
    {
        for (var i = 0; i < EquipmentSlots.Length; i++)
        {
            if (IsInsideCircle(x, y, EquipmentSlots[i].X, EquipmentSlots[i].Y, EquipmentRadius + 12f))
            {
                return i;
            }
        }

        return -1;
    }


    internal static int HitTestProfileWeaponSlot(float x, float y)
    {
        for (var i = 0; i < ProfileWeaponCentersX.Length; i++)
        {
            if (IsInsideCircle(x, y, ProfileWeaponCentersX[i], ProfileWeaponCenterY, ProfileWeaponRadius + 12f))
            {
                return i;
            }
        }

        return -1;
    }


    /// <summary>
    /// 可更换的武器：已拥有的全部武器（含已装备在其他槽位的，选中后与该槽位交换），
    /// 排除当前正在更换的槽位自身。
    /// </summary>
    internal static List<Equipment> GetAvailableWeapons()
    {
        var current = weaponPickerSlot >= 0 && weaponPickerSlot < equippedSlots.Length
            ? equippedSlots[weaponPickerSlot]
            : null;
        return ownedEquipment.Where(weapon => weapon != current).ToList();
    }


    internal static void OpenWeaponPicker(int slotIndex)
    {
        weaponInfoSlot = -1;
        weaponInfoWeapon = null;
        weaponPickerSlot = slotIndex;
        weaponPickerScrollRow = 0;
    }


    /// <summary>背包道具详情：关闭按钮或点击弹窗外关闭，保留下层个人信息面板。</summary>
    internal static void HandleBackpackItemInfoPressed(float x, float y)
    {
        if (IsPanelClosePressed(
                x, y,
                BackpackItemInfoCloseCenterX, BackpackItemInfoCloseCenterY, ProfileCloseHitRadius,
                BackpackItemInfoX, BackpackItemInfoY, BackpackItemInfoWidth, BackpackItemInfoHeight))
        {
            backpackItemInfoKind = -1;
            backpackItemInfoWeapon = null;
        }
    }


    /// <summary>武器详情弹窗：装备槽来源可更换/卸下，强化背包来源仅查看。</summary>
    internal static void HandleWeaponInfoPressed(float x, float y)
    {
        if (IsPanelClosePressed(
                x, y,
                WeaponInfoCloseCenterX, WeaponInfoCloseCenterY, ProfileCloseHitRadius,
                WeaponInfoX, WeaponInfoY, WeaponInfoWidth, WeaponInfoHeight))
        {
            weaponInfoSlot = -1;
            weaponInfoWeapon = null;
            return;
        }

        if (weaponInfoSlot < 0)
        {
            return;
        }

        if (x >= WeaponInfoX + 60f && x <= WeaponInfoX + 60f + WeaponInfoButtonWidth &&
            y >= WeaponInfoButtonY && y <= WeaponInfoButtonY + WeaponInfoButtonHeight)
        {
            OpenWeaponPicker(weaponInfoSlot);
            return;
        }

        if (x >= WeaponInfoX + WeaponInfoWidth - 60f - WeaponInfoButtonWidth &&
            x <= WeaponInfoX + WeaponInfoWidth - 60f &&
            y >= WeaponInfoButtonY && y <= WeaponInfoButtonY + WeaponInfoButtonHeight)
        {
            UnequipWeapon(weaponInfoSlot);
            weaponInfoSlot = -1;
        }
    }


    /// <summary>限制翻页位置，并返回当前页实际显示的行数。</summary>
    internal static int GetWeaponPickerVisibleCount(int totalCount)
    {
        if (totalCount <= 0)
        {
            weaponPickerScrollRow = 0;
            return 0;
        }

        var maxScrollRow = (totalCount - 1) / WeaponPickerMaxRows * WeaponPickerMaxRows;
        weaponPickerScrollRow = Math.Clamp(weaponPickerScrollRow, 0, maxScrollRow);
        return Math.Min(WeaponPickerMaxRows, totalCount - weaponPickerScrollRow);
    }


    /// <summary>更换装备弹窗：点击某一行武器即装备到目标槽位。</summary>
    internal static void HandleWeaponPickerPressed(float x, float y)
    {
        if (IsPanelClosePressed(
                x, y,
                WeaponPickerX + WeaponPickerWidth - 46f, WeaponPickerY + 46f, ProfileCloseHitRadius,
                WeaponPickerX, WeaponPickerY, WeaponPickerWidth, WeaponPickerHeight))
        {
            weaponPickerSlot = -1;
            return;
        }

        var available = GetAvailableWeapons();
        var count = GetWeaponPickerVisibleCount(available.Count);
        if (available.Count > WeaponPickerMaxRows &&
            y >= WeaponPickerPageButtonY && y <= WeaponPickerPageButtonY + WeaponPickerPageButtonHeight)
        {
            if (x >= WeaponPickerPreviousButtonX && x <= WeaponPickerPreviousButtonX + WeaponPickerPageButtonWidth)
            {
                weaponPickerScrollRow = Math.Max(0, weaponPickerScrollRow - WeaponPickerMaxRows);
                return;
            }

            if (x >= WeaponPickerNextButtonX && x <= WeaponPickerNextButtonX + WeaponPickerPageButtonWidth)
            {
                var maxScrollRow = (available.Count - 1) / WeaponPickerMaxRows * WeaponPickerMaxRows;
                weaponPickerScrollRow = Math.Min(maxScrollRow, weaponPickerScrollRow + WeaponPickerMaxRows);
                return;
            }
        }

        var rowsTop = WeaponPickerY + 150f;
        for (var i = 0; i < count; i++)
        {
            var rowY = rowsTop + i * WeaponPickerRowHeight;
            if (y < rowY || y > rowY + WeaponPickerRowHeight - 16f)
            {
                continue;
            }

            EquipWeapon(available[weaponPickerScrollRow + i], weaponPickerSlot);
            weaponPickerSlot = -1;
            return;
        }
    }


    internal static void OpenProfile()
    {
        enhanceOpen = false;
        settingsOpen = false;
        CloseRedeemPopup();
        profileOpen = true;
        profileScroll = 0f;
        profileDragging = false;
    }

    // 改名输入框：GameUI Input 浮层，关闭弹窗时销毁，避免控件与事件残留。
    internal static Input? nicknameInput;

    /// <summary>
    /// 每帧兜底截断输入框文本：引擎在 OnInputTextChanged 回调内会忽略对 Text 的回写，
    /// 因此在帧循环里延后一帧强制截断，避免昵称/兑换码超长显示。
    /// </summary>
    internal static void ClampTextInputs()
    {
        if (nicknamePopupOpen && nicknameInput != null)
        {
            var text = nicknameInput.Text ?? "";
            if (text.Length > NicknameMaxLength)
            {
                nicknameInput.Text = text[..NicknameMaxLength];
            }
        }

        if (redeemPopupOpen && redeemInput != null)
        {
            var text = redeemInput.Text ?? "";
            if (text.Length > RedeemCodeMaxLength)
            {
                redeemInput.Text = text[..RedeemCodeMaxLength];
            }
        }
    }

    /// <summary>打开改名弹窗，并按输入框区域创建 Input 浮层。</summary>
    internal static void OpenNicknamePopup()
    {
        nicknamePopupOpen = true;
        nicknameInput?.Destroy();
        nicknameInput = null;
        try
        {
            var input = new Input()
                .Text(PlayerNickname)
                .FontSize(34)
                .TextColor(Ink)
                // 原生输入框没有内边距，收窄控件宽度让文字与边框留出间距。
                .Size(NicknameInputWidth - 48f, NicknameInputHeight)
                .ZIndex(2)
                .Center()
                .RelativeOffset(0f, NicknameInputY + NicknameInputHeight / 2f - DesignHeight / 2f);
            // 输入时即时截断到 8 个字，保证输入框显示与最终生效长度一致。
            input.OnInputTextChanged += (_, _) =>
            {
                var text = input.Text ?? "";
                if (text.Length > NicknameMaxLength)
                {
                    input.Text = text[..NicknameMaxLength];
                }
            };
            input.AddToRoot();
            nicknameInput = input;
        }
        catch (Exception ex)
        {
            Game.Logger.LogWarning("创建昵称输入框失败: " + ex.Message);
        }
    }

    internal static void CloseNicknamePopup()
    {
        nicknamePopupOpen = false;
        nicknameInput?.Destroy();
        nicknameInput = null;
    }

    /// <summary>改名弹窗点击：输入框区域交给 Input 控件，画布只处理确定/取消与关闭。</summary>
    internal static void HandleNicknamePopupPressed(float x, float y)
    {
        if (x >= NicknameInputX && x <= NicknameInputX + NicknameInputWidth &&
            y >= NicknameInputY && y <= NicknameInputY + NicknameInputHeight)
        {
            return;
        }

        var cancelX = NicknamePopupX + 90f;
        var confirmX = NicknamePopupX + NicknamePopupWidth - 90f - NicknameButtonWidth;
        if (y >= NicknameButtonY && y <= NicknameButtonY + NicknameButtonHeight)
        {
            if (x >= cancelX && x <= cancelX + NicknameButtonWidth)
            {
                CloseNicknamePopup();
                return;
            }
            if (x >= confirmX && x <= confirmX + NicknameButtonWidth)
            {
                // 成功才关闭；钻石不足时保持弹窗，方便玩家看到红色消耗提示。
                if (TryRenamePlayer(nicknameInput?.Text))
                {
                    CloseNicknamePopup();
                }
                return;
            }
        }

        if (x < NicknamePopupX || x > NicknamePopupX + NicknamePopupWidth ||
            y < NicknamePopupY || y > NicknamePopupY + NicknamePopupHeight)
        {
            CloseNicknamePopup();
        }
    }

    /// <summary>改名弹窗：首次免费，之后每次消耗 100 钻石；输入框由 GameUI Input 浮层覆盖。</summary>
    internal static void DrawNicknamePopup(Canvas target)
    {
        target.FillPaint = DialogMaskPaint;
        target.FillRectangle(0f, 0f, DesignWidth, DesignHeight);

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(NicknamePopupX, NicknamePopupY, NicknamePopupWidth, NicknamePopupHeight, 28f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 6f;
        target.StrokeRoundedRectangle(NicknamePopupX, NicknamePopupY, NicknamePopupWidth, NicknamePopupHeight, 28f);

        var centerX = NicknamePopupX + NicknamePopupWidth / 2f;
        DrawInkCenteredText(target, "修改昵称", centerX, NicknamePopupY + 62f, 40f, Ink);

        // 输入框底框（Input 浮层压在其上）。
        target.StrokePaint = MutedPaint;
        target.StrokeWidth = 4f;
        target.StrokeRoundedRectangle(NicknameInputX, NicknameInputY, NicknameInputWidth, NicknameInputHeight, 12f);

        var isFree = !nicknameFreeChangeUsed;
        var enough = isFree || diamondCount >= NicknameChangeCost;
        DrawInkCenteredText(
            target,
            isFree ? "首次改名免费" : $"消耗 {NicknameChangeCost} 钻石（持有 {diamondCount}）",
            centerX,
            NicknamePopupY + 245f,
            28f,
            enough ? Muted : Color.FromArgb(255, 200, 80, 80));

        DrawNicknamePopupButton(target, NicknamePopupX + 90f, "取消", true);
        DrawNicknamePopupButton(
            target,
            NicknamePopupX + NicknamePopupWidth - 90f - NicknameButtonWidth,
            "确定",
            enough);

        DrawInkCenteredText(target, $"昵称最多 {NicknameMaxLength} 个字", centerX,
            NicknamePopupY + NicknamePopupHeight - 34f, 24f, Muted);
    }

    internal static void DrawNicknamePopupButton(Canvas target, float x, string text, bool enabled)
    {
        target.FillPaint = enabled ? InkPaint : DisabledFlatPaint;
        target.FillRoundedRectangle(x, NicknameButtonY, NicknameButtonWidth, NicknameButtonHeight, 16f);
        DrawInkCenteredText(target, text, x + NicknameButtonWidth / 2f, NicknameButtonY + NicknameButtonHeight / 2f,
            34f, PaperPaint.Color);
    }


    internal static void OpenEnhance()
    {
        profileOpen = false;
        profileDragging = false;
        settingsOpen = false;
        CloseRedeemPopup();
        enhanceOpen = true;
        enhanceTab = 0; // 默认打开强化 Tab（0 = 强化）
        enhanceDragging = false;
        enhanceMultiplierExpanded = false;
        if (!CanShowBatchButtons) enhanceSelectedMultiplier = 1;
        enhanceBackpackScrollOffset = ClampEnhanceScroll(enhanceBackpackScrollOffset);
    }


    /// <summary>打开设置面板：包含「跳过宝箱动画」开关。</summary>
    internal static void OpenSettings()
    {
        profileOpen = false;
        profileDragging = false;
        enhanceOpen = false;
        settingsOpen = true;
    }


    /// <summary>设置面板：点击空白处或关闭按钮关闭，点击开关行切换勾选。</summary>
    internal static void HandleSettingsPressed(float x, float y)
    {
        if (IsPanelClosePressed(
                x, y,
                SettingsCloseCenterX, SettingsCloseCenterY, ProfileCloseHitRadius,
                SettingsPanelX, SettingsPanelY, SettingsPanelWidth, SettingsPanelHeight))
        {
            settingsOpen = false;
            TrySave();
            return;
        }

        // 底部功能按钮：邮件 / 兑换码。
        if (y >= SettingsButtonY && y <= SettingsButtonY + SettingsButtonHeight)
        {
            if (x >= SettingsMailButtonX && x <= SettingsMailButtonX + SettingsButtonWidth)
            {
                OpenMail();
                return;
            }

            if (x >= SettingsRedeemButtonX && x <= SettingsRedeemButtonX + SettingsButtonWidth)
            {
                OpenRedeemPopup();
                return;
            }
        }

        // 整行都可以切换，避免只能点中小方框。
        if (x >= SettingsCheckboxX - 24f && x <= SettingsPanelX + SettingsPanelWidth - 60f &&
            y >= SettingsCheckboxY - 26f && y <= SettingsCheckboxY + SettingsCheckboxSize + 26f)
        {
            skipChestAnimation = !skipChestAnimation;
            TrySave();
            return;
        }

        // 音量滑块：点击/拖拽定位（与绘制共用同一区间，右侧留出百分比文字的位置）。
        var sLeft = SettingsPanelX + 90f;
        var sRight = SettingsPanelX + SettingsPanelWidth - 140f;
        var slider1Y = SettingsCheckboxY + 190f;
        var slider2Y = SettingsCheckboxY + 310f;
        var sliderHitH = 60f;

        if (y >= slider1Y - sliderHitH / 2f && y <= slider1Y + sliderHitH / 2f && x >= sLeft - 20f && x <= sRight + 20f)
        {
            soundVolume = Math.Clamp((int)Math.Round((x - sLeft) / (sRight - sLeft) * 100f), 0, 100);
            TrySave();
            return;
        }
        if (y >= slider2Y - sliderHitH / 2f && y <= slider2Y + sliderHitH / 2f && x >= sLeft - 20f && x <= sRight + 20f)
        {
            sfxVolume = Math.Clamp((int)Math.Round((x - sLeft) / (sRight - sLeft) * 100f), 0, 100);
            TrySave();
            return;
        }
    }


    /// <summary>强化背包点击：切换选中武器；再次点击当前选中项时打开只读装备详情。</summary>
    internal static void HandleEnhanceWeaponTap(Equipment weapon)
    {
        if (EnhanceSelectedWeapon == weapon)
        {
            weaponInfoSlot = -1;
            weaponInfoWeapon = weapon;
            return;
        }

        enhanceSelectedWeapon = weapon;
    }


    /// <summary>
    /// 强化面板背包的武器顺序：已装备的武器按装备栏顺序排在最前，其余保持拥有顺序。
    /// 绘制与点击判定必须共用此顺序。
    /// </summary>
    internal static List<Equipment> GetEnhanceWeaponList()
    {
        var list = new List<Equipment>();
        foreach (var weapon in equippedSlots)
        {
            if (weapon != null && ownedEquipment.Contains(weapon) && !list.Contains(weapon))
            {
                list.Add(weapon);
            }
        }
        foreach (var weapon in ownedEquipment)
        {
            if (!list.Contains(weapon))
            {
                list.Add(weapon);
            }
        }
        return list;
    }


    /// <summary>强化面板：点击空白处关闭，点背包区域进入拖动/点击二选一。</summary>
    internal static void HandleEnhancePressed(float x, float y, Canvas target, PointerEventArgs e)
    {
        // Tab 切换（强化引导期间固定强化 Tab，不允许切）。
        if (phase != Phase.EnhanceGuide)
        {
            // 纵向上下各放宽一档，横向按最近 Tab 归属，点起来更省事。
            if (Math.Abs(y - EnhanceTabY) <= EnhanceTabHitHalfHeight)
            {
                var nearestTab = -1;
                var nearestDistance = float.MaxValue;
                for (var tab = 0; tab < 3; tab++)
                {
                    var distance = Math.Abs(x - EnhanceTabCenterX(tab));
                    if (distance < nearestDistance)
                    {
                        nearestDistance = distance;
                        nearestTab = tab;
                    }
                }
                if (nearestTab >= 0 && nearestDistance <= EnhanceTabHitHalfWidth)
                {
                    enhanceTab = nearestTab;
                    enhanceMultiplierExpanded = false;
                    return;
                }
            }
        }
        else
        {
            enhanceTab = 0;
        }

        // 背包区域：CapturePointer 进入拖动起点，小位移算"点击"。
        if (x >= EnhanceBackpackX && x <= EnhanceBackpackX + EnhanceBackpackWidth &&
            y >= EnhanceBackpackY && y <= EnhanceBackpackY + EnhanceBackpackHeight)
        {
            enhanceDragging = true;
            enhanceDragStartX = x;
            enhanceDragStartY = y;
            enhanceDragLastY = y;
            target.CapturePointer(e.PointerButtons);
            return;
        }

        if (IsPanelClosePressed(
                x, y,
                ProfileCloseCenterX, ProfileCloseCenterY, ProfileCloseHitRadius,
                EnhancePanelX, EnhancePanelY, EnhancePanelWidth, EnhancePanelHeight))
        {
            enhanceOpen = false;
            return;
        }

        // 非背包区域的武器点击（固定位置，不走滚动）。
        var enhanceWeapons = GetEnhanceWeaponList();
        for (var i = 0; i < enhanceWeapons.Count; i++)
        {
            GetEnhanceGridSlot(i, out var slotX, out var slotY);
            if (x >= slotX && x <= slotX + EnhanceSlotSize &&
                y >= slotY && y <= slotY + EnhanceSlotSize)
            {
                HandleEnhanceWeaponTap(enhanceWeapons[i]);
                return;
            }
        }

        // Tab=2 注灵：并排的「注灵」与「快速注灵」按钮。
        if (enhanceTab == 2)
        {
            var infusionTotalW = InfusionBtnWidth * 2f + InfusionBtnGap;
            var infusionLeftX = (DesignWidth - infusionTotalW) / 2f;
            if (y >= EnhanceConfirmY && y <= EnhanceConfirmY + EnhanceTabMainBtnHeight)
            {
                if (x >= infusionLeftX && x <= infusionLeftX + InfusionBtnWidth)
                {
                    TryInfuse(EnhanceSelectedWeapon);
                }
                else
                {
                    var infusionRapidX = infusionLeftX + InfusionBtnWidth + InfusionBtnGap;
                    if (x >= infusionRapidX && x <= infusionRapidX + InfusionBtnWidth)
                    {
                        TryRapidInfuse(EnhanceSelectedWeapon);
                    }
                }
                return;
            }
        }

        // 主按钮：Tab=0 强化（左半执行、右半展开/收起倍率菜单）；Tab=1 升阶；Tab=2 注灵。
        var mainButtonHeight = enhanceTab == 0 ? EnhanceConfirmHeight : EnhanceTabMainBtnHeight;
        var hitMainBtn = x >= EnhanceConfirmX && x <= EnhanceConfirmX + EnhanceConfirmWidth &&
                         y >= EnhanceConfirmY && y <= EnhanceConfirmY + mainButtonHeight;
        if (hitMainBtn)
        {
            if (enhanceTab == 0)
            {
                if (CanShowBatchButtons && x >= EnhanceConfirmMidX)
                {
                    enhanceMultiplierExpanded = !enhanceMultiplierExpanded;
                }
                else
                {
                    var effectiveMult = CanShowBatchButtons ? enhanceSelectedMultiplier : 1;
                    TryEnhance(effectiveMult);
                    enhanceMultiplierExpanded = false;
                }
            }
            else if (enhanceTab == 1)
            {
                // 与界面显示同源：使用带回退的选中武器，避免字段为空时按钮点了没反应。
                var gradeWeapon = EnhanceSelectedWeapon;
                if (gradeWeapon != null)
                {
                    TryGradeUp(gradeWeapon);
                }
            }
            else
            {
                TryInfuse(EnhanceSelectedWeapon);
            }
            return;
        }

        // 菜单 3 个按钮（展开时才响应，向上堆叠贴主按钮右半）。
        if (enhanceMultiplierExpanded && CanShowBatchButtons)
        {
            var menuCounts = new[] { 0, 100, 10, 1 }; // MAX, x100, x10, x1
            for (var i = 0; i < menuCounts.Length; i++)
            {
                var top = EnhanceMenuTopY + i * (EnhanceMenuBtnH + EnhanceMenuBtnGap);
                if (x >= EnhanceMenuX && x <= EnhanceMenuX + EnhanceMenuWidth &&
                    y >= top && y <= top + EnhanceMenuBtnH)
                {
                    enhanceSelectedMultiplier = menuCounts[i];
                    enhanceMultiplierExpanded = false;
                    return;
                }
            }
        }
    }


    internal static bool IsInsideBottomButton(float x, float y, int index)
    {
        return x >= ButtonX[index] && x <= ButtonX[index] + ButtonWidth &&
               y >= ButtonIconY - 24f && y <= ButtonLabelY + 42f;
    }


    internal static void CloseProfile()
    {
        profileOpen = false;
        profileDragging = false;
        avatarPickerOpen = false;
        amplifyOpen = false;
        CloseNicknamePopup();
        weaponInfoSlot = -1;
        weaponInfoWeapon = null;
        backpackItemInfoKind = -1;
        backpackItemInfoWeapon = null;
        weaponPickerSlot = -1;
    }


    internal static void OpenMap()
    {
        profileOpen = false;
        enhanceOpen = false;
        amplifyOpen = false;
        settingsOpen = false;
        weaponInfoSlot = -1;
        weaponInfoWeapon = null;
        backpackItemInfoKind = -1;
        backpackItemInfoWeapon = null;
        weaponPickerSlot = -1;
        mapOpen = true;
        mapScrollOffset = MaxMapScroll; // 打开默认滚到最下面（最新解锁的关卡）
        mapDragging = false;
        Array.Clear(MapTileClickMs);
    }


    internal static void CloseMap()
    {
        mapOpen = false;
        mapDragging = false;
        Array.Clear(MapTileClickMs);
        TrySave();
    }


    /// <summary>世界地图面板：关闭按钮 / 启动拖动 / 点击地块（命中坐标要扣 scrollOffset）。</summary>
    internal static void HandleMapPressed(Canvas target, PointerEventArgs e, float x, float y)
    {
        // 右下角返回按钮位置（必须与 DrawMapPanel 的绘制坐标完全一致）；点按钮或面板外都关闭。
        const float MapReturnBtnHit = 42f;
        if (IsPanelClosePressed(
                x, y,
                MapReturnBtnX, MapReturnBtnY, MapReturnBtnHit,
                0f, 0f, DesignWidth, DesignHeight))
        {
            CloseMap();
            return;
        }
        // 在可视滚动区内按下：CapturePointer + 记起点，后续 Moved 判定是否真的拖动。
        if (y >= MapScrollAreaTop && y <= MapScrollAreaBottom)
        {
            mapDragging = true;
            mapDragStartY = y;
            mapDragLastY = y;
            target.CapturePointer(e.PointerButtons);
        }
    }


    /// <summary>地图面板点击判定（仅当没有被滑动手势吞掉时才走到这里）。
    /// 传入的是屏幕坐标；命中地块时要把 scrollOffset 加回去。</summary>
    internal static void HandleMapTap(float x, float y)
    {
        // 地块坐标在"内容区域"内，屏幕 y = 内容 y + MapScrollAreaTop + scrollOffset
        var contentY = y - MapScrollAreaTop - mapScrollOffset;
        for (var i = 0; i < MapTiles.Length; i++)
        {
            var t = MapTiles[i];
            if (x >= t.X && x <= t.X + t.Width && contentY >= t.Y && contentY <= t.Y + t.Height)
            {
                MapTileClickMs[i] = Environment.TickCount64;
                EnterMapDestination(t);
                return;
            }
        }
    }


    /// <summary>点击地图地块：矿洞进入无尽矿坑副本，其余地块进入对应章节已通过的最高关。</summary>
    internal static void EnterMapDestination(MapTileDef tile)
    {
        CloseMap();
        if (tile.Chapter <= 0)
        {
            EnterMineDungeon();
        }
        else
        {
            EnterChapter(tile.Chapter);
        }
    }


    /// <summary>进入主线章节，并从该章已通过的最高关继续（无进度则从第 1 关开始）。</summary>
    internal static void EnterChapter(int targetChapter)
    {
        isMineDungeon = false;
        chapter = Math.Clamp(targetChapter, 1, ChapterNames.Length - 1);
        var cleared = chapter == 1
            ? Math.Max(0, maxUnlockedLevel - 1)
            : Math.Max(0, chapterProgress.GetValueOrDefault(chapter));
        levelIndex = cleared;
        pendingLevelIndex = levelIndex;
        levelSwitchQueued = false;
        levelLocked = false;
        LoadLevel(levelIndex);
        phase = Phase.MonsterDrop;
        dropStartedMs = Environment.TickCount64;
        TrySave();
    }


    /// <summary>进入无尽矿坑副本，从已通过的最高层继续（无进度则从无尽矿坑1开始）。</summary>
    internal static void EnterMineDungeon()
    {
        if (!isMineDungeon)
        {
            mainChapter = chapter;
            mainLevelIndex = levelIndex;
        }
        isMineDungeon = true;
        // 副本沿用主线第 1 章的战斗与 UI 规则，仅关卡进度与奖励独立。
        chapter = 1;
        levelIndex = Math.Max(0, mineDungeonLevel);
        pendingLevelIndex = levelIndex;
        levelSwitchQueued = false;
        levelLocked = false;
        LoadLevel(levelIndex);
        phase = Phase.MonsterDrop;
        dropStartedMs = Environment.TickCount64;
        TrySave();
    }


    /// <summary>当前是否显示黑色引导滤镜（宝箱引导或强化引导）。</summary>
    internal static bool IsGuideFilterActive()
    {
        return phase == Phase.EnhanceGuide ||
               (phase == Phase.ChestReady && chapter == 0 && levelIndex == 0 && rewardKind == RewardKind.NoviceSword);
    }


    internal static void DrawScene(Canvas target, long nowMs)
    {
        // 任意面板打开时不绘制场景装饰，让弹窗看起来更干净；设置面板例外，保留游戏画面作为背景。
        if (AnyOverlayOpen && !settingsOpen) return;

        DrawDecorations(target, nowMs);
        // 第 1 章起主界面左右两条功能栏。
        DrawSideBars(target);
        // 常规玩法阶段顶部栏在帧末单独绘制，这里不再重复绘制。
        if (!drawTopBarLate)
        {
            DrawLevelBar(target);
        }
        DrawMonsters(target, nowMs);
        DrawChest(target, nowMs);
        DrawEquipmentSlots(target);
        DrawPlayer(target, nowMs);
        DrawWeaponAttack(target, nowMs);
        DrawPlayerBuffAnimations(target, nowMs);
        DrawBottomButtons(target);
        DrawCoinGain(target, nowMs);
        DrawAmplifyGain(target, nowMs);
        DrawShardGain(target, nowMs);
        DrawDamageNumbers(target, nowMs);
        DrawEffectBursts(target, nowMs);

        if (phase == Phase.IntroGuide)
        {
            DrawIntroGuide(target);
        }
        else if (phase == Phase.WeaponGiftGuide)
        {
            DrawWeaponGiftGuide(target);
        }
        else if (phase == Phase.ChestReady)
        {
            // 第一关拿到新手剑前，暗化全屏并挖空宝箱区域，引导玩家开箱。
            var chestGuide = chapter == 0 && levelIndex == 0 && rewardKind == RewardKind.NoviceSword;
            if (chestGuide)
            {
                DrawChestGuide(target, nowMs);
            }

            DrawText(
                target,
                "点击打开宝箱",
                ChestCenterX,
                ChestCenterY + ChestHeight / 2f + 62f,
                44f,
                Ink);
        }
        else if (phase == Phase.ItemFly)
        {
            DrawItemFly(target, nowMs);
        }
        else if (phase == Phase.EnhanceGuide && !enhanceOpen)
        {
            DrawEnhanceGuide(target, nowMs);
        }
        else if (phase == Phase.Dead)
        {
            DrawDeadPopup(target);
        }
        else if (phase == Phase.TutorialClear)
        {
            DrawTutorialClearPopup(target);
        }
    }


    internal static bool ShouldDrawTopBarLate()
    {
        if (AnyOverlayOpen)
        {
            return false;
        }

        switch (phase)
        {
            case Phase.Idle:
            case Phase.Attacking:
            case Phase.LevelClear:
            case Phase.ChestDrop:
            case Phase.ChestOpening:
            case Phase.ItemFly:
            case Phase.Walking:
            case Phase.MonsterDrop:
            case Phase.MonsterExit:
                return true;
            case Phase.ChestReady:
                // 第一关开箱引导会整屏压暗并挖洞露出宝箱，顶部栏保持被压暗。
                return !(chapter == 0 && levelIndex == 0 && rewardKind == RewardKind.NoviceSword);
            default:
                return false;
        }
    }


    internal static void DrawLevelBar(Canvas target)
    {
        // 整栏在一个独立的绘制状态里完成：外面的透明度、裁剪、变换都不会带进来，
        // 整栏内部也不依赖任何 phase 状态，所以宝箱掉落不会让它移动。
        target.SaveState();
        target.Alpha = 1f;

        // 锁按钮：未上锁显示 unlock（半透明），上锁显示 lock（实心）；始终占用固定槽宽，切换时不挤动箭头。
        var lockWidth = levelLocked ? LevelLockWidth : LevelUnlockWidth;
        var lockHeight = levelLocked ? LevelLockHeight : LevelUnlockHeight;
        var lockLeft = LevelLockCenterX - lockWidth / 2f;
        var lockTop = LevelLockCenterY - lockHeight / 2f;
        target.DrawImage(
            levelLocked ? LockIcon : UnlockIcon,
            lockLeft,
            lockTop,
            lockWidth,
            lockHeight);
        if (!levelLocked)
        {
            target.FillPaint = UnlockBackdropPaint;
            target.FillRoundedRectangle(
                lockLeft - 6f,
                lockTop - 6f,
                lockWidth + 12f,
                lockHeight + 12f,
                14f);
        }

        // 关卡信息两侧的选关箭头：未解锁的方向画成半透明；显示目标关卡的可用状态。
        // 第 1 章从 1-1 开始，左箭头在第 1 章第一关不可用，也就回不到第 0 章。
        var displayIndex = DisplayLevelIndex;
        DrawLevelArrow(
            target,
            ArrowLeftIcon,
            LevelArrowLeftCenterX,
            displayIndex > 0);
        DrawLevelArrow(
            target,
            ArrowRightIcon,
            LevelArrowRightCenterX,
            isMineDungeon
                ? displayIndex < Math.Max(mineDungeonLevel, levelIndex)
                : displayIndex + 1 <= ChapterUnlockedIndex);

        // 关卡信息「章节-关卡 章节名」，用实测墨迹框做垂直定位，水平按中心对齐。
        DrawInkCenteredText(
            target,
            LevelLabel,
            LevelBarCenterX,
            LevelArrowCenterY,
            60f,
            Ink);

        target.RestoreState();
    }


    /// <summary>选关箭头；不可用时叠加半透明蒙层。</summary>
    internal static void DrawLevelArrow(
        Canvas target,
        GameCore.ResourceType.Image image,
        float centerX,
        bool enabled)
    {
        target.DrawImage(
            image,
            centerX - LevelArrowSize / 2f,
            LevelArrowCenterY - LevelArrowSize / 2f,
            LevelArrowSize,
            LevelArrowSize);
        if (enabled)
        {
            return;
        }

        target.FillPaint = ArrowMaskPaint;
        target.FillCircle(centerX, LevelArrowCenterY, 42f);
    }


    /// <summary>第 1 章起主界面左右两条功能栏：完全透明，只保留图标与文字。</summary>
    internal static void DrawSideBars(Canvas target)
    {
        if (chapter < 1 || AnyOverlayOpen)
        {
            return;
        }

        // 齿轮线稿衬一层白色圆形底，否则在纸色背景上几乎看不清。
        target.FillPaint = GearBackdropPaint;
        target.FillCircle(SettingsIconCenterX, SettingsIconCenterY, SideIconSize / 2f + 8f);
        target.DrawImage(
            SettingsImage,
            SettingsIconCenterX - SideIconSize / 2f,
            SettingsIconCenterY - SideIconSize / 2f,
            SideIconSize,
            SideIconSize);
        // 用墨迹中心定位，避免文字在不同绘制顺序下上下漂移。
        DrawInkCenteredText(target, "设置", SettingsIconCenterX, SettingsIconCenterY + 48f, 26f, Ink);
    }


    /// <summary>设置面板：勾选款「跳过宝箱动画」开关，黑白配色。</summary>
    internal static void DrawSettingsPanel(Canvas target)
    {
        target.FillPaint = PanelMaskPaint;
        target.FillRectangle(0, 0, DesignWidth, DesignHeight);

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(SettingsPanelX, SettingsPanelY, SettingsPanelWidth, SettingsPanelHeight, 30f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 6f;
        target.StrokeRoundedRectangle(SettingsPanelX, SettingsPanelY, SettingsPanelWidth, SettingsPanelHeight, 30f);

        DrawText(target, "设置", SettingsPanelX + SettingsPanelWidth / 2f, SettingsPanelY + 60f, 44f, Ink);
        DrawCloseIcon(target, SettingsCloseCenterX, SettingsCloseCenterY);

        // 勾选框：方框 + 对勾，均为黑白。
        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(
            SettingsCheckboxX,
            SettingsCheckboxY,
            SettingsCheckboxSize,
            SettingsCheckboxSize,
            10f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 4f;
        target.StrokeRoundedRectangle(
            SettingsCheckboxX,
            SettingsCheckboxY,
            SettingsCheckboxSize,
            SettingsCheckboxSize,
            10f);
        if (skipChestAnimation)
        {
            var checkCenterX = SettingsCheckboxX + SettingsCheckboxSize / 2f;
            var checkCenterY = SettingsCheckboxY + SettingsCheckboxSize / 2f;
            target.StrokePaint = InkPaint;
            target.StrokeWidth = 8f;
            target.DrawLine(checkCenterX - 15f, checkCenterY + 1f, checkCenterX - 4f, checkCenterY + 13f);
            target.DrawLine(checkCenterX - 4f, checkCenterY + 13f, checkCenterX + 16f, checkCenterY - 13f);
        }

        // 文字在勾选框右侧到面板内边距之间居中。
        var labelCenterX = (SettingsCheckboxX + SettingsCheckboxSize + 24f +
                            (SettingsPanelX + SettingsPanelWidth - 60f)) / 2f;
        DrawInkCenteredText(target, "跳过宝箱动画", labelCenterX, SettingsCheckboxY + SettingsCheckboxSize / 2f, 36f, Ink);
        DrawText(
            target,
            "开启后不播放宝箱动画，奖励直接入包",
            SettingsPanelX + SettingsPanelWidth / 2f,
            SettingsCheckboxY + 100f,
            26f,
            Muted);

        // 音量滑块 1：背景音乐
        DrawSlider(target,
            SettingsPanelX + 90f, SettingsCheckboxY + 190f,
            SettingsPanelX + SettingsPanelWidth - 140f,
            "音乐音量", soundVolume);

        // 音量滑块 2：音效
        DrawSlider(target,
            SettingsPanelX + 90f, SettingsCheckboxY + 310f,
            SettingsPanelX + SettingsPanelWidth - 140f,
            "音效音量", sfxVolume);

        // 底部功能按钮：邮件（带未领取数量角标）与兑换码。
        DrawSettingsButton(target, SettingsMailButtonX, "邮件");
        var unclaimed = MailSystem.UnclaimedCount();
        if (unclaimed > 0)
        {
            var badgeX = SettingsMailButtonX + SettingsButtonWidth - 26f;
            var badgeY = SettingsButtonY + 20f;
            target.FillPaint = SettingsBadgePaint;
            target.FillCircle(badgeX, badgeY, 22f);
            DrawInkCenteredText(target, unclaimed > 99 ? "99+" : unclaimed.ToString(), badgeX, badgeY, 22f,
                Color.FromArgb(255, 255, 255));
        }

        DrawSettingsButton(target, SettingsRedeemButtonX, "兑换码");

        DrawText(
            target,
            "点击空白处关闭",
            SettingsPanelX + SettingsPanelWidth / 2f,
            SettingsPanelY + SettingsPanelHeight - 34f,
            24f,
            Muted);
    }

    internal static void DrawSettingsButton(Canvas target, float x, string text)
    {
        target.FillPaint = InkPaint;
        target.FillRoundedRectangle(x, SettingsButtonY, SettingsButtonWidth, SettingsButtonHeight, 16f);
        DrawInkCenteredText(target, text, x + SettingsButtonWidth / 2f,
            SettingsButtonY + SettingsButtonHeight / 2f, 34f, PaperPaint.Color);
    }


    /// <summary>世界地图面板：整条卷轴（banner + 所有地块）整体 translate scrollOffset 上下滑动。
    /// 卷轴从屏幕 (0,0) 开始（无 padding），banner fit to 1080 保持比例。</summary>
    internal static void DrawMapPanel(Canvas target, long nowMs)
    {
        var layout = GetViewportLayout();

        // 半透明黑遮罩：铺满整个可视区域（长屏上下不留缝）。
        target.FillPaint = MapMaskPaint;
        target.FillRectangle(0, 0, layout.ViewW, layout.ViewH);

        // —— 卷轴整体：banner + 所有地块，跟着 scrollOffset translate ——
        // translate 起点 (0, scrollOffset)，scrollOffset=0 时卷轴顶在屏幕 Y=0
        target.SaveState();
        target.Translate(0f, mapScrollOffset);

        // 卷轴白底：高度额外覆盖视口高度，滚到底时长屏下方也不会露出遮罩。
        target.FillPaint = PaperPaint;
        target.FillRectangle(0, 0, DesignWidth, MapContentHeight + layout.ViewH);

        // —— banner：原图 1024×1536，底部渐变带已裁掉 → 裁剪后 1024×1490 ——
        const float BannerImgW = 1024f;
        const float BannerImgH = 1490f;
        var bannerDrawW = DesignWidth; // 1080
        var bannerDrawH = BannerImgH * (DesignWidth / BannerImgW); // 1490 * 1080/1024 ≈ 1571.5
        target.DrawImage(MapTopBanner, 0f, 0f, bannerDrawW, bannerDrawH);
        // 盖 banner 图片底部亮度渐变带（裁掉 46 行后仍有纹理色差），PaperPaint 满宽盖 20px
        target.FillPaint = PaperPaint;
        target.FillRectangle(0f, bannerDrawH - 20f, DesignWidth, 21f);

        // —— 7 个地块：无描边无白底，纯图片 contain + 点击动画 ——
        for (var i = 0; i < MapTiles.Length; i++)
        {
            var tile = MapTiles[i];
            var clickMs = MapTileClickMs[i];
            float scale = 1f;
            float whiteTint = 0f;
            if (clickMs > 0)
            {
                var elapsed = nowMs - clickMs;
                if (elapsed < MapTileClickAnimMs)
                {
                    var t = (float)elapsed / MapTileClickAnimMs;
                    if (t < 0.4f) scale = 1f - 0.08f * (t / 0.4f);
                    else scale = 0.92f + 0.13f * ((t - 0.4f) / 0.6f);
                    whiteTint = 0.6f * Math.Max(0f, 1f - t * 1.5f);
                }
                else
                {
                    MapTileClickMs[i] = 0;
                }
            }

            var cx = tile.X + tile.Width / 2f;
            var cy = tile.Y + tile.Height / 2f;

            target.SaveState();
            target.Translate(cx, cy);
            target.Scale(scale, scale);
            // contain 绘制原图到底板区域（透明背景，保持原比例不变形）
            var containScale = Math.Min(tile.Width / tile.ImgW, tile.Height / tile.ImgH);
            var imgDrawW = tile.ImgW * containScale;
            var imgDrawH = tile.ImgH * containScale;
            target.DrawImage(
                tile.Image,
                -imgDrawW / 2f, -imgDrawH / 2f, imgDrawW, imgDrawH);
            // 点击白色高光（叠在图片实际绘制区域上，不暴露白色方块感）
            if (whiteTint > 0.01f)
            {
                target.FillPaint = new SolidPaint(Color.FromArgb((int)(whiteTint * 160f), 255, 255, 255));
                target.FillRectangle(
                    -imgDrawW / 2f, -imgDrawH / 2f, imgDrawW, imgDrawH);
            }
            target.RestoreState();

            // 地块名字画在图下方
            DrawText(target, tile.DisplayName, cx, tile.Y + tile.Height + 36f, 32f, Ink);
        }

        target.RestoreState();

        // —— 固定层（不跟着 scrollOffset）：返回按钮 ——

        // 返回按钮：右下角（圆圈位置）
        const float MapReturnBtnSize = 76f;
        target.DrawImage(MapReturnBtn, MapReturnBtnX - MapReturnBtnSize / 2f, MapReturnBtnY - MapReturnBtnSize / 2f, MapReturnBtnSize, MapReturnBtnSize);

        // 滚动条暂时隐藏
        // DrawMapScrollBar(target, DesignWidth - 24f, 60f, 20f, DesignHeight - 120f);
    }


    /// <summary>右侧滚动条：薄轨道 + 拇指，拇指位置 = scrollOffset 比例。</summary>
    internal static void DrawMapScrollBar(Canvas target, float x, float y, float w, float h)
    {
        target.FillPaint = ScrollTrackPaint;
        target.FillRoundedRectangle(x, y, w, h, w / 2f);

        var range = -MaxMapScroll;
        if (range <= 0f)
        {
            return;
        }
        var thumbH = Math.Max(60f, h * (MapScrollAreaHeight / MapContentHeight));
        var thumbY = y + (-mapScrollOffset / range) * (h - thumbH);
        target.FillPaint = ScrollThumbPaint;
        target.FillRoundedRectangle(x, thumbY, w, thumbH, w / 2f);
    }


    internal static void DrawSlider(Canvas target, float left, float y, float right, string label, int value)
    {
        var cx = (left + right) / 2f;
        var cy = y;
        // 标签
        DrawText(target, label, cx, cy - 40f, 30f, Ink);
        // 轨道
        target.FillPaint = MutedPaint;
        target.FillRoundedRectangle(left, cy, right - left, SliderTrackHeight, SliderTrackHeight / 2f);
        // 填充
        var knobX = left + (right - left) * (value / 100f);
        target.FillPaint = InkPaint;
        target.FillRoundedRectangle(left, cy, knobX - left, SliderTrackHeight, SliderTrackHeight / 2f);
        // 滑块
        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(
            knobX - SliderKnobSize / 2f,
            cy - SliderKnobSize / 2f + SliderTrackHeight / 2f,
            SliderKnobSize,
            SliderKnobSize,
            10f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 4f;
        target.StrokeRoundedRectangle(
            knobX - SliderKnobSize / 2f,
            cy - SliderKnobSize / 2f + SliderTrackHeight / 2f,
            SliderKnobSize,
            SliderKnobSize,
            10f);
        // 数值
        DrawText(target, value + "%", right + 50f, cy + SliderTrackHeight / 2f, 28f, Ink);
    }


    internal static void DrawDecorations(Canvas target, long nowMs)
    {
        var offset = GetWalkProgress(nowMs) * DecorPeriod;
        foreach (var decor in Decorations)
        {
            for (var repeat = 0; repeat < 3; repeat++)
            {
                var y = decor.BaseY + repeat * DecorPeriod + offset;
                if (y > DesignHeight)
                {
                    y -= DecorPeriod * 3f;
                }
                target.DrawImage(decor.Image, decor.X, y, decor.Width, decor.Height);
            }
        }
    }


    internal static void DrawEquipmentSlots(Canvas target)
    {
        for (var i = 0; i < EquipmentSlots.Length; i++)
        {
            var slot = EquipmentSlots[i];
            var weapon = equippedSlots[i];
            // 技能释放中：飞行武器的原槽位完全透明，但点击仍可查看武器信息。
            var hideWeapon = phase == Phase.Attacking && weapon != null && weapon == attackWeapon;
            // 拖动中的武器跟随指针绘制，不在原位重复显示。
            var hideForDrag = dragActive && i == dragSlotIndex;

            if (weapon == null)
            {
                target.FillPaint = SlotPaint;
                target.FillCircle(slot.X, slot.Y, EquipmentRadius);
                target.StrokePaint = MutedPaint;
                target.StrokeWidth = 5f;
                target.DrawLine(slot.X - 24f, slot.Y, slot.X + 24f, slot.Y);
                target.DrawLine(slot.X, slot.Y - 24f, slot.X, slot.Y + 24f);
                continue;
            }

            if (hideWeapon || hideForDrag)
            {
                continue;
            }

            // 效果装备发动动画播放期间，原槽位同样隐藏，避免动画背后残留一份图标。
            if (effectBurstStartedMs.TryGetValue(weapon.Id, out var burstStartedMs) &&
                Environment.TickCount64 - burstStartedMs <= EffectSpinDurationMs)
            {
                continue;
            }

            // 已装备：装备位背景透明，只绘制武器，可超出框外。
            DrawWeaponIcon(target, weapon, slot.X, slot.Y, weapon.SlotWidth, weapon.SlotHeight);
        }
    }


    /// <summary>按武器自带的旋转角度与尺寸绘制图标（装备栏、详情、拖拽共用）。</summary>
    internal static void DrawWeaponIcon(Canvas target, Equipment weapon, float centerX, float centerY, float width, float height, bool useBackpackIcon = false)
    {
        var icon = useBackpackIcon ? weapon.BackpackIcon : weapon.Icon;
        target.SaveState();
        target.Translate(centerX, centerY);
        target.RotateDegrees(weapon.SlotAngle);
        target.DrawImage(icon, -width / 2f, -height / 2f, width, height);
        target.RestoreState();
    }


    internal static void DrawChest(Canvas target, long nowMs)
    {
        if (phase != Phase.ChestDrop &&
            phase != Phase.ChestReady &&
            phase != Phase.ChestOpening)
        {
            return;
        }

        var offset = 0f;
        var scale = 1f;
        var angle = 0f;
        var alpha = 1f;

        if (phase == Phase.ChestDrop)
        {
            var progress = Math.Clamp((nowMs - chestDropStartedMs) / (float)ChestDropDurationMs, 0f, 1f);
            var eased = 1f - (1f - progress) * (1f - progress);
            offset = -ChestDropDistance * (1f - eased);
        }
        else if (phase == Phase.ChestReady)
        {
            angle = GetChestSwayAngle(nowMs);
        }
        else
        {
            // 开箱：快速左右抖动并放大弹出，末段逐渐淡出消失。
            var progress = Math.Clamp((nowMs - chestOpeningStartedMs) / (float)ChestOpenDurationMs, 0f, 1f);
            scale = 1f + MathF.Sin(progress * MathF.PI) * 0.18f;
            angle = MathF.Sin(progress * MathF.PI * 10f) * 7f * (1f - progress);
            if (progress > 0.55f)
            {
                alpha = 1f - (progress - 0.55f) / 0.45f;
            }
        }

        target.Alpha = alpha;
        target.SaveState();
        target.Translate(ChestCenterX, ChestCenterY + offset);
        target.RotateDegrees(angle);
        target.DrawImage(
            ChestImage,
            -ChestWidth * scale / 2f,
            -ChestHeight * scale / 2f,
            ChestWidth * scale,
            ChestHeight * scale);
        target.RestoreState();
        target.Alpha = 1f;
    }


    /// <summary>宝箱未被点击时，每隔几秒左右晃动一次。</summary>
    internal static float GetChestSwayAngle(long nowMs)
    {
        var elapsed = nowMs - chestReadyStartedMs;
        if (elapsed < 0)
        {
            return 0f;
        }

        var cycle = elapsed % ChestSwayPeriodMs;
        if (cycle >= ChestSwayWindowMs)
        {
            return 0f;
        }

        var t = cycle / (float)ChestSwayWindowMs;
        return MathF.Sin(t * MathF.PI * 4f) * 8f * (1f - t);
    }


    /// <summary>
    /// 掉落弹窗：使用画布实际尺寸计算中心点，不经过设计坐标缩放，
    /// 因此在任意分辨率下标题、奖励名称与提示文字都严格居中。
    /// </summary>
    internal static void DrawItemReveal(Canvas target, SizeF size, long nowMs)
    {
        if (chapter == 1)
        {
            // 第 1 章起奖励弹窗改成背包格子样式，点击后存入背包。
            DrawBackpackRewardPopup(target, size, nowMs);
            return;
        }

        var progress = Math.Clamp((nowMs - itemRevealStartedMs) / (float)ItemRevealGrowMs, 0f, 1f);
        var eased = 1f - (1f - progress) * (1f - progress);
        // 按设计尺寸等比换算，弹窗在不同分辨率下保持相同比例。
        var scale = Math.Min(size.Width / DesignWidth, size.Height / DesignHeight);
        var popupWidth = RewardPopupWidth * scale;
        var popupHeight = RewardPopupHeight * scale;
        var centerX = size.Width / 2f;
        var centerY = size.Height / 2f;
        var popupTop = centerY - popupHeight / 2f;

        target.Alpha = eased;
        target.FillPaint = PopupMaskPaint;
        target.FillRectangle(0f, 0f, size.Width, size.Height);

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(
            centerX - popupWidth / 2f,
            popupTop,
            popupWidth,
            popupHeight,
            28f * scale);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 5f * scale;
        target.StrokeRoundedRectangle(
            centerX - popupWidth / 2f,
            popupTop,
            popupWidth,
            popupHeight,
            28f * scale);

        DrawCenteredText(target, "恭喜获得", centerX, popupTop + RewardPopupTitleOffset * scale, 68f * scale, Ink);
        DrawRewardImage(target, centerX, centerY, scale);
        // 奖励文案可能较长（水晶 + 金币），用 Center 对齐直接按弹窗中心绘制。
        DrawText(target, GetRewardText(), centerX, popupTop + RewardPopupAmountOffset * scale, 52f * scale, Ink);
        DrawCenteredText(target, "点击领取", centerX, popupTop + RewardPopupHintOffset * scale, 34f * scale, Muted);
        target.Alpha = 1f;
    }


    /// <summary>绘制奖励大图，按奖励类型选择素材，坐标与尺寸均为画布实际坐标。</summary>
    internal static void DrawRewardImage(Canvas target, float centerX, float centerY, float scale)
    {
        if (rewardKind == RewardKind.Coins)
        {
            var width = CoinRewardWidth * scale;
            var height = CoinRewardHeight * scale;
            target.DrawImage(GoldImage, centerX - width / 2f, centerY - height / 2f, width, height);
            return;
        }

        if (rewardKind == RewardKind.Crystal)
        {
            var width = CrystalRewardWidth * scale;
            var height = CrystalRewardHeight * scale;
            target.DrawImage(CrystalImage, centerX - width / 2f, centerY - height / 2f, width, height);
            return;
        }

        if (rewardKind == RewardKind.Pistol)
        {
            var w = Pistol.SlotWidth * scale;
            var h = Pistol.SlotHeight * scale;
            target.SaveState();
            target.Translate(centerX, centerY);
            target.RotateDegrees(Pistol.SlotAngle);
            target.DrawImage(Pistol.Icon!, -w / 2f, -h / 2f, w, h);
            target.RestoreState();
            return;
        }

        // 剑奖励弹窗：新剑图为竖斜方向，单独给竖版尺寸。
        var swordWidth = 260f * scale;
        var swordHeight = 350f * scale;
        target.SaveState();
        target.Translate(centerX, centerY);
        target.RotateDegrees(SwordBaseAngle);
        target.DrawImage(SwordImage, -swordWidth / 2f, -swordHeight / 2f, swordWidth, swordHeight);
        target.RestoreState();
    }


    /// <summary>奖励文案：金币带数量，水晶为 +1，剑/手枪显示名称。</summary>
    internal static string GetRewardText()
    {
        if (rewardKind == RewardKind.Coins)
        {
            return "+" + FormatNumber(rewardCoins) + " 金币";
        }

        if (rewardKind == RewardKind.Crystal)
        {
            return rewardCoins > 0
                ? "+1 突破水晶  +" + FormatNumber(rewardCoins) + " 金币"
                : "+1 突破水晶";
        }

        if (rewardKind == RewardKind.Pistol)
        {
            return rewardCoins > 0
                ? "制式手枪  +" + FormatNumber(rewardCoins) + " 金币"
                : "制式手枪";
        }

        return "新手剑";
    }


    /// <summary>
    /// 第 1 章起的奖励弹窗：采用与背包一致的格子样式，
    /// 展示本次获得的物品与数量，点击任意处存入背包。
    /// </summary>
    internal static void DrawBackpackRewardPopup(Canvas target, SizeF size, long nowMs)
    {
        var progress = Math.Clamp((nowMs - itemRevealStartedMs) / (float)ItemRevealGrowMs, 0f, 1f);
        var eased = 1f - (1f - progress) * (1f - progress);
        var scale = Math.Min(size.Width / DesignWidth, size.Height / DesignHeight);
        const float popupDesignWidth = 700f;
        const float popupDesignHeight = 470f;
        var popupWidth = popupDesignWidth * scale;
        var popupHeight = popupDesignHeight * scale;
        var centerX = size.Width / 2f;
        var centerY = size.Height / 2f;
        var popupTop = centerY - popupHeight / 2f;

        target.Alpha = eased;
        target.FillPaint = PopupMaskPaint;
        target.FillRectangle(0f, 0f, size.Width, size.Height);

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(
            centerX - popupWidth / 2f,
            popupTop,
            popupWidth,
            popupHeight,
            28f * scale);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 5f * scale;
        target.StrokeRoundedRectangle(
            centerX - popupWidth / 2f,
            popupTop,
            popupWidth,
            popupHeight,
            28f * scale);

        DrawText(target, "获得物品", centerX, popupTop + 62f * scale, 46f * scale, Ink);

        // 背包格子：与个人信息面板的背包格子样式一致。
        var slotSize = 200f * scale;
        var slotX = centerX - slotSize / 2f;
        var slotY = popupTop + 112f * scale;
        target.FillPaint = SlotPaint;
        target.FillRoundedRectangle(slotX, slotY, slotSize, slotSize, 16f * scale);
        target.StrokePaint = MutedPaint;
        target.StrokeWidth = 3f * scale;
        target.StrokeRoundedRectangle(slotX, slotY, slotSize, slotSize, 16f * scale);

        if (rewardKind == RewardKind.Pistol)
        {
            var iw = Pistol.SlotWidth * scale;
            var ih = Pistol.SlotHeight * scale;
            target.SaveState();
            target.Translate(centerX, slotY + slotSize / 2f);
            target.RotateDegrees(Pistol.SlotAngle);
            target.DrawImage(Pistol.Icon!, -iw / 2f, -ih / 2f, iw, ih);
            target.RestoreState();
            DrawText(target, Pistol.Name, centerX, slotY + slotSize - 36f * scale, 34f * scale, Ink);

            if (rewardCoins > 0)
            {
                DrawText(target, "+" + FormatNumber(rewardCoins) + " 金币", centerX, popupTop + popupHeight - 100f * scale, 32f * scale, Muted);
            }
        }
        else
        {
            var iconWidth = 150f * scale;
            var iconHeight = 86f * scale;
            target.DrawImage(
                GoldImage,
                centerX - iconWidth / 2f,
                slotY + 50f * scale,
                iconWidth,
                iconHeight);
            DrawText(
                target,
                "x" + FormatNumber(rewardCoins),
                centerX,
                slotY + slotSize - 36f * scale,
                34f * scale,
                Ink);
        }

        DrawText(
            target,
            "点击存入背包",
            centerX,
            popupTop + popupHeight - 42f * scale,
            30f * scale,
            Muted);
        target.Alpha = 1f;
    }


    /// <summary>个人信息背包内容：突破水晶在前，已获得装备的碎片按拥有顺序排列。</summary>
    internal static List<(int Kind, int Count, Equipment? Weapon)> GetBackpackItems()
    {
        var items = new List<(int Kind, int Count, Equipment? Weapon)>();
        if (crystalCount > 0)
        {
            items.Add((0, crystalCount, null));
        }
        foreach (var owned in ownedEquipment)
        {
            if (weaponShardCounts.TryGetValue(owned.Id, out var shardCount) && shardCount > 0)
            {
                items.Add((1, shardCount, owned));
            }
        }
        return items;
    }


    /// <summary>背包网格左上角坐标，绘制与点击共用，保证命中判定与绘制一致。</summary>
    internal static void GetBackpackGridOrigin(out float gridX, out float gridY)
    {
        var gridWidth = BackpackColumns * BackpackSlotSize + (BackpackColumns - 1) * BackpackSlotGap;
        gridX = ProfileBackpackX + (ProfileBackpackWidth - gridWidth) / 2f;
        gridY = ProfileBackpackY + 20f;
    }


    /// <summary>个人信息面板里武器栏下方的独立功能按钮栏：4 个圆均匀分布，
    /// 0 = 增幅，1 = 升级，其余占位便于后续扩展。</summary>
    internal static void DrawProfileFunctionBar(Canvas target)
    {
        const float iconSize = 84f * 1.8f;
        float cy = ProfileFunctionButtonCenterY;

        // 0 = 增幅。
        {
            var cx = GetProfileFunctionButtonCenterX(0);
            target.FillPaint = PaperPaint;
            target.FillCircle(cx, cy, ProfileFunctionButtonRadius);
            target.DrawImage(AmplifyEntryImage, cx - iconSize / 2f, cy - iconSize / 2f, iconSize, iconSize);
            var labelY = cy + ProfileFunctionButtonRadius + 28f;
            DrawText(target, "增幅", cx, labelY, 32f, amplifyCrystalCount > 0 ? Ink : Muted);
        }

        // 1 = 升级。
        {
            var cx = GetProfileFunctionButtonCenterX(1);
            target.FillPaint = PaperPaint;
            target.FillCircle(cx, cy, ProfileFunctionButtonRadius);
            target.DrawImage(LevelUpIcon, cx - iconSize / 2f, cy - iconSize / 2f, iconSize, iconSize);
            var labelY = cy + ProfileFunctionButtonRadius + 28f;
            DrawText(target, "升级", cx, labelY, 32f, Ink);
        }
    }


    internal static bool HitTestAmplifyFunctionButton(float x, float y)
    {
        return IsInsideCircle(x, y, GetProfileFunctionButtonCenterX(0), ProfileFunctionButtonCenterY, ProfileFunctionButtonRadius);
    }


    internal static bool HitTestLevelUpFunctionButton(float x, float y)
    {
        return IsInsideCircle(x, y, GetProfileFunctionButtonCenterX(1), ProfileFunctionButtonCenterY, ProfileFunctionButtonRadius);
    }


    /// <summary>辅助：第 i 个功能按钮的中心 X（0 = 增幅）。</summary>
    internal static float GetProfileFunctionButtonCenterX(int i)
    {
        var panelInnerLeft = ProfilePanelX + ProfileFunctionButtonInnerPadX;
        var panelInnerRight = ProfilePanelX + ProfilePanelWidth - ProfileFunctionButtonInnerPadX;
        var usable = panelInnerRight - panelInnerLeft;
        var step = usable / ProfileFunctionButtonCount;
        return panelInnerLeft + step * (i + 0.5f);
    }


    internal static void OpenAmplify()
    {
        profileOpen = false;
        avatarPickerOpen = false;
        amplifyOpen = true;
    }


    internal static void CloseAmplify()
    {
        amplifyOpen = false;
        // 增幅面板从个人信息打开，关闭后返回个人信息。
        profileOpen = true;
    }


    /// <summary>形象选择弹窗：列出全部皮肤，已解锁可点击切换，未解锁显示 lock2 覆盖层。</summary>
    internal static void DrawAvatarPicker(Canvas target)
    {
        target.FillPaint = AvatarPickerMaskPaint;
        target.FillRectangle(0, 0, DesignWidth, DesignHeight);

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(AvatarPickerX, AvatarPickerY, AvatarPickerWidth, AvatarPickerHeight, 24f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 5f;
        target.StrokeRoundedRectangle(AvatarPickerX, AvatarPickerY, AvatarPickerWidth, AvatarPickerHeight, 24f);

        DrawText(target, "选择形象", DesignWidth / 2f, AvatarPickerY + 60f, 40f, Ink);

        var totalWidth = AvatarList.Length * AvatarPickerSlotSize + (AvatarList.Length - 1) * AvatarPickerSlotGap;
        var startX = AvatarPickerX + (AvatarPickerWidth - totalWidth) / 2f;
        var slotY = AvatarPickerY + 110f;
        var step = AvatarPickerSlotSize + AvatarPickerSlotGap;
        for (var i = 0; i < AvatarList.Length; i++)
        {
            var slotX = startX + i * step;
            var unlocked = IsAvatarUnlocked(i);
            target.FillPaint = SlotPaint;
            target.FillRoundedRectangle(slotX, slotY, AvatarPickerSlotSize, AvatarPickerSlotSize, 12f);
            target.StrokePaint = !unlocked ? MutedPaint
                : i == playerImageIndex ? InkPaint : MutedPaint;
            target.StrokeWidth = !unlocked ? 3f : i == playerImageIndex ? 5f : 3f;
            target.StrokeRoundedRectangle(slotX, slotY, AvatarPickerSlotSize, AvatarPickerSlotSize, 12f);

            var def = AvatarList[i];
            // 每张皮肤按自身原图比例等比 contain，避免非默认皮肤被写死比例拉长。
            DrawImageContain(target, def.Image, def.ImgW, def.ImgH,
                slotX + AvatarPickerSlotSize / 2f,
                slotY + AvatarPickerSlotSize / 2f,
                AvatarPickerSlotSize - 24f,
                AvatarPickerSlotSize - 24f);

            if (!unlocked)
            {
                // 未解锁：半透明浅灰遮罩 + lock2 居中覆盖，保证皮肤仍能看清。
                target.FillPaint = AvatarLockMaskPaint;
                target.FillRoundedRectangle(slotX, slotY, AvatarPickerSlotSize, AvatarPickerSlotSize, 12f);

                var lockSize = AvatarPickerSlotSize * 0.55f;
                var lockScale = Math.Min(lockSize / 442f, lockSize / 442f); // lock2 是约 442x442
                var lw = 442f * lockScale;
                var lh = 442f * lockScale;
                target.DrawImage(
                    Lock2Icon,
                    slotX + (AvatarPickerSlotSize - lw) / 2f,
                    slotY + (AvatarPickerSlotSize - lh) / 2f,
                    lw,
                    lh);
            }
        }

        DrawText(target, "解锁新皮肤：通关关卡获得", DesignWidth / 2f, AvatarPickerY + AvatarPickerHeight - 36f, 24f, Muted);
    }


    internal static void HandleAvatarPickerPressed(float x, float y)
    {
        var totalWidth = AvatarList.Length * AvatarPickerSlotSize + (AvatarList.Length - 1) * AvatarPickerSlotGap;
        var startX = AvatarPickerX + (AvatarPickerWidth - totalWidth) / 2f;
        var slotY = AvatarPickerY + 110f;
        var step = AvatarPickerSlotSize + AvatarPickerSlotGap;
        for (var i = 0; i < AvatarList.Length; i++)
        {
            var slotX = startX + i * step;
            if (x >= slotX && x <= slotX + AvatarPickerSlotSize &&
                y >= slotY && y <= slotY + AvatarPickerSlotSize)
            {
                if (!IsAvatarUnlocked(i))
                {
                    // 未解锁皮肤：点击无响应，保持弹窗开着。
                    return;
                }
                playerImageIndex = i;
                avatarPickerOpen = false;
                TrySave();
                return;
            }
        }

        // 未点中形象：直接关闭弹窗。
        avatarPickerOpen = false;
    }


    internal static void DrawAmplifyButton(Canvas target, float centerX, float centerY, string text, bool enabled, float radius)
    {
        target.FillPaint = enabled ? PaperPaint : ButtonDisabledPaint;
        target.FillCircle(centerX, centerY, radius);
        target.StrokePaint = enabled ? InkPaint : MutedPaint;
        target.StrokeWidth = 4f;
        target.StrokeCircle(centerX, centerY, radius);
        DrawInkCenteredText(target, text, centerX, centerY, radius * 1.6f, enabled ? Ink : Muted);
    }


    /// <summary>增幅面板：纵向 5 行 × 3 列，每行 [− 大圆 +] [Lv 小圆] [攻+血+ 文字]。</summary>
    internal static void DrawAmplifyPanel(Canvas target)
    {
        // 与个人信息/强化/设置面板保持一致的半透明遮罩，保留场景可见性。
        target.FillPaint = PanelMaskPaint;
        target.FillRectangle(0, 0, DesignWidth, DesignHeight);

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(AmplifyPanelX, AmplifyPanelY, AmplifyPanelWidth, AmplifyPanelHeight, 30f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 6f;
        target.StrokeRoundedRectangle(AmplifyPanelX, AmplifyPanelY, AmplifyPanelWidth, AmplifyPanelHeight, 30f);

        DrawCloseIcon(target, AmplifyPanelX + AmplifyPanelWidth - 50f, AmplifyPanelY + 55f);
        DrawText(target, "增幅", DesignWidth / 2f, AmplifyPanelY + 92f, 44f, Ink);

        // 顶部信息行：水晶数量就是当前可用数量；加点消耗，减点返还。
        var infoY = AmplifyPanelY + 175f;
        target.DrawImage(AmplifyCrystalImage, AmplifyPanelX + 70f, infoY - 22f, 72f, 52f);
        DrawText(target, "x " + amplifyCrystalCount, AmplifyPanelX + 165f, infoY + 3f, 30f, Ink);
        DrawText(target, "当前 攻击：" + playerAttack + "  生命：" + playerMaxHp, DesignWidth / 2f, infoY + 3f, 28f, Muted);

        // 纵向 5 行。
        for (var i = 0; i < 5; i++)
        {
            var rowY = AmplifyRowTopY + i * AmplifyRowStepY;
            var equipX = AmplifyRowEquipColCenterX;
            var lvX = AmplifyRowLvColCenterX;
            var minusX = equipX - AmplifyRowCtrlGapX;
            var plusX = equipX + AmplifyRowCtrlGapX;

            // 装备大圆。
            target.FillPaint = SlotPaint;
            target.FillCircle(equipX, rowY, AmplifyRowEquipR);
            target.StrokePaint = slotAmplifyLevels[i] > 0 ? InkPaint : MutedPaint;
            target.StrokeWidth = 5f;
            target.StrokeCircle(equipX, rowY, AmplifyRowEquipR);
            var weapon = equippedSlots[i];
            if (weapon != null)
            {
                DrawWeaponIcon(target, weapon, equipX, rowY, weapon.SlotWidth, weapon.SlotHeight);
            }
            else
            {
                DrawText(target, "空", equipX, rowY, 28f, Muted);
            }

            // − / + 按钮（使用参数化半径）。
            DrawAmplifyButton(target, minusX, rowY, "−", slotAmplifyLevels[i] > 0, AmplifyRowCtrlR);
            DrawAmplifyButton(target, plusX, rowY, "+", amplifyCrystalCount > 0, AmplifyRowCtrlR);

            // Lv 小圆。
            target.FillPaint = slotAmplifyLevels[i] > 0 ? PaperPaint : AmplifyLvDisabledPaint;
            target.FillCircle(lvX, rowY, AmplifyRowLvR);
            target.StrokePaint = slotAmplifyLevels[i] > 0 ? InkPaint : MutedPaint;
            target.StrokeWidth = 5f;
            target.StrokeCircle(lvX, rowY, AmplifyRowLvR);
            DrawText(target, "Lv" + slotAmplifyLevels[i], lvX, rowY - 8f, 26f, slotAmplifyLevels[i] > 0 ? Ink : Muted);
            DrawText(target, "+" + slotAmplifyLevels[i] * 10 + "%", lvX, rowY + 20f, 20f, Muted);

            // 武器属性加成提示放在等级右侧，攻击与生命分两行显示。
            var bonusX = lvX + AmplifyRowLvR + 70f;
            var attackBonus = weapon != null ? GetEffectiveAttackBonus(weapon, i) : 10;
            var hpBonus = weapon != null ? GetEffectiveMaxHpBonus(weapon, i) : 50;
            DrawText(target, "攻+" + attackBonus, bonusX, rowY - 14f, 22f, Muted);
            DrawText(target, "血+" + hpBonus, bonusX, rowY + 20f, 22f, Muted);
        }

        DrawText(target, "每个水晶给一个装备栏 +10% 属性（仅已装备生效），点 + 加点、点 − 减点", DesignWidth / 2f, AmplifyPanelY + AmplifyPanelHeight - 50f, 22f, Muted);
    }


    internal static void HandleAmplifyPressed(float x, float y)
    {
        if (IsPanelClosePressed(
                x, y,
                AmplifyPanelX + AmplifyPanelWidth - 50f, AmplifyPanelY + 55f, 40f,
                AmplifyPanelX, AmplifyPanelY, AmplifyPanelWidth, AmplifyPanelHeight))
        {
            CloseAmplify();
            return;
        }

        for (var i = 0; i < 5; i++)
        {
            var rowY = AmplifyRowTopY + i * AmplifyRowStepY;
            var equipX = AmplifyRowEquipColCenterX;
            var minusX = equipX - AmplifyRowCtrlGapX;
            var plusX = equipX + AmplifyRowCtrlGapX;

            if (IsInsideCircle(x, y, minusX, rowY, AmplifyRowCtrlR) && slotAmplifyLevels[i] > 0)
            {
                slotAmplifyLevels[i]--;
                amplifyCrystalCount++;
                RecalculatePlayerStats();
                TrySave();
                return;
            }
            if (IsInsideCircle(x, y, plusX, rowY, AmplifyRowCtrlR) && amplifyCrystalCount > 0)
            {
                slotAmplifyLevels[i]++;
                amplifyCrystalCount--;
                RecalculatePlayerStats();
                TrySave();
                return;
            }

            if (IsInsideCircle(x, y, equipX, rowY, AmplifyRowEquipR) && equippedSlots[i] != null)
            {
                weaponInfoSlot = i;
                return;
            }
        }
    }


    /// <summary>面板关闭图标：与地图返回键同一素材，按 52 尺寸居中绘制。</summary>
    internal static void DrawCloseIcon(Canvas target, float centerX, float centerY)
    {
        const float CloseIconSize = 52f;
        target.DrawImage(MapReturnBtn,
            centerX - CloseIconSize / 2f,
            centerY - CloseIconSize / 2f,
            CloseIconSize,
            CloseIconSize);
    }

    /// <summary>信息框一行：标签左对齐，冒号固定在同一竖线，数值从固定起点左对齐。</summary>
    internal static void DrawProfileInfoRow(Canvas target, string label, string value, float y, float fontSize, Color color)
    {
        DrawTextLeft(target, label, ProfileInfoLabelX, y, fontSize, color);
        DrawTextLeft(target, "：", ProfileInfoColonX, y, fontSize, color);
        DrawTextLeft(target, value, ProfileInfoValueX, y, fontSize, color);
    }


    /// <summary>个人信息面板：形象、昵称等级攻击生命、武器栏、可下滑的 60 格背包。</summary>
    internal static void DrawProfilePanel(Canvas target)
    {
        target.FillPaint = PanelMaskPaint;
        target.FillRectangle(0, 0, DesignWidth, DesignHeight);

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(ProfilePanelX, ProfilePanelY, ProfilePanelWidth, ProfilePanelHeight, 30f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 6f;
        target.StrokeRoundedRectangle(ProfilePanelX, ProfilePanelY, ProfilePanelWidth, ProfilePanelHeight, 30f);

        // 关闭按钮：与地图返回键同一图标，缩小后放在标题带右侧。
        DrawCloseIcon(target, ProfileCloseCenterX, ProfileCloseCenterY);

        // 形象框：主角图片按当前皮肤原图比例等比放入，避免换肤时变形。
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 4f;
        target.StrokeRectangle(ProfilePortraitX, ProfilePortraitY, ProfilePortraitWidth, ProfilePortraitHeight);
        var curAvatar = AvatarList[playerImageIndex];
        DrawImageContain(target, PlayerImage, curAvatar.ImgW, curAvatar.ImgH,
            ProfilePortraitX + ProfilePortraitWidth / 2f,
            ProfilePortraitY + ProfilePortraitHeight / 2f,
            ProfilePortraitWidth - 24f,
            ProfilePortraitHeight - 24f);

        // 信息框：昵称、等级、攻击、生命。
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 4f;
        target.StrokeRectangle(ProfileInfoX, ProfileInfoY, ProfileInfoWidth, ProfileInfoHeight);
        var infoCenterX = ProfileInfoX + ProfileInfoWidth / 2f;

        // 金币与钻石数量移到面板顶部一行；钻石用精确数字，左对齐在图标右侧避免长数字压住图标。
        target.DrawImage(GoldImage, ProfilePanelX + 40f, ProfileHeaderCenterY - 17f, 60f, 34f);
        DrawTextRight(target, FormatNumber(coinCount), ProfilePanelX + 230f, ProfileHeaderCenterY, 30f, Ink);
        target.DrawImage(DiamondImage, ProfilePanelX + 240f, ProfileHeaderCenterY - 17f, 34f, 34f);
        DrawTextLeft(target, diamondCount.ToString(), ProfilePanelX + 282f, ProfileHeaderCenterY, 30f, Ink);

        // 信息框按「标签左对齐 + 冒号同一条竖线 + 数值左对齐」排布，ID 与其它行同字号。
        DrawProfileInfoRow(target, "昵称", PlayerNickname, ProfileNicknameCenterY, 36f, Ink);
        DrawProfileInfoRow(target, "ID", PlayerIdText, ProfileNicknameCenterY + 40f, 34f, Ink);
        DrawProfileInfoRow(target, "等级", PlayerDisplayLevel.ToString(), ProfileNicknameCenterY + 80f, 34f, Ink);
        DrawProfileInfoRow(target, "攻击", playerAttack.ToString(), ProfileNicknameCenterY + 120f, 34f, Ink);
        DrawProfileInfoRow(target, "生命", playerMaxHp.ToString(), ProfileNicknameCenterY + 160f, 34f, Ink);
        DrawInkCenteredText(target, "点击查看详细属性", infoCenterX, ProfileNicknameCenterY + 204f, 24f, Muted);

        // 武器栏：按槽位显示当前装备的武器，可拖动交换、点击查看。
        for (var i = 0; i < ProfileWeaponCentersX.Length; i++)
        {
            var centerX = ProfileWeaponCentersX[i];
            target.FillPaint = SlotPaint;
            target.FillCircle(centerX, ProfileWeaponCenterY, ProfileWeaponRadius);
            target.StrokePaint = MutedPaint;
            target.StrokeWidth = 4f;
            target.StrokeCircle(centerX, ProfileWeaponCenterY, ProfileWeaponRadius);

            var weapon = equippedSlots[i];
            if (weapon is null || (dragActive && dragFromProfile && i == dragSlotIndex))
            {
                continue;
            }

            DrawWeaponIcon(target, weapon, centerX, ProfileWeaponCenterY, weapon.SlotWidth, weapon.SlotHeight);
        }

        // 功能按钮栏：武器栏下方独立一行（4 个圆均匀分布，第一个是增幅）。
        DrawProfileFunctionBar(target);

        // 背包：一行 6 格，共 60 格，超出可视区域时可拖动下滑。
        DrawText(target, "背包", DesignWidth / 2f, ProfileBackpackY - 30f, 30f, Muted);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 4f;
        target.StrokeRoundedRectangle(
            ProfileBackpackX,
            ProfileBackpackY,
            ProfileBackpackWidth,
            ProfileBackpackHeight,
            18f);

        GetBackpackGridOrigin(out var gridX, out var gridY);
        var step = BackpackSlotSize + BackpackSlotGap;

        // 绘制与点击共用同一份背包内容清单，紧凑排列无空隙。
        var backpackItems = GetBackpackItems();

        target.ClipRect(
            ProfileBackpackX + 2f,
            ProfileBackpackY + 2f,
            ProfileBackpackWidth - 4f,
            ProfileBackpackHeight - 4f);
        for (var i = 0; i < BackpackSlotCount; i++)
        {
            var slotX = gridX + i % BackpackColumns * step;
            var slotY = gridY + i / BackpackColumns * step - profileScroll;
            if (slotY + BackpackSlotSize < ProfileBackpackY ||
                slotY > ProfileBackpackY + ProfileBackpackHeight)
            {
                continue;
            }

            target.FillPaint = SlotPaint;
            target.FillRoundedRectangle(slotX, slotY, BackpackSlotSize, BackpackSlotSize, 12f);
            target.StrokePaint = MutedPaint;
            target.StrokeWidth = 3f;
            target.StrokeRoundedRectangle(slotX, slotY, BackpackSlotSize, BackpackSlotSize, 12f);

            // 按清单紧凑填入：kind 0 = 突破水晶，1 = 武器碎片。
            if (i < backpackItems.Count)
            {
                var (kind, count, weapon) = backpackItems[i];
                if (kind == 0)
                {
                    target.DrawImage(CrystalImage, slotX + 15f, slotY + 30f, 80f, 48f);
                    DrawTextRight(
                        target,
                        "x" + count,
                        slotX + BackpackSlotSize - 12f,
                        slotY + BackpackSlotSize - 18f,
                        24f,
                        Ink);
                }
                else if (weapon != null)
                {
                    // 碎片图等比放入格子，居中。
                    float iconSize = BackpackSlotSize * 0.82f;
                    var shardIcon = weapon.ShardIcon;
                    // 用 DrawImage 时保持正方形，拼图块本身就是正方形。
                    target.DrawImage(shardIcon,
                        slotX + (BackpackSlotSize - iconSize) / 2f,
                        slotY + (BackpackSlotSize - iconSize) / 2f,
                        iconSize, iconSize);
                    DrawTextRight(target, "×" + count,
                        slotX + BackpackSlotSize - 12f,
                        slotY + BackpackSlotSize - 18f,
                        24f, Ink);
                }
            }
        }
        // 显式恢复整屏裁剪，避免影响后续滚动条与提示文字。
        target.ClipRect(0f, 0f, DesignWidth, DesignHeight);

        // 背包滚动条。
        if (MaxProfileScroll > 0f)
        {
            var trackX = ProfileBackpackX + ProfileBackpackWidth + 14f;
            var trackY = ProfileBackpackY + 10f;
            var trackHeight = ProfileBackpackHeight - 20f;
            var viewHeight = ProfileBackpackHeight - 40f;
            var thumbHeight = trackHeight * viewHeight / (viewHeight + MaxProfileScroll);
            var thumbY = trackY + (trackHeight - thumbHeight) * profileScroll / MaxProfileScroll;
            target.FillPaint = ProfileScrollTrackPaint;
            target.FillRoundedRectangle(trackX, trackY, 8f, trackHeight, 4f);
            target.FillPaint = MutedPaint;
            target.FillRoundedRectangle(trackX, thumbY, 8f, thumbHeight, 4f);
        }

        DrawText(target, "点击空白处关闭", DesignWidth / 2f, ProfilePanelY + ProfilePanelHeight + 48f, 26f, Muted);
    }


    /// <summary>强化面板：强化前后属性对比、消耗金币、确认按钮与装备背包。</summary>
    internal static void DrawEnhancePanel(Canvas target)
    {
        target.FillPaint = PanelMaskPaint;
        target.FillRectangle(0, 0, DesignWidth, DesignHeight);

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(EnhancePanelX, EnhancePanelY, EnhancePanelWidth, EnhancePanelHeight, 30f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 6f;
        target.StrokeRoundedRectangle(EnhancePanelX, EnhancePanelY, EnhancePanelWidth, EnhancePanelHeight, 30f);

        DrawCloseIcon(target, ProfileCloseCenterX, ProfileCloseCenterY);

        // 顶部 Tab：强化 / 升阶 / 注灵，点击切换。用墨迹居中，保证文字中心与点击区中心重合。
        const float tabFont = 44f;
        DrawInkCenteredText(target, "强化", EnhanceTabCenterX(0), EnhanceTabY, tabFont, enhanceTab == 0 ? Ink : Muted);
        DrawInkCenteredText(target, "升阶", EnhanceTabCenterX(1), EnhanceTabY, tabFont, enhanceTab == 1 ? Ink : Muted);
        DrawInkCenteredText(target, "注灵", EnhanceTabCenterX(2), EnhanceTabY, tabFont, enhanceTab == 2 ? Ink : Muted);

        // 顶部右侧金币余额：图标按数字实际宽度贴在其左侧，避免挡住金币数。
        var coinText = FormatNumber(coinCount);
        const float coinTextRight = 880f;
        var coinIconX = coinTextRight - MeasureTextWidth(target, coinText, 28f) - 14f - 60f;
        target.DrawImage(GoldImage, Math.Max(640f, coinIconX), 176f, 60f, 34f);
        DrawTextRight(target, coinText, coinTextRight, 194f, 28f, Ink);

        var enhanceWeapon = EnhanceSelectedWeapon;

        if (enhanceTab == 0)
        {
            DrawEnhanceTab(target, enhanceWeapon);
        }
        else if (enhanceTab == 1)
        {
            DrawGradeUpTab(target, enhanceWeapon);
        }
        else
        {
            DrawInfusionTab(target, enhanceWeapon);
        }

        // 三个 Tab 共享的武器背包 + 底文字。
        DrawEnhanceBackpack(target, enhanceWeapon);
    }


    /// <summary>强化/升阶/注灵面板共享的装备背包 + 底部提示文字。</summary>
    internal static void DrawEnhanceBackpack(Canvas target, Equipment? enhanceWeapon)
    {
        DrawText(target, "装备背包", DesignWidth / 2f, EnhanceBackpackY - 34f, 30f, Muted);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 4f;
        target.StrokeRoundedRectangle(
            EnhanceBackpackX,
            EnhanceBackpackY,
            EnhanceBackpackWidth,
            EnhanceBackpackHeight,
            18f);

        const float slotPadTop = 20f;
        float slotTop = EnhanceBackpackY + slotPadTop;
        float slotBot = EnhanceBackpackY + EnhanceBackpackHeight - slotPadTop;

        var enhanceGridWeapons = GetEnhanceWeaponList();
        for (var i = 0; i < enhanceGridWeapons.Count; i++)
        {
            GetEnhanceGridSlot(i, out var slotX, out var slotY);
            if (slotY + EnhanceSlotSize < slotTop || slotY > slotBot) continue;

            var isSelected = enhanceGridWeapons[i] == enhanceWeapon;
            target.FillPaint = SlotPaint;
            target.FillRoundedRectangle(slotX, slotY, EnhanceSlotSize, EnhanceSlotSize, 12f);
            target.StrokePaint = isSelected ? InkPaint : MutedPaint;
            target.StrokeWidth = isSelected ? 5f : 3f;
            target.StrokeRoundedRectangle(slotX, slotY, EnhanceSlotSize, EnhanceSlotSize, 12f);

            var weapon = enhanceGridWeapons[i];
            float iconW = EnhanceSlotSize * 0.78f;
            float iconH = iconW * weapon.SlotHeight / weapon.SlotWidth;
            if (iconH > EnhanceSlotSize * 0.7f)
            {
                iconH = EnhanceSlotSize * 0.7f;
                iconW = iconH * weapon.SlotWidth / weapon.SlotHeight;
            }
            DrawWeaponIcon(target, weapon, slotX + EnhanceSlotSize / 2f, slotY + EnhanceSlotSize / 2f, iconW, iconH, useBackpackIcon: true);
            DrawTextRight(target, "Lv." + weapon.EnhanceLevel,
                slotX + EnhanceSlotSize - 10f, slotY + EnhanceSlotSize - 16f, 24f, Ink);
        }

        DrawText(target, phase == Phase.EnhanceGuide
                ? "将新手剑强化到 " + EnhanceGuideLevel + " 级"
                : "点击空白处关闭",
            DesignWidth / 2f,
            EnhancePanelY + EnhancePanelHeight + 48f,
            phase == Phase.EnhanceGuide ? 32f : 26f,
            phase == Phase.EnhanceGuide ? Ink : Muted);
    }


    /// <summary>Tab=1：升阶面板（与强化 Tab 同款左/中箭/右框布局 + 碎片消耗 + 升阶按钮）。</summary>
    internal static void DrawGradeUpTab(Canvas target, Equipment? w)
    {
        DrawGradeBox(target, EnhanceBeforeX, w);
        target.DrawImage(
            EnhanceArrowImage,
            EnhanceArrowCenterX - EnhanceArrowWidth / 2f,
            EnhanceArrowCenterY - EnhanceArrowHeight / 2f,
            EnhanceArrowWidth,
            EnhanceArrowHeight);
        DrawGradeBox(target, EnhanceAfterX, w, next: true);

        // 消耗碎片提示。
        float costCenterY = EnhanceCostCenterY;
        if (w == null)
        {
            DrawText(target, "消耗碎片 0", DesignWidth / 2f, costCenterY, 34f, Muted);
        }
        else
        {
            var cost = GetGradeUpCost(w.Grade);
            var has = weaponShardCounts.TryGetValue(w.Id, out var n) ? n : 0;
            var ok = has >= cost;
            DrawText(target, $"消耗 {cost} 碎片", DesignWidth / 2f, costCenterY, 34f, ok ? InkPaint.Color : Color.FromArgb(255, 200, 80, 80));
            DrawText(target, $"持有 {has}", DesignWidth / 2f, costCenterY + 40f, 26f, Muted);
        }

        // 升阶按钮（单按钮，不分栏）。
        const float btnW = 280f;
        const float btnH = EnhanceTabMainBtnHeight;
        float btnX = (DesignWidth - btnW) / 2f;
        float btnY = EnhanceConfirmY;
        var canUp = CanGradeUp(w);
        // 与「快速注灵」同款：白底 + 描边，可用时墨色、不可用时灰色。
        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(btnX, btnY, btnW, btnH, 18f);
        target.StrokePaint = canUp ? InkPaint : MutedPaint;
        target.StrokeWidth = 4f;
        target.StrokeRoundedRectangle(btnX, btnY, btnW, btnH, 18f);
        DrawInkCenteredText(target, "升阶", btnX + btnW / 2f, btnY + btnH / 2f, 38f, canUp ? Ink : Muted);
    }

    /// <summary>注灵进度条显示值：动画期间按时间插值，结束后回到真实百分比。</summary>
    internal static float GetInfusionDisplayPercent(int grade, float actual)
    {
        if (grade != infusionAnimGrade)
        {
            return actual;
        }

        var elapsed = Environment.TickCount64 - infusionAnimStartMs;
        if (elapsed >= InfusionAnimDurationMs)
        {
            return actual;
        }

        var t = Math.Clamp(elapsed / (float)InfusionAnimDurationMs, 0f, 1f);
        return infusionAnimFrom + (infusionAnimTo - infusionAnimFrom) * t;
    }

    /// <summary>Tab=2：注灵面板。自动作用最小未满阶，列表只展示进度，不能手动选阶。</summary>
    internal static void DrawInfusionTab(Canvas target, Equipment? w)
    {
        DrawGradeBox(target, EnhanceBeforeX, w);

        // 注灵页没有中间箭头，右侧三栏整体向左加宽，缩小与武器框之间的空隙。
        const float infusionGap = 120f;
        float rightX = EnhanceBeforeX + EnhanceBoxWidth + infusionGap;
        float rightWidth = EnhanceAfterX + EnhanceBoxWidth - rightX;
        float rightCenterX = rightX + rightWidth / 2f;
        if (w == null || w.Grade <= 0)
        {
            target.StrokePaint = InkPaint;
            target.StrokeWidth = 4f;
            target.StrokeRectangle(rightX, EnhanceBoxY, rightWidth, EnhanceBoxHeight);
            DrawText(target, w == null ? "选择武器" : "0 阶不可注灵",
                rightCenterX, EnhanceBoxY + 145f, 30f, Muted);
            if (w != null)
            {
                DrawText(target, "升至 1 阶后开放", rightCenterX, EnhanceBoxY + 195f, 26f, Muted);
            }
        }
        else
        {
            // 最多展示 3 阶；高阶装备围绕当前自动注灵目标显示，全部注满时显示最后 3 阶。
            int targetGrade = Math.Min(w.InfusionLevel + 1, w.Grade);
            int desiredFirst = w.Grade <= 3
                ? 1
                : Math.Clamp(targetGrade - 1, 1, w.Grade - 2);

            // 三行铺满整个框高，去掉下方空白。
            const float rowGap = 16f;
            float rowHeight = (EnhanceBoxHeight - rowGap * 2f) / 3f;
            float rowStep = rowHeight + rowGap;
            long nowMs = Environment.TickCount64;

            // 行窗口滚动：进度条涨满后才把窗口上滚一阶，从下方滚入，避免直接跳变。
            bool barAnimating = infusionAnimGrade >= 0 && nowMs - infusionAnimStartMs < InfusionAnimDurationMs;
            if (infusionRowWeaponId != w.Id)
            {
                // 切换武器时直接落到目标窗口，不播动画。
                infusionRowWeaponId = w.Id;
                infusionRowFirstGrade = desiredFirst;
                infusionRowScrollStartMs = 0L;
            }
            else if (infusionRowFirstGrade != desiredFirst &&
                     (!barAnimating || desiredFirst < infusionRowFirstGrade))
            {
                infusionRowFirstGrade = desiredFirst;
                infusionRowScrollStartMs = nowMs;
            }

            int firstGrade = infusionRowFirstGrade;
            int lastGrade = Math.Min(w.Grade, firstGrade + 2);

            float rowOffset = 0f;
            if (infusionRowScrollStartMs > 0)
            {
                var elapsedScroll = nowMs - infusionRowScrollStartMs;
                if (elapsedScroll < InfusionRowAnimDurationMs)
                {
                    var scrollT = Math.Clamp(elapsedScroll / (float)InfusionRowAnimDurationMs, 0f, 1f);
                    rowOffset = rowStep * (1f - scrollT);
                }
                else
                {
                    infusionRowScrollStartMs = 0L;
                }
            }

            var row = 0;
            for (var grade = firstGrade; grade <= lastGrade; grade++, row++)
            {
                float rowY = EnhanceBoxY + row * rowStep + rowOffset;
                float percent = grade <= w.InfusionLevel
                    ? 100f
                    : grade == w.InfusionLevel + 1 ? w.InfusionPercent : 0f;
                percent = GetInfusionDisplayPercent(grade, percent);
                bool isTarget = w.InfusionLevel < w.Grade && grade == targetGrade;
                // 进度条：底色为白，按百分比填充浅灰进度，文字覆盖在进度条上。
                target.FillPaint = PaperPaint;
                target.FillRoundedRectangle(rightX, rowY, rightWidth, rowHeight, 14f);
                var ratio = Math.Clamp(percent / 100f, 0f, 1f);
                if (ratio > 0f)
                {
                    target.FillPaint = isTarget
                        ? SlotPaint
                        : InfusionBarPaint;
                    target.FillRoundedRectangle(rightX, rowY, rightWidth * ratio, rowHeight, 14f);
                }
                target.StrokePaint = isTarget ? InkPaint : MutedPaint;
                target.StrokeWidth = isTarget ? 4f : 3f;
                target.StrokeRoundedRectangle(rightX, rowY, rightWidth, rowHeight, 14f);
                DrawInkCenteredText(target, $"{grade}阶  {percent:0.0}%",
                    rightCenterX, rowY + rowHeight / 2f, 34f, isTarget ? Ink : Muted);
            }

            // 滚动过程中最下面一行会溢出框外，用面板底色盖掉，保持边框干净。
            if (rowOffset > 0.5f)
            {
                target.FillPaint = PaperPaint;
                target.FillRectangle(rightX - 6f, EnhanceBoxY + EnhanceBoxHeight - 2f,
                    rightWidth + 12f, rowOffset + 10f);
            }
        }

        var has = w != null && weaponShardCounts.TryGetValue(w.Id, out var n) ? n : 0;
        var isFull = w != null && w.Grade > 0 && w.InfusionLevel >= w.Grade;
        if (isFull)
        {
            DrawText(target, "当前品阶已全部注灵", DesignWidth / 2f, EnhanceCostCenterY, 30f, Muted);
        }
        else
        {
            var costColor = w == null
                ? Muted
                : has >= InfusionCost ? InkPaint.Color : Color.FromArgb(255, 200, 80, 80);
            DrawText(target, $"消耗 {InfusionCost} 碎片", DesignWidth / 2f, EnhanceCostCenterY, 34f, costColor);
        }
        DrawText(target, $"持有 {has}", DesignWidth / 2f, EnhanceCostCenterY + 40f, 26f, Muted);

        // 注灵 + 快速注灵并排：快速注灵连续注灵到当前阶满 100%。
        const float btnW = InfusionBtnWidth;
        const float btnH = EnhanceTabMainBtnHeight;
        const float btnGap = InfusionBtnGap;
        float totalBtnW = btnW * 2f + btnGap;
        float leftBtnX = (DesignWidth - totalBtnW) / 2f;
        float btnY = EnhanceConfirmY;
        var canInfuse = CanInfuse(w);

        // 注灵主按钮也改成白底描边，与「快速注灵」统一。
        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(leftBtnX, btnY, btnW, btnH, 18f);
        target.StrokePaint = canInfuse ? InkPaint : MutedPaint;
        target.StrokeWidth = 4f;
        target.StrokeRoundedRectangle(leftBtnX, btnY, btnW, btnH, 18f);
        DrawInkCenteredText(target, isFull ? "已注满" : "注灵",
            leftBtnX + btnW / 2f, btnY + btnH / 2f, 38f, canInfuse ? Ink : Muted);

        float rapidX = leftBtnX + btnW + btnGap;
        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(rapidX, btnY, btnW, btnH, 18f);
        target.StrokePaint = canInfuse ? InkPaint : MutedPaint;
        target.StrokeWidth = 4f;
        target.StrokeRoundedRectangle(rapidX, btnY, btnW, btnH, 18f);
        DrawInkCenteredText(target, "快速注灵",
            rapidX + btnW / 2f, btnY + btnH / 2f, 34f, canInfuse ? Ink : Muted);
    }


    // —— 邮件面板 ——

    internal static void OpenMail()
    {
        settingsOpen = false;
        mailOpen = true;
        mailScrollOffset = 0f;
        mailDragging = false;
    }

    internal static void CloseMail()
    {
        mailOpen = false;
        mailDragging = false;
    }

    /// <summary>邮件列表滚动范围：内容不足一屏时固定为 0。</summary>
    internal static float ClampMailScroll(float offset)
    {
        var step = MailRowHeight + MailRowGap;
        var total = mails.Count * step - MailRowGap;
        var visible = MailVisibleRows * step - MailRowGap;
        var minOffset = Math.Min(0f, visible - total);
        return Math.Clamp(offset, minOffset, 0f);
    }

    internal static int GetMailIndexAt(float y)
    {
        var step = MailRowHeight + MailRowGap;
        for (var i = 0; i < mails.Count; i++)
        {
            var rowTop = MailRowsTop + i * step + mailScrollOffset;
            if (y >= rowTop && y <= rowTop + MailRowHeight)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>邮件面板点击：关闭、一键领取、单封领取，列表区域按住可拖动滚动。</summary>
    internal static void HandleMailPressed(Canvas target, PointerEventArgs e, float x, float y)
    {
        if (IsPanelClosePressed(
                x, y,
                MailCloseCenterX, MailCloseCenterY, ProfileCloseHitRadius,
                MailPanelX, MailPanelY, MailPanelWidth, MailPanelHeight))
        {
            CloseMail();
            TrySave();
            return;
        }

        var claimAllX = MailPanelX + MailPanelWidth / 2f - MailClaimAllButtonWidth / 2f;
        if (x >= claimAllX && x <= claimAllX + MailClaimAllButtonWidth &&
            y >= MailClaimAllButtonY && y <= MailClaimAllButtonY + MailClaimAllButtonHeight)
        {
            MailSystem.ClaimAll();
            return;
        }

        var index = GetMailIndexAt(y);
        if (index < 0)
        {
            return;
        }

        var rowTop = MailRowsTop + index * (MailRowHeight + MailRowGap) + mailScrollOffset;
        var buttonX = MailRowX + MailRowWidth - MailClaimButtonWidth - 24f;
        var buttonY = rowTop + (MailRowHeight - MailClaimButtonHeight) / 2f;
        if (x >= buttonX && x <= buttonX + MailClaimButtonWidth &&
            y >= buttonY && y <= buttonY + MailClaimButtonHeight)
        {
            MailSystem.Claim(mails[index]);
            return;
        }

        mailDragging = true;
        mailDragStartY = y;
        mailDragLastY = y;
        target.CapturePointer(e.PointerButtons);
    }

    internal static void DrawMailPanel(Canvas target)
    {
        target.FillPaint = DialogMaskPaint;
        target.FillRectangle(0f, 0f, DesignWidth, DesignHeight);

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(MailPanelX, MailPanelY, MailPanelWidth, MailPanelHeight, 30f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 6f;
        target.StrokeRoundedRectangle(MailPanelX, MailPanelY, MailPanelWidth, MailPanelHeight, 30f);

        var centerX = MailPanelX + MailPanelWidth / 2f;
        DrawInkCenteredText(target, "邮件", centerX, MailPanelY + 66f, 46f, Ink);
        DrawCloseIcon(target, MailCloseCenterX, MailCloseCenterY);

        var unclaimed = MailSystem.UnclaimedCount();
        DrawInkCenteredText(target, unclaimed > 0 ? $"未领取 {unclaimed} 封" : "没有待领取的邮件",
            centerX, MailPanelY + 108f, 24f, Muted);

        if (mails.Count == 0)
        {
            DrawInkCenteredText(target, "暂无邮件", centerX, MailRowsTop + 300f, 30f, Muted);
        }

        var step = MailRowHeight + MailRowGap;
        var listBottom = MailRowsTop + MailVisibleRows * step - MailRowGap;
        for (var i = 0; i < mails.Count; i++)
        {
            var rowTop = MailRowsTop + i * step + mailScrollOffset;
            // 只绘制完整落在列表区内的行，避免滚出面板边框。
            if (rowTop < MailRowsTop - 0.5f || rowTop + MailRowHeight > listBottom + 0.5f)
            {
                continue;
            }
            DrawMailRow(target, mails[i], rowTop);
        }

        var claimAllX = centerX - MailClaimAllButtonWidth / 2f;
        target.FillPaint = unclaimed > 0 ? InkPaint : DisabledButtonPaint;
        target.FillRoundedRectangle(claimAllX, MailClaimAllButtonY, MailClaimAllButtonWidth,
            MailClaimAllButtonHeight, 16f);
        DrawInkCenteredText(target, "一键领取", centerX,
            MailClaimAllButtonY + MailClaimAllButtonHeight / 2f, 34f, PaperPaint.Color);

        DrawInkCenteredText(target, "点击空白处关闭", centerX,
            MailPanelY + MailPanelHeight - 34f, 24f, Muted);
    }

    internal static void DrawMailRow(Canvas target, Mail mail, float rowTop)
    {
        target.FillPaint = mail.Claimed
            ? MailRowClaimedPaint
            : MailRowUnclaimedPaint;
        target.FillRoundedRectangle(MailRowX, rowTop, MailRowWidth, MailRowHeight, 20f);
        target.StrokePaint = mail.Claimed ? MutedPaint : InkPaint;
        target.StrokeWidth = 4f;
        target.StrokeRoundedRectangle(MailRowX, rowTop, MailRowWidth, MailRowHeight, 20f);

        var textColor = mail.Claimed ? Muted : Ink;
        DrawTextLeft(target, mail.Title, MailRowX + 28f, rowTop + 46f, 32f, textColor);
        // 时间右对齐到领取按钮左侧，避免和按钮重叠。
        DrawTextRight(target, mail.TimeText, MailRowX + MailRowWidth - MailClaimButtonWidth - 56f,
            rowTop + 44f, 22f, Muted);
        DrawTextLeft(target, MailSystem.RewardText(mail), MailRowX + 28f, rowTop + 164f, 24f, textColor);

        var buttonX = MailRowX + MailRowWidth - MailClaimButtonWidth - 24f;
        var buttonY = rowTop + (MailRowHeight - MailClaimButtonHeight) / 2f;
        target.FillPaint = mail.Claimed ? DisabledButtonPaint : InkPaint;
        target.FillRoundedRectangle(buttonX, buttonY, MailClaimButtonWidth, MailClaimButtonHeight, 14f);
        DrawInkCenteredText(target, mail.Claimed ? "已领取" : "领取",
            buttonX + MailClaimButtonWidth / 2f, buttonY + MailClaimButtonHeight / 2f, 30f, PaperPaint.Color);
    }


    // —— 兑换码弹窗（设置面板内打开） ——

    // 兑换码输入框浮层，关闭弹窗时销毁。
    internal static Input? redeemInput;

    internal static void OpenRedeemPopup()
    {
        redeemPopupOpen = true;
        redeemMessage = "";
        redeemMessageIsError = false;
        redeemInput?.Destroy();
        redeemInput = null;
        try
        {
            var input = new Input()
                .Text("")
                .FontSize(34)
                .TextColor(Ink)
                // 原生输入框没有内边距，收窄控件宽度让文字与边框留出间距。
                .Size(RedeemInputWidth - 48f, RedeemInputHeight)
                .ZIndex(2)
                .Center()
                .RelativeOffset(0f, RedeemInputY + RedeemInputHeight / 2f - DesignHeight / 2f);
            input.OnInputTextChanged += (_, _) =>
            {
                var text = input.Text ?? "";
                if (text.Length > RedeemCodeMaxLength)
                {
                    input.Text = text[..RedeemCodeMaxLength];
                }
            };
            input.AddToRoot();
            redeemInput = input;
        }
        catch (Exception ex)
        {
            Game.Logger.LogWarning("创建兑换码输入框失败: " + ex.Message);
        }
    }

    internal static void CloseRedeemPopup()
    {
        redeemPopupOpen = false;
        redeemInput?.Destroy();
        redeemInput = null;
    }

    internal static void HandleRedeemPopupPressed(float x, float y)
    {
        // 输入框区域交给 Input 控件本身处理。
        if (x >= RedeemInputX && x <= RedeemInputX + RedeemInputWidth &&
            y >= RedeemInputY && y <= RedeemInputY + RedeemInputHeight)
        {
            return;
        }

        var cancelX = RedeemPopupX + 90f;
        var confirmX = RedeemPopupX + RedeemPopupWidth - 90f - NicknameButtonWidth;
        if (y >= RedeemButtonY && y <= RedeemButtonY + NicknameButtonHeight)
        {
            if (x >= cancelX && x <= cancelX + NicknameButtonWidth)
            {
                CloseRedeemPopup();
                return;
            }
            if (x >= confirmX && x <= confirmX + NicknameButtonWidth)
            {
                redeemMessage = MailSystem.Redeem(redeemInput?.Text, out var isError);
                redeemMessageIsError = isError;
                return;
            }
        }

        if (x < RedeemPopupX || x > RedeemPopupX + RedeemPopupWidth ||
            y < RedeemPopupY || y > RedeemPopupY + RedeemPopupHeight)
        {
            CloseRedeemPopup();
        }
    }

    internal static void DrawRedeemPopup(Canvas target)
    {
        target.FillPaint = DialogMaskPaint;
        target.FillRectangle(0f, 0f, DesignWidth, DesignHeight);

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(RedeemPopupX, RedeemPopupY, RedeemPopupWidth, RedeemPopupHeight, 28f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 6f;
        target.StrokeRoundedRectangle(RedeemPopupX, RedeemPopupY, RedeemPopupWidth, RedeemPopupHeight, 28f);

        var centerX = RedeemPopupX + RedeemPopupWidth / 2f;
        DrawInkCenteredText(target, "兑换码", centerX, RedeemPopupY + 62f, 40f, Ink);

        // 输入框底框（Input 浮层压在其上）。
        target.StrokePaint = MutedPaint;
        target.StrokeWidth = 4f;
        target.StrokeRoundedRectangle(RedeemInputX, RedeemInputY, RedeemInputWidth, RedeemInputHeight, 12f);

        if (!string.IsNullOrEmpty(redeemMessage))
        {
            DrawInkCenteredText(target, redeemMessage, centerX, RedeemPopupY + 250f, 28f,
                redeemMessageIsError ? Color.FromArgb(255, 200, 80, 80) : Ink);
        }

        DrawRedeemPopupButton(target, RedeemPopupX + 90f, "取消");
        DrawRedeemPopupButton(target, RedeemPopupX + RedeemPopupWidth - 90f - NicknameButtonWidth, "确定");

        DrawInkCenteredText(target, "兑换成功后奖励会发送到邮件", centerX,
            RedeemPopupY + RedeemPopupHeight - 34f, 24f, Muted);
    }

    internal static void DrawRedeemPopupButton(Canvas target, float x, string text)
    {
        target.FillPaint = InkPaint;
        target.FillRoundedRectangle(x, RedeemButtonY, NicknameButtonWidth, NicknameButtonHeight, 16f);
        DrawInkCenteredText(target, text, x + NicknameButtonWidth / 2f,
            RedeemButtonY + NicknameButtonHeight / 2f, 34f, PaperPaint.Color);
    }


    // —— 升级独立弹层 ——
    // 纵向分布（面板 Y=120, H=1700, 底=1820）：
    //   标题(250) → 主角形象(330-810) → Lv(880)
    //   → 属性并排(950-1270) → 消耗(1380) → 确认按钮(1480-1576)
    //   底部留 244f 呼吸，顶部标题距顶 130f 不挤


    internal static void DrawLevelUpPanel(Canvas target)
    {
        // 背景遮罩。
        target.FillPaint = DialogMaskPaint;
        target.FillRectangle(0, 0, DesignWidth, DesignHeight);

        // 面板。
        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(LevelUpPanelX, LevelUpPanelY, LevelUpPanelWidth, LevelUpPanelHeight, 30f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 6f;
        target.StrokeRoundedRectangle(LevelUpPanelX, LevelUpPanelY, LevelUpPanelWidth, LevelUpPanelHeight, 30f);

        // 标题 + 关闭 ×（用墨迹实测居中，任意分辨率严格居中，不依赖行盒换算）。
        float panelCx = LevelUpPanelX + LevelUpPanelWidth / 2f;
        DrawInkCenteredText(target, "角色升级", panelCx, LevelUpTitleY, 44f, Ink);
        DrawCloseIcon(target, LevelUpPanelCloseCenterX, LevelUpPanelCloseCenterY);

        // 主角形象：按当前皮肤原图比例等比 contain 绘制，绝不拉长变形。
        var avatar = AvatarList[playerImageIndex];
        float avatarCenterY = LevelUpAvatarTop + LevelUpAvatarH / 2f;
        DrawImageContain(target, PlayerImage, avatar.ImgW, avatar.ImgH,
            panelCx, avatarCenterY, LevelUpAvatarW, LevelUpAvatarH);

        // Lv 标签（紧贴主角下方，显示主角等级=升级次数+1，初始 1）。
        DrawInkCenteredText(target, $"Lv.{PlayerDisplayLevel}", panelCx, LevelUpLvLabelY, 40f, Ink);

        // 当前属性框（左）。
        float curX = LevelUpStatLeftX;
        float curY = LevelUpStatTop;
        float curCx = curX + LevelUpStatW / 2f;
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 4f;
        target.StrokeRoundedRectangle(curX, curY, LevelUpStatW, LevelUpStatH, 20f);
        // 框内 4 行围绕框中心（curY+180）均匀分布：+70/+150/+220/+290，组中心=180。
        DrawInkCenteredText(target, "当前属性", curCx, curY + 70f, 30f, Muted);
        DrawInkCenteredText(target, $"攻击 {playerAttack}", curCx, curY + 150f, 40f, Ink);
        DrawInkCenteredText(target, $"生命 {playerMaxHp}", curCx, curY + 220f, 40f, Ink);
        DrawInkCenteredText(target, $"加成 +{LevelUpCrystalsSpent * 10}%", curCx, curY + 290f, 28f, Muted);

        // 升级后属性框（右）。
        int nextLevel = playerUpgradeLevel + 1;
        float curMult = LevelBonusMultiplier;
        float nextMult = 1f + TotalLevelUpCrystalsSpent(nextLevel) * 0.1f;
        float baseAttack = curMult > 0f ? playerAttack / curMult : playerAttack;
        float baseMaxHp = curMult > 0f ? playerMaxHp / curMult : playerMaxHp;
        int nextAttack = (int)Math.Round(baseAttack * nextMult);
        int nextMaxHp = (int)Math.Round(baseMaxHp * nextMult);

        float nX = LevelUpStatRightX;
        float nCx = nX + LevelUpStatW / 2f;
        target.StrokeRoundedRectangle(nX, curY, LevelUpStatW, LevelUpStatH, 20f);
        DrawInkCenteredText(target, "升级后", nCx, curY + 70f, 30f, Muted);
        DrawInkCenteredText(target, $"攻击 {nextAttack}", nCx, curY + 150f, 40f, Ink);
        DrawInkCenteredText(target, $"生命 {nextMaxHp}", nCx, curY + 220f, 40f, Ink);
        DrawInkCenteredText(target, $"加成 +{TotalLevelUpCrystalsSpent(nextLevel) * 10}%", nCx, curY + 290f, 28f, Muted);

        // 两框中间箭头（与强化/升阶界面同款 EnhanceArrowImage，等比缩放嵌入间隙）。
        float boxCenterY = curY + LevelUpStatH / 2f;
        float arrowCx = (curX + LevelUpStatW + nX) / 2f;
        const float arrowW = 100f;
        const float arrowH = arrowW * 96f / 150f; // 与原 EnhanceArrowImage 150:96 同比例
        target.DrawImage(EnhanceArrowImage, arrowCx - arrowW / 2f, boxCenterY - arrowH / 2f, arrowW, arrowH);

        // 消耗突破水晶 + 持有量（紧贴按钮上方 100f，水平居中）。
        var cost = GetLevelUpCost();
        var ok = CanLevelUp();
        DrawInkCenteredText(
            target,
            $"消耗 {cost} 突破水晶   持有 {crystalCount}",
            panelCx,
            LevelUpConfirmY - 100f,
            32f,
            ok ? InkPaint.Color : Color.FromArgb(255, 200, 80, 80));

        // 确认按钮（文字用墨迹居中，去掉 +2f 经验偏移）。
        target.FillPaint = ok ? InkPaint : DisabledFlatPaint;
        target.FillRoundedRectangle(LevelUpConfirmX, LevelUpConfirmY, LevelUpConfirmW, LevelUpConfirmH, 18f);
        DrawInkCenteredText(target, "升级",
            LevelUpConfirmX + LevelUpConfirmW / 2f,
            LevelUpConfirmY + LevelUpConfirmH / 2f,
            38f, PaperPaint.Color);
    }


    /// <summary>升阶面板的武器品阶+属性框：与 DrawEnhanceBox 同款布局/尺寸。next=false=当前，next=true=升阶后。</summary>
    internal static void DrawGradeBox(Canvas target, float leftX, Equipment? w, bool next = false)
    {
        const float boxW = EnhanceBoxWidth;  // 260
        const float boxH = EnhanceBoxHeight; // 330
        float boxX = leftX;
        float boxY = EnhanceBoxY;

        target.StrokePaint = InkPaint;
        target.StrokeWidth = 4f;
        target.StrokeRectangle(boxX, boxY, boxW, boxH);

        if (w == null)
        {
            DrawInkCenteredText(target, "选择武器", boxX + boxW / 2f, boxY + boxH / 2f, 30f, Muted);
            return;
        }

        float cx = boxX + boxW / 2f;
        // 品阶标签：与 DrawEnhanceBox 的 "Lv.X" 完全同位（boxY+38f，28f Muted）。
        int g = next ? w.Grade + 1 : w.Grade;
        DrawText(target, $"{g} 阶", cx, boxY + 38f, 28f, Muted);
        // 武器图标：与 DrawEnhanceBox 同尺寸、同位置（width=200f, centerY=boxY+170f）。
        float width = 200f;
        float height = width * w.SlotHeight / w.SlotWidth;
        if (height > boxH - 120f) { height = boxH - 120f; width = height * w.SlotWidth / w.SlotHeight; }
        DrawWeaponIcon(target, w, cx, boxY + 170f, width, height);
        // 攻击/生命：与 DrawEnhanceBox 同款框外底部（boxH+40f / +84f, 30f Ink）。
        float mult = w.GetGradeMultiplier(g);
        DrawText(target, $"攻击 +{w.AttackBonus * (w.EnhanceLevel + 1) * mult:0}", cx, boxY + boxH + 40f, 30f, Ink);
        DrawText(target, $"生命 +{w.MaxHpBonus * (w.EnhanceLevel + 1) * mult:0}", cx, boxY + boxH + 84f, 30f, Ink);
        DrawText(target, $"加成 +{(mult - 1f) * 100f:0.#}%", cx, boxY + boxH + 126f, 26f, Muted);
    }


    /// <summary>Tab=0：原有强化面板内容（前后属性对比 / 金币消耗 / 主按钮 / 倍率）。</summary>
    internal static void DrawEnhanceTab(Canvas target, Equipment? enhanceWeapon)
    {
        var enhanceLevel = enhanceWeapon?.EnhanceLevel ?? 0;
        DrawEnhanceBox(target, EnhanceBeforeX, enhanceWeapon, enhanceLevel);
        target.DrawImage(
            EnhanceArrowImage,
            EnhanceArrowCenterX - EnhanceArrowWidth / 2f,
            EnhanceArrowCenterY - EnhanceArrowHeight / 2f,
            EnhanceArrowWidth,
            EnhanceArrowHeight);
        // 右边框：按当前倍率展示强化后等级；金币不足时也预览下一级，保证前后有对比。
        var mult = CanShowBatchButtons ? enhanceSelectedMultiplier : 1;
        var maxN = mult <= 0 ? int.MaxValue : mult;
        var (actualCount, totalCost) = enhanceWeapon != null ? CalcEnhanceBatch(enhanceWeapon, maxN) : (0, 0L);
        var previewCount = enhanceWeapon != null ? Math.Max(1, actualCount) : 0;
        DrawEnhanceBox(target, EnhanceAfterX, enhanceWeapon, enhanceLevel + previewCount);

        // 复用上面已算好的批量结果，避免同一帧对同一武器重复计算（MAX 档为 O(n²)）。
        DrawEnhanceCostText(target, actualCount, totalCost);

        DrawEnhanceMainButton(target);
        // 竖列倍率选项：仅用户点过右半展开、且允许展开时才绘制。
        if (enhanceMultiplierExpanded && CanShowBatchButtons)
        {
            DrawEnhanceSideBatchButtons(target);
        }
    }


    /// <summary>强化面板背包格子的左上角坐标（带滚动偏移）。</summary>
    internal static void GetEnhanceGridSlot(int index, out float x, out float y)
    {
        var gridWidth = EnhanceBackpackColumns * EnhanceSlotSize +
                        (EnhanceBackpackColumns - 1) * EnhanceSlotGap;
        var gridX = EnhanceBackpackX + (EnhanceBackpackWidth - gridWidth) / 2f;
        const float gridTopPad = 20f;
        var step = EnhanceSlotSize + EnhanceSlotGap;
        x = gridX + index % EnhanceBackpackColumns * step;
        y = EnhanceBackpackY + gridTopPad + index / EnhanceBackpackColumns * step + enhanceBackpackScrollOffset;
    }


    internal static float EnhanceGridTotalHeight(int weaponCount)
    {
        if (weaponCount <= 0) return 0;
        int rows = (weaponCount + EnhanceBackpackColumns - 1) / EnhanceBackpackColumns;
        return rows * EnhanceSlotSize + (rows - 1) * EnhanceSlotGap;
    }


    /// <summary>
    /// 强化面板的「消耗金币」文字：根据当前倍率动态计算实际能升几级 + 总消耗。
    /// 单级时等同于"消耗金币 xxx"；批量时显示"强化 x 级  消耗 y 金币"。
    /// 引导挖洞时也要重绘一次。
    /// 传入 batchActual/batchCost 时直接复用调用方已算好的批量结果，不再重复计算。
    /// </summary>
    internal static void DrawEnhanceCostText(Canvas target, int? batchActual = null, long? batchCost = null)
    {
        var weapon = EnhanceSelectedWeapon;
        var mult = CanShowBatchButtons ? enhanceSelectedMultiplier : 1;
        if (weapon is null)
        {
            DrawText(target, "消耗金币 0", DesignWidth / 2f, EnhanceCostCenterY, 34f, Muted);
            return;
        }
        int actual;
        long totalCost;
        if (batchActual.HasValue && batchCost.HasValue)
        {
            actual = batchActual.Value;
            totalCost = batchCost.Value;
        }
        else
        {
            var maxN = mult <= 0 ? int.MaxValue : mult;
            (actual, totalCost) = CalcEnhanceBatch(weapon, maxN);
        }
        if (actual <= 0)
        {
            // 金币连一级都不够：右侧仍预览下一级，这里明确提示所需金币。
            var nextCost = GetCostForLevel(weapon.EnhanceLevel);
            DrawText(
                target,
                "金币不足（下一级需 " + FormatNumber(nextCost) + " 金币）",
                DesignWidth / 2f,
                EnhanceCostCenterY,
                30f,
                Color.FromArgb(255, 200, 80, 80));
            return;
        }
        string label = mult == 1
            ? "消耗金币 " + FormatNumber(totalCost)
            : "强化 " + actual + " 级  消耗 " + FormatNumber(totalCost) + " 金币";
        DrawText(target, label, DesignWidth / 2f, EnhanceCostCenterY, 30f, Ink);
    }


    /// <summary>主按钮：左半「强化」70%、右半当前倍率 30%，竖线分隔。</summary>
    internal static void DrawEnhanceMainButton(Canvas target)
    {
        var weapon = EnhanceSelectedWeapon;
        var displayMult = CanShowBatchButtons ? enhanceSelectedMultiplier : 1;
        string multLabel = displayMult == 0 ? "MAX" : "x" + displayMult;

        // 只要选中了武器，按钮就亮着可点；金币够不够由红框文字实时提示实际效果。
        var hasWeapon = weapon != null;
        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(
            EnhanceConfirmX, EnhanceConfirmY, EnhanceConfirmWidth, EnhanceConfirmHeight, 14f);
        target.StrokePaint = hasWeapon ? InkPaint : MutedPaint;
        target.StrokeWidth = 4f;
        target.StrokeRoundedRectangle(
            EnhanceConfirmX, EnhanceConfirmY, EnhanceConfirmWidth, EnhanceConfirmHeight, 14f);

        target.StrokePaint = hasWeapon ? InkPaint : MutedPaint;
        target.StrokeWidth = 2f;
        target.DrawLine(EnhanceConfirmMidX, EnhanceConfirmY + 8f, EnhanceConfirmMidX, EnhanceConfirmY + EnhanceConfirmHeight - 8f);

        var color = hasWeapon ? Ink : Muted;
        var midY = EnhanceConfirmY + EnhanceConfirmHeight / 2f;
        DrawInkCenteredText(target, "强化", (EnhanceConfirmX + EnhanceConfirmMidX) / 2f, midY, 30f, color);
        DrawInkCenteredText(target, multLabel, (EnhanceConfirmMidX + EnhanceConfirmX + EnhanceConfirmWidth) / 2f, midY, 28f, color);
    }


    /// <summary>倍率菜单：MAX / x100 / x10 / x1，向上堆叠贴主按钮右半。所有档位始终可选。</summary>
    internal static void DrawEnhanceSideBatchButtons(Canvas target)
    {
        var weapon = EnhanceSelectedWeapon;
        var hasWeapon = weapon != null;
        var labels = new[] { "MAX", "x100", "x10", "x1" };
        var counts = new[] { 0, 100, 10, 1 };

        for (var i = 0; i < labels.Length; i++)
        {
            var top = EnhanceMenuTopY + i * (EnhanceMenuBtnH + EnhanceMenuBtnGap);
            var selected = enhanceSelectedMultiplier == counts[i];

            target.FillPaint = PaperPaint;
            target.FillRoundedRectangle(EnhanceMenuX, top, EnhanceMenuWidth, EnhanceMenuBtnH, 6f);
            // 选中项加粗黑框；其他只要有武器就亮，没武器才灰。
            target.StrokePaint = selected ? InkPaint : (hasWeapon ? InkPaint : MutedPaint);
            target.StrokeWidth = selected ? 4f : 3f;
            target.StrokeRoundedRectangle(EnhanceMenuX, top, EnhanceMenuWidth, EnhanceMenuBtnH, 6f);

            DrawInkCenteredText(target, labels[i],
                EnhanceMenuX + EnhanceMenuWidth / 2f,
                top + EnhanceMenuBtnH / 2f,
                22f, hasWeapon ? Ink : Muted);
        }
    }


    /// <summary>强化对比框：武器图片与对应等级属性。</summary>
    internal static void DrawEnhanceBox(Canvas target, float x, Equipment? weapon, int level)
    {
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 4f;
        target.StrokeRectangle(x, EnhanceBoxY, EnhanceBoxWidth, EnhanceBoxHeight);

        var centerX = x + EnhanceBoxWidth / 2f;
        DrawText(target, "Lv." + level, centerX, EnhanceBoxY + 38f, 28f, Muted);
        if (weapon != null)
        {
            var width = 200f;
            var height = width * weapon.SlotHeight / weapon.SlotWidth;
            if (height > EnhanceBoxHeight - 120f)
            {
                height = EnhanceBoxHeight - 120f;
                width = height * weapon.SlotWidth / weapon.SlotHeight;
            }

            DrawWeaponIcon(target, weapon, centerX, EnhanceBoxY + 170f, width, height);
            // 强化面板 Box 也要乘 GradeMultiplier，与升阶面板 DrawGradeBox 对齐。
            float mult = weapon.GradeMultiplier;
            DrawText(target, $"攻击 +{weapon.AttackBonus * (level + 1) * mult:0}", centerX, EnhanceBoxY + EnhanceBoxHeight + 40f, 30f, Ink);
            DrawText(target, $"生命 +{weapon.MaxHpBonus * (level + 1) * mult:0}", centerX, EnhanceBoxY + EnhanceBoxHeight + 84f, 30f, Ink);
        }
        else
        {
            DrawText(target, "暂无装备", centerX, EnhanceBoxY + 170f, 28f, Muted);
        }
    }


    internal static void DrawBottomButtons(Canvas target)
    {
        for (var i = 0; i < ButtonX.Length; i++)
        {
            var centerX = ButtonX[i] + ButtonWidth / 2f;
            var locked = IsButtonLocked(i);
            target.Alpha = locked ? 0.35f : 1f;
            target.DrawImage(
                ButtonIcons[i],
                centerX - ButtonIconSize / 2f,
                ButtonIconY,
                ButtonIconSize,
                ButtonIconSize);
            target.Alpha = 1f;

            if (locked)
            {
                // 只画 lock2 锁头覆盖。lock2 自身带透明底+锁造型，不再叠黑色遮罩。
                var lockSize = ButtonIconSize * 0.7f;
                target.DrawImage(
                    Lock2Icon,
                    centerX - lockSize / 2f,
                    ButtonIconY + ButtonIconSize / 2f - lockSize / 2f,
                    lockSize,
                    lockSize);
            }

            DrawCenteredText(target, ButtonLabels[i], centerX, ButtonLabelY, 34f, Ink);
        }
    }


    /// <summary>底部功能按钮锁定判定：家园需通关 1-10，地图需通关 1-8。装备永远开放。</summary>
    internal static bool IsButtonLocked(int buttonIndex)
    {
        if (buttonIndex == 0) return false;  // 装备永远开放
        if (buttonIndex == 1) return !clearedLevelFlags.Contains(110);  // 家园：通关 1-10
        if (buttonIndex == 2) return !clearedLevelFlags.Contains(108);  // 地图：通关 1-8
        return false;
    }


    /// <summary>
    /// 强化引导：第二关结束后暂停游戏，全屏覆盖黑色半透明滤镜，
    /// 露出魔法少女讲解与装备按钮两个关键区域，引导强化到 3 级。
    /// </summary>
    internal static void DrawEnhanceGuide(Canvas target, long nowMs)
    {
        FillFilterOverlay(target);

        // 露出底部装备按钮：洞内铺回白底后重绘按钮。
        target.SaveState();
        target.ClipRect(
            GuideButtonClearX,
            GuideButtonClearY,
            GuideButtonClearWidth,
            GuideButtonClearHeight);
        FillPaper(target);
        DrawBottomButtons(target);
        target.RestoreState();
        target.ClipRect(0f, 0f, DesignWidth, DesignHeight);

        // 魔法少女形象。
        target.DrawImage(MagicGirlImage, 90f, GuideClearY + 110f, 300f, 383f);

        // 引导文本框：先铺白底 + 描边，四行文字作为整体嵌在框内居中。
        const float guideBoxLeft = 465f;
        const float guideBoxTop = 512f;
        const float guideBoxWidth = 540f;
        const float guideBoxHeight = 330f;
        const float guideBoxCenterX = guideBoxLeft + guideBoxWidth / 2f;
        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(guideBoxLeft, guideBoxTop, guideBoxWidth, guideBoxHeight, 28f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 5f;
        target.StrokeRoundedRectangle(guideBoxLeft, guideBoxTop, guideBoxWidth, guideBoxHeight, 28f);
        // 引擎的 Left 水平对齐不可靠（实测按传入 x 当居中处理），
        // 这里直接用 Center 对齐按框中心绘制，避免人工测量宽度导致的整体左移。
        DrawText(target, "前面好像有很厉害的魔兽", guideBoxCenterX, guideBoxTop + 74f, 38f, Ink);
        DrawText(target, "把装备强化一下再过去吧", guideBoxCenterX, guideBoxTop + 138f, 34f, Ink);
        DrawText(target, "点击下方「装备」按钮", guideBoxCenterX, guideBoxTop + 200f, 34f, Ink);
        DrawText(target, "当前 Lv." + NoviceSword.EnhanceLevel, guideBoxCenterX, guideBoxTop + 262f, 30f, Muted);

        // 指向装备按钮的箭头（qhjt 旋转 90 度朝下），上下轻微浮动。
        var bob = MathF.Sin(nowMs % 1000 / 1000f * MathF.PI * 2f) * 14f;
        var arrowCenterX = ButtonX[0] + ButtonWidth / 2f;
        target.SaveState();
        target.Translate(arrowCenterX, ButtonIconY - 150f + bob);
        target.RotateDegrees(90f);
        target.DrawImage(EnhanceArrowImage, -75f, -48f, 150f, 96f);
        target.RestoreState();
    }


    /// <summary>
    /// 开局引导：全屏暗化并展示魔法少女对话，点击后才开始战斗。
    /// </summary>
    internal static void DrawIntroGuide(Canvas target)
    {
        FillFilterOverlay(target);

        // 魔法少女形象。
        target.DrawImage(MagicGirlImage, 15f, 500f, 255f, 325f);

        // 引导对话气泡。
        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(300f, 270f, 740f, 150f, 24f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 5f;
        target.StrokeRoundedRectangle(300f, 270f, 740f, 150f, 24f);
        DrawCenteredText(target, "来不及解释了", 670f, 322f, 38f, Ink);
        DrawCenteredText(target, "先应对眼前的魔兽吧", 670f, 378f, 38f, Ink);

        // 点击开始提示。
        DrawCenteredText(target, "点击任意处开始战斗", DesignWidth / 2f, 1400f, 34f, Paper);
    }


    /// <summary>
    /// 1-1 赠杖引导：暗化全屏，魔法少女赠送简易魔法杖，点击后进入战斗。
    /// </summary>
    internal static void DrawWeaponGiftGuide(Canvas target)
    {
        FillFilterOverlay(target);

        target.DrawImage(MagicGirlImage, 15f, 500f, 255f, 325f);
        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(300f, 270f, 740f, 150f, 24f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 5f;
        target.StrokeRoundedRectangle(300f, 270f, 740f, 150f, 24f);
        DrawText(target, "这里的怪物有点厉害", 670f, 322f, 38f, Ink);
        DrawText(target, "这个先借你用", 670f, 378f, 38f, Ink);

        // 魔杖展示区：在暗化层上挖出一张白色卡片，避免和主角线条重叠而看不清。
        const float cardWidth = 460f;
        const float cardHeight = 380f;
        var cardX = (DesignWidth - cardWidth) / 2f;
        const float cardY = 430f;
        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(cardX, cardY, cardWidth, cardHeight, 28f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 6f;
        target.StrokeRoundedRectangle(cardX, cardY, cardWidth, cardHeight, 28f);

        DrawWeaponIcon(
            target,
            MagicWand,
            DesignWidth / 2f,
            cardY + 150f,
            170f,
            170f * MagicWand.SlotHeight / MagicWand.SlotWidth);
        DrawText(target, MagicWand.Name, DesignWidth / 2f, cardY + 300f, 36f, Ink);

        DrawText(target, "点击任意处继续", DesignWidth / 2f, 1460f, 34f, Paper);
    }


    /// <summary>个人信息背包的道具详情：突破水晶或装备碎片，关闭后返回背包。</summary>
    internal static void DrawBackpackItemInfoPopup(Canvas target)
    {
        var isCrystal = backpackItemInfoKind == 0;
        var weapon = backpackItemInfoWeapon;
        if (!isCrystal && weapon is null)
        {
            return;
        }

        var count = isCrystal
            ? crystalCount
            : weaponShardCounts.TryGetValue(weapon!.Id, out var shardCount) ? shardCount : 0;
        var centerX = DesignWidth / 2f;

        target.FillPaint = LightMaskPaint;
        target.FillRectangle(0f, 0f, DesignWidth, DesignHeight);
        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(BackpackItemInfoX, BackpackItemInfoY, BackpackItemInfoWidth, BackpackItemInfoHeight, 30f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 6f;
        target.StrokeRoundedRectangle(BackpackItemInfoX, BackpackItemInfoY, BackpackItemInfoWidth, BackpackItemInfoHeight, 30f);

        DrawCloseIcon(target, BackpackItemInfoCloseCenterX, BackpackItemInfoCloseCenterY);
        DrawText(target, isCrystal ? "突破水晶" : weapon!.Name + "碎片", centerX, BackpackItemInfoY + 80f, 44f, Ink);

        if (isCrystal)
        {
            target.DrawImage(CrystalImage, centerX - 120f, BackpackItemInfoY + 135f, 240f, 144f);
        }
        else
        {
            target.DrawImage(weapon!.ShardIcon, centerX - 105f, BackpackItemInfoY + 125f, 210f, 210f * 392f / 486f);
        }

        DrawText(target, $"持有数量：{count}", centerX, BackpackItemInfoY + 350f, 32f, Ink);
        if (isCrystal)
        {
            DrawWrappedText(target, "用于人物升级，每消耗 1 个突破水晶，攻击与生命提高 10%。", centerX, BackpackItemInfoY + 420f, 27f, Muted, BackpackItemInfoWidth - 100f, 38f);
            DrawText(target, "在个人信息的功能栏中点击「升级」使用。", centerX, BackpackItemInfoY + 520f, 25f, Muted);
        }
        else
        {
            var cost = GetGradeUpCost(weapon!.Grade);
            DrawText(target, $"下一阶进度：{Math.Min(count, cost)} / {cost}", centerX, BackpackItemInfoY + 410f, 29f, Ink);
            DrawWrappedText(target, $"碎片可在「升阶」页提升{weapon.Name}的品阶，也可在「注灵」页消耗 10 个提升注灵进度。", centerX, BackpackItemInfoY + 475f, 27f, Muted, BackpackItemInfoWidth - 100f, 38f);
        }

        DrawText(target, "点击空白处关闭", centerX, BackpackItemInfoY + BackpackItemInfoHeight - 34f, 24f, Muted);
    }


    /// <summary>武器详情弹窗：属性、技能、特效、简介，装备槽来源可更换或卸下。</summary>
    internal static void DrawWeaponInfoPopup(Canvas target)
    {
        var weapon = weaponInfoSlot >= 0 ? equippedSlots[weaponInfoSlot] : weaponInfoWeapon;
        if (weapon is null)
        {
            return;
        }

        target.FillPaint = LightMaskPaint;
        target.FillRectangle(0f, 0f, DesignWidth, DesignHeight);

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(WeaponInfoX, WeaponInfoY, WeaponInfoWidth, WeaponInfoHeight, 30f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 6f;
        target.StrokeRoundedRectangle(WeaponInfoX, WeaponInfoY, WeaponInfoWidth, WeaponInfoHeight, 30f);

        DrawCloseIcon(target, WeaponInfoCloseCenterX, WeaponInfoCloseCenterY);
        DrawText(target, weapon.Name, DesignWidth / 2f, WeaponInfoY + 80f, 44f, Ink);
        DrawText(target, weapon.TagText, DesignWidth / 2f, WeaponInfoY + 136f, 28f, Muted);

        var iconWidth = 200f;
        var iconHeight = iconWidth * weapon.SlotHeight / weapon.SlotWidth;
        if (iconHeight > 190f)
        {
            iconHeight = 190f;
            iconWidth = iconHeight * weapon.SlotWidth / weapon.SlotHeight;
        }

        DrawWeaponIcon(target, weapon, DesignWidth / 2f, WeaponInfoY + 290f, iconWidth, iconHeight);

        var mult = weapon.GradeMultiplier;
        var attack = weapon.AttackBonus * (weapon.EnhanceLevel + 1) * mult;
        var hp = weapon.MaxHpBonus * (weapon.EnhanceLevel + 1) * mult;
        DrawText(target, $"等级 Lv.{weapon.EnhanceLevel}    品阶 {weapon.Grade} 阶", DesignWidth / 2f, WeaponInfoY + 420f, 28f, Muted);
        DrawText(target, $"攻击 +{attack:0}    生命 +{hp:0}", DesignWidth / 2f, WeaponInfoY + 460f, 30f, Ink);

        var textCenterX = DesignWidth / 2f;
        const float innerWidth = WeaponInfoWidth - 120f;
        DrawText(target, "技能", textCenterX, WeaponInfoY + 512f, 28f, Ink);
        DrawWrappedText(target, weapon.Skill, textCenterX, WeaponInfoY + 552f, 26f, Muted, innerWidth, 34f);
        DrawText(target, "简介：" + weapon.Description, textCenterX, WeaponInfoY + 660f, 26f, Muted);

        if (weaponInfoSlot >= 0)
        {
            DrawWeaponInfoButton(target, WeaponInfoX + 60f, "更换");
            DrawWeaponInfoButton(target, WeaponInfoX + WeaponInfoWidth - 60f - WeaponInfoButtonWidth, "卸下");
        }
        else
        {
            DrawText(target, "点击空白处关闭", DesignWidth / 2f, WeaponInfoButtonY + WeaponInfoButtonHeight / 2f, 26f, Muted);
        }
    }


    internal static void DrawWeaponInfoButton(Canvas target, float x, string text)
    {
        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(x, WeaponInfoButtonY, WeaponInfoButtonWidth, WeaponInfoButtonHeight, 16f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 5f;
        target.StrokeRoundedRectangle(x, WeaponInfoButtonY, WeaponInfoButtonWidth, WeaponInfoButtonHeight, 16f);
        DrawInkCenteredText(target, text, x + WeaponInfoButtonWidth / 2f, WeaponInfoButtonY + WeaponInfoButtonHeight / 2f, 36f, Ink);
    }


    /// <summary>更换装备弹窗：列出背包里未装备的武器，点击即装备到目标槽位。</summary>
    internal static void DrawWeaponPickerPopup(Canvas target)
    {
        target.FillPaint = LightMaskPaint;
        target.FillRectangle(0f, 0f, DesignWidth, DesignHeight);

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(WeaponPickerX, WeaponPickerY, WeaponPickerWidth, WeaponPickerHeight, 30f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 6f;
        target.StrokeRoundedRectangle(WeaponPickerX, WeaponPickerY, WeaponPickerWidth, WeaponPickerHeight, 30f);

        DrawCloseIcon(target, WeaponPickerX + WeaponPickerWidth - 46f, WeaponPickerY + 46f);
        DrawText(target, "选择装备", DesignWidth / 2f, WeaponPickerY + 72f, 40f, Ink);

        var available = GetAvailableWeapons();
        if (available.Count == 0)
        {
            DrawText(target, "背包里没有其他装备", DesignWidth / 2f, WeaponPickerY + 360f, 30f, Muted);
            return;
        }

        var count = GetWeaponPickerVisibleCount(available.Count);
        var rowX = WeaponPickerX + 50f;
        var rowWidth = WeaponPickerWidth - 100f;
        for (var i = 0; i < count; i++)
        {
            var rowY = WeaponPickerY + 150f + i * WeaponPickerRowHeight;
            target.FillPaint = SlotPaint;
            target.FillRoundedRectangle(rowX, rowY, rowWidth, WeaponPickerRowHeight - 16f, 16f);
            target.StrokePaint = MutedPaint;
            target.StrokeWidth = 3f;
            target.StrokeRoundedRectangle(rowX, rowY, rowWidth, WeaponPickerRowHeight - 16f, 16f);

            var weapon = available[weaponPickerScrollRow + i];
            var iconWidth = 100f;
            var iconHeight = iconWidth * weapon.SlotHeight / weapon.SlotWidth;
            if (iconHeight > 96f)
            {
                iconHeight = 96f;
                iconWidth = iconHeight * weapon.SlotWidth / weapon.SlotHeight;
            }

            DrawWeaponIcon(target, weapon, rowX + 80f, rowY + (WeaponPickerRowHeight - 16f) / 2f, iconWidth, iconHeight);
            DrawText(target, weapon.Name, rowX + rowWidth / 2f + 40f, rowY + 44f, 34f, Ink);
            DrawText(target, weapon.TagText, rowX + rowWidth / 2f + 40f, rowY + 88f, 26f, Muted);
            // 已装备在其他槽位的武器：标注出来，选中后会与当前槽位交换。
            if (equippedSlots.Contains(weapon))
            {
                DrawTextRight(target, "已装备", rowX + rowWidth - 28f, rowY + 44f, 24f, Muted);
            }
        }

        if (available.Count > WeaponPickerMaxRows)
        {
            var canPrevious = weaponPickerScrollRow > 0;
            var canNext = weaponPickerScrollRow + count < available.Count;
            for (var buttonIndex = 0; buttonIndex < 2; buttonIndex++)
            {
                var isPrevious = buttonIndex == 0;
                var enabled = isPrevious ? canPrevious : canNext;
                var buttonX = isPrevious ? WeaponPickerPreviousButtonX : WeaponPickerNextButtonX;
                target.FillPaint = SlotPaint;
                target.FillRoundedRectangle(buttonX, WeaponPickerPageButtonY, WeaponPickerPageButtonWidth, WeaponPickerPageButtonHeight, 14f);
                target.StrokePaint = enabled ? InkPaint : MutedPaint;
                target.StrokeWidth = 3f;
                target.StrokeRoundedRectangle(buttonX, WeaponPickerPageButtonY, WeaponPickerPageButtonWidth, WeaponPickerPageButtonHeight, 14f);
                DrawInkCenteredText(
                    target,
                    isPrevious ? "上一页" : "下一页",
                    buttonX + WeaponPickerPageButtonWidth / 2f,
                    WeaponPickerPageButtonY + WeaponPickerPageButtonHeight / 2f,
                    26f,
                    enabled ? Ink : Muted);
            }

            var pageCount = (available.Count + WeaponPickerMaxRows - 1) / WeaponPickerMaxRows;
            var currentPage = weaponPickerScrollRow / WeaponPickerMaxRows + 1;
            DrawText(
                target,
                $"{currentPage} / {pageCount}",
                DesignWidth / 2f,
                WeaponPickerPageButtonY + WeaponPickerPageButtonHeight / 2f,
                26f,
                Muted);
            return;
        }

        DrawText(
            target,
            "点击空白处关闭",
            DesignWidth / 2f,
            WeaponPickerY + WeaponPickerHeight - 42f,
            26f,
            Muted);
    }


    /// <summary>
    /// 第一关宝箱引导：全屏暗化后重新绘制洞内场景露出宝箱，
    /// 并由魔法少女提示打开宝箱。
    /// </summary>
    internal static void DrawChestGuide(Canvas target, long nowMs)
    {
        FillFilterOverlay(target);

        // 洞内铺回白纸底后重绘场景，保证洞内是完整画面。
        target.SaveState();
        target.ClipRect(
            ChestGuideHoleX,
            ChestGuideHoleY,
            ChestGuideHoleWidth,
            ChestGuideHoleHeight);
        FillPaper(target);
        DrawDecorations(target, nowMs);
        DrawLevelBar(target);
        DrawMonsters(target, nowMs);
        DrawChest(target, nowMs);
        DrawEquipmentSlots(target);
        DrawPlayer(target, nowMs);
        DrawWeaponAttack(target, nowMs);
        DrawPlayerBuffAnimations(target, nowMs);
        DrawBottomButtons(target);
        DrawCoinGain(target, nowMs);
        DrawAmplifyGain(target, nowMs);
        target.RestoreState();
        target.ClipRect(0f, 0f, DesignWidth, DesignHeight);

        // 魔法少女形象与提示。
        target.DrawImage(MagicGirlImage, 15f, 500f, 255f, 325f);
        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(300f, 270f, 740f, 150f, 24f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 5f;
        target.StrokeRoundedRectangle(300f, 270f, 740f, 150f, 24f);
        DrawCenteredText(target, "好像获得了一件好装备", 670f, 322f, 38f, Ink);
        DrawCenteredText(target, "快打开宝箱看看", 670f, 378f, 38f, Ink);
    }


    /// <summary>强化引导打开面板时，暗化面板并露出「消耗金币」+「批量预览」+「档位按钮」区域。</summary>
    internal static void DrawEnhanceConfirmGuide(Canvas target)
    {
        FillFilterOverlay(target);

        // 洞区覆盖单级花费 + 主按钮（引导阶段菜单不会展开）。
        const float holePadding = 30f;
        var holeTop = EnhanceCostCenterY - 45f;
        var holeBottom = EnhanceConfirmY + EnhanceConfirmHeight + holePadding;
        var holeLeft = EnhanceConfirmX - holePadding;
        var holeRight = EnhanceConfirmX + EnhanceConfirmWidth + holePadding;

        target.SaveState();
        target.ClipRect(holeLeft, holeTop, holeRight - holeLeft, holeBottom - holeTop);
        FillPaper(target);
        DrawEnhanceCostText(target);
        DrawEnhanceMainButton(target);
        target.RestoreState();
        target.ClipRect(0f, 0f, DesignWidth, DesignHeight);

        DrawText(target, "先把武器升到3级吧", DesignWidth / 2f, holeTop - 25f, 34f, Paper);
    }


    /// <summary>整屏铺白纸底（受当前裁剪限制）。</summary>
    internal static void FillPaper(Canvas target)
    {
        target.FillPaint = PaperPaint;
        target.FillRectangle(0f, 0f, DesignWidth, DesignHeight);
    }


    /// <summary>绘制全屏黑色半透明滤镜（单块填充，不会出现拼接亮缝）。</summary>
    internal static void FillFilterOverlay(Canvas target)
    {
        target.FillPaint = GuideFilterPaint;
        target.FillRectangle(0f, 0f, DesignWidth, DesignHeight);
    }


    internal static void DrawDeadPopup(Canvas target)
    {
        target.FillPaint = PopupMaskPaint;
        target.FillRectangle(0, 0, DesignWidth, DesignHeight);

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(PopupX, DeadPopupY, PopupWidth, DeadPopupHeight, 24f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 5f;
        target.StrokeRoundedRectangle(PopupX, DeadPopupY, PopupWidth, DeadPopupHeight, 24f);

        DrawText(target, "你倒下了", DesignWidth / 2f, DeadPopupY + 108f, 56f, Ink);

        for (var i = 0; i < DeadButtonTexts.Length; i++)
        {
            var buttonY = DeadButtonTop + i * (DeadButtonHeight + DeadButtonGap);
            target.FillPaint = PaperPaint;
            target.FillRoundedRectangle(DeadButtonX, buttonY, DeadButtonWidth, DeadButtonHeight, 16f);
            target.StrokePaint = InkPaint;
            target.StrokeWidth = 5f;
            target.StrokeRoundedRectangle(DeadButtonX, buttonY, DeadButtonWidth, DeadButtonHeight, 16f);
            DrawText(target, DeadButtonTexts[i], DesignWidth / 2f, buttonY + DeadButtonHeight / 2f, 38f, Ink);
        }
    }


    /// <summary>0-3 通关弹窗：展示魔法少女，点击「前进」进入第 1 章 1-1。</summary>
    internal static void DrawTutorialClearPopup(Canvas target)
    {
        target.FillPaint = TutorialClearMaskPaint;
        target.FillRectangle(0, 0, DesignWidth, DesignHeight);

        const float popupWidth = 780f;
        const float popupHeight = 620f;
        const float popupY = 700f;
        var popupX = (DesignWidth - popupWidth) / 2f;

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(popupX, popupY, popupWidth, popupHeight, 30f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 6f;
        target.StrokeRoundedRectangle(popupX, popupY, popupWidth, popupHeight, 30f);

        target.DrawImage(MagicGirlImage, popupX + 40f, popupY + 70f, 240f, 306f);

        var textCenterX = popupX + 510f;
        DrawText(target, "你已经掌握基础操作了", textCenterX, popupY + 150f, 34f, Ink);
        DrawText(target, "前面就是「初始之地」了", textCenterX, popupY + 212f, 34f, Ink);

        const float buttonWidth = 380f;
        const float buttonHeight = 100f;
        var buttonX = (DesignWidth - buttonWidth) / 2f;
        var buttonY = popupY + 440f;
        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(buttonX, buttonY, buttonWidth, buttonHeight, 16f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 5f;
        target.StrokeRoundedRectangle(buttonX, buttonY, buttonWidth, buttonHeight, 16f);
        DrawText(target, "前进", DesignWidth / 2f, buttonY + buttonHeight / 2f, 40f, Ink);
    }


    /// <summary>关闭判定：命中关闭圆，或点在面板矩形之外。</summary>
    internal static bool IsPanelClosePressed(
        float x,
        float y,
        float closeCx,
        float closeCy,
        float closeRadius,
        float px,
        float py,
        float pw,
        float ph)
    {
        return IsInsideCircle(x, y, closeCx, closeCy, closeRadius) ||
               x < px || x > px + pw ||
               y < py || y > py + ph;
    }
}
#endif
