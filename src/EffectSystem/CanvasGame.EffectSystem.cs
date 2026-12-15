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
internal static class EffectSystem
{

    /// <summary>在人物胸口绘制效果装备图标：淡入 160ms、常亮 80ms、淡出 240ms，相邻动画错开并重叠。</summary>
    internal static void DrawPlayerBuffAnimations(Canvas target, long nowMs)
    {
        if (playerBuffStartedMs.Count == 0)
        {
            return;
        }

        var offset = GetPlayerOffset(nowMs);
        var walkBob = phase == Phase.Walking
            ? MathF.Sin(GetWalkProgress(nowMs) * MathF.PI * 6f) * 14f
            : 0f;
        var centerX = PlayerCenterX + offset.X;
        var centerY = PlayerImageY + PlayerImageHeight * 0.43f + PlayerBuffMaxSize * 0.1f + offset.Y + walkBob;

        foreach (var entry in playerBuffStartedMs.OrderBy(entry => entry.Value))
        {
            var elapsed = nowMs - entry.Value;
            if (elapsed < 0 || elapsed >= PlayerBuffDurationMs)
            {
                continue;
            }

            var weapon = equippedSlots.FirstOrDefault(item => item is not null && item.Id == entry.Key);
            if (weapon is null)
            {
                continue;
            }

            GameCore.ResourceType.Image buffImage;
            float sourceWidth;
            float sourceHeight;
            if (weapon == LoneWolfRing)
            {
                buffImage = WolfBuffImage;
                sourceWidth = 632f;
                sourceHeight = 666f;
            }
            else if (weapon == VenomSac)
            {
                buffImage = SnakeBuffImage;
                sourceWidth = 604f;
                sourceHeight = 632f;
            }
            else if (weapon == AncientHeart)
            {
                buffImage = TreeBuffImage;
                sourceWidth = 717f;
                sourceHeight = 700f;
            }
            else if (weapon == ThornGauntlet)
            {
                buffImage = ThornBuffImage;
                sourceWidth = 646f;
                sourceHeight = 668f;
            }
            else
            {
                continue;
            }

            float alpha;
            if (elapsed < PlayerBuffFadeInMs)
            {
                alpha = SmoothStep(elapsed / (float)PlayerBuffFadeInMs);
            }
            else if (elapsed < PlayerBuffFadeInMs + PlayerBuffHoldMs)
            {
                alpha = 1f;
            }
            else
            {
                alpha = 1f - SmoothStep((elapsed - PlayerBuffFadeInMs - PlayerBuffHoldMs) / (float)PlayerBuffFadeOutMs);
            }

            if (alpha <= 0f)
            {
                continue;
            }

            var scale = Math.Min(PlayerBuffMaxSize / sourceWidth, PlayerBuffMaxSize / sourceHeight);
            var width = sourceWidth * scale;
            var height = sourceHeight * scale;
            target.SaveState();
            target.Alpha = alpha;
            target.DrawImage(buffImage, centerX - width / 2f, centerY - height / 2f, width, height);
            target.RestoreState();
        }
    }


    /// <summary>点击后奖励缩小飞入对应位置：新手剑飞入左上装备位，金币飞入右上角计数。</summary>
    internal static void DrawItemFly(Canvas target, long nowMs)
    {
        var progress = Math.Clamp((nowMs - itemFlyStartedMs) / (float)ItemFlyDurationMs, 0f, 1f);
        var eased = SmoothStep(progress);

        if (rewardKind == RewardKind.Coins)
        {
            var center = Lerp(
                new PointF(DesignWidth / 2f, RewardCenterY),
                new PointF(
                    CoinCounterIconX + CoinCounterIconWidth / 2f,
                    CoinCounterIconY + CoinCounterIconHeight / 2f),
                eased);
            var width = CoinRewardWidth + (CoinCounterIconWidth - CoinRewardWidth) * eased;
            var height = CoinRewardHeight + (CoinCounterIconHeight - CoinRewardHeight) * eased;
            target.DrawImage(GoldImage, center.X - width / 2f, center.Y - height / 2f, width, height);
            return;
        }

        if (rewardKind == RewardKind.Crystal)
        {
            var center = Lerp(
                new PointF(DesignWidth / 2f, RewardCenterY),
                new PointF(
                    ButtonX[0] + ButtonWidth / 2f,
                    ButtonIconY + ButtonIconSize / 2f),
                eased);
            var width = CrystalRewardWidth + (90f - CrystalRewardWidth) * eased;
            var height = CrystalRewardHeight + (54f - CrystalRewardHeight) * eased;
            target.DrawImage(CrystalImage, center.X - width / 2f, center.Y - height / 2f, width, height);
            return;
        }

        if (rewardKind == RewardKind.Pistol)
        {
            var slot = EquipmentSlots[2];  // 第三栏
            var center = Lerp(
                new PointF(DesignWidth / 2f, RewardCenterY),
                new PointF(slot.X, slot.Y),
                eased);
            var w = Pistol.SlotWidth;
            var h = Pistol.SlotHeight;
            target.SaveState();
            target.Translate(center.X, center.Y);
            target.RotateDegrees(Pistol.SlotAngle);
            target.DrawImage(Pistol.Icon!, -w / 2f, -h / 2f, w, h);
            target.RestoreState();
            return;
        }

        var swordSlot = EquipmentSlots[0];
        var swordCenter = Lerp(
            new PointF(DesignWidth / 2f, RewardCenterY),
            new PointF(swordSlot.X, swordSlot.Y),
            eased);
        var swordWidth = RewardWidth + (SwordSlotWidth - RewardWidth) * eased;
        var swordHeight = RewardHeight + (SwordSlotHeight - RewardHeight) * eased;

        target.SaveState();
        target.Translate(swordCenter.X, swordCenter.Y);
        target.RotateDegrees(SwordBaseAngle);
        target.DrawImage(SwordImage, -swordWidth / 2f, -swordHeight / 2f, swordWidth, swordHeight);
        target.RestoreState();
    }


    /// <summary>金币获得提示：不常驻显示数量，只在获得时短暂出现“+100”并淡出。</summary>
    internal static void DrawCoinGain(Canvas target, long nowMs)
    {
        if (coinGainAmount <= 0)
        {
            return;
        }

        var elapsed = nowMs - coinGainShownMs;
        if (elapsed < 0 || elapsed > CoinGainDurationMs)
        {
            return;
        }

        var t = elapsed / (float)CoinGainDurationMs;
        var alpha = (int)(255f * (1f - t));
        var y = CoinCounterIconY + CoinCounterIconHeight / 2f - 36f * t;
        DrawText(
            target,
            "+" + FormatNumber(coinGainAmount),
            CoinCounterIconX + CoinCounterIconWidth + 34f,
            y,
            44f,
            Color.FromArgb(alpha, 26, 26, 26));
    }


    /// <summary>获得增幅水晶时在金币指示器下方短暂显示的 +N 提示。</summary>
    internal static void DrawAmplifyGain(Canvas target, long nowMs)
    {
        if (amplifyGainAmount <= 0)
        {
            return;
        }

        var elapsed = nowMs - amplifyGainShownMs;
        if (elapsed < 0 || elapsed > CoinGainDurationMs)
        {
            return;
        }

        var t = elapsed / (float)CoinGainDurationMs;
        var alpha = 1f - t;
        var y = CoinCounterIconY + CoinCounterIconHeight + 54f - 34f * t;
        target.SaveState();
        target.Alpha = alpha;
        target.DrawImage(AmplifyCrystalImage, CoinCounterIconX, y - 26f, 44f, 44f);
        target.RestoreState();
        DrawText(
            target,
            "+" + amplifyGainAmount,
            CoinCounterIconX + 56f,
            y,
            38f,
            Color.FromArgb((int)(255f * alpha), 26, 26, 26));
    }


    internal static void DrawShardGain(Canvas target, long nowMs)
    {
        if (shardDropWeapon == null)
        {
            return;
        }

        var elapsed = nowMs - shardDropShownMs;
        if (elapsed < 0 || elapsed > CoinGainDurationMs)
        {
            shardDropWeapon = null;
            return;
        }

        var t = elapsed / (float)CoinGainDurationMs;
        var alpha = 1f - t;
        var y = CoinCounterIconY + CoinCounterIconHeight + 108f - 34f * t;
        target.SaveState();
        target.Alpha = alpha;
        target.DrawImage(shardDropWeapon.ShardIcon, CoinCounterIconX, y - 22f, 48f, 38f);
        target.RestoreState();
        DrawText(
            target,
            "+1 " + shardDropWeapon.Name + "碎片",
            CoinCounterIconX + 60f,
            y,
            32f,
            Color.FromArgb((int)(255f * alpha), 26, 26, 26));
    }


    /// <summary>扣血飘字：受击位置上飘并淡出，数值为本次实际扣血量。</summary>
    internal static void DrawDamageNumbers(Canvas target, long nowMs)
    {
        for (var i = damageNumbers.Count - 1; i >= 0; i--)
        {
            if (nowMs - damageNumbers[i].StartMs >= DamageNumberDurationMs)
            {
                damageNumbers.RemoveAt(i);
            }
        }

        foreach (var damage in damageNumbers)
        {
            var t = Math.Clamp((nowMs - damage.StartMs) / (float)DamageNumberDurationMs, 0f, 1f);
            var alpha = (int)(255f * (1f - t * t));
            if (alpha <= 0)
            {
                continue;
            }

            DrawText(
                target,
                (damage.IsHeal ? "+" : "-") + damage.Value,
                damage.X,
                damage.Y - DamageNumberRise * t,
                46f,
                Color.FromArgb(alpha, 26, 26, 26));
        }
    }
}
#endif
