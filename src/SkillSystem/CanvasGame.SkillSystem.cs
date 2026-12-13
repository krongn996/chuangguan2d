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
internal static class SkillSystem
{

    internal static void StartAttack()
    {
        // 单体攻击优先攻击玩家点击标记的怪物，标记失效时按从左到右选择。
        attackTarget = markedTarget != null && markedTarget.IsAlive
            ? markedTarget
            : monsters.FirstOrDefault(monster => monster.IsAlive);
        if (attackTarget is null)
        {
            return;
        }

        attackWeapon = PickNextWeapon();
        boltTargets.Clear();
        phase = Phase.Attacking;
        attackStartedMs = Environment.TickCount64;
        attackImpactApplied = false;
    }


    /// <summary>按装备槽顺序取出本次要使用的武器；一轮用完后清空记录开始下一轮。</summary>
    internal static Equipment? PickNextWeapon()
    {
        var weapon = FindUnusedWeapon();
        if (weapon != null)
        {
            return weapon;
        }

        usedThisCycle.Clear();
        weaponCursor = 0;
        return FindUnusedWeapon();
    }


    internal static Equipment? FindUnusedWeapon()
    {
        for (var step = 0; step < equippedSlots.Length; step++)
        {
            var index = (weaponCursor + step) % equippedSlots.Length;
            var weapon = equippedSlots[index];
            if (weapon is null || usedThisCycle.Contains(weapon))
            {
                continue;
            }

            usedThisCycle.Add(weapon);
            weaponCursor = (index + 1) % equippedSlots.Length;
            return weapon;
        }

        return null;
    }


    internal static void ApplyAttackImpact()
    {
        if (attackTarget is null)
        {
            return;
        }

        var nowMs = Environment.TickCount64;
        if (attackWeapon == MagicWand)
        {
            // 魔法杖：对所有存活怪物释放攻击力 50% 的魔法弹，并各自反击一次。
            var boltDamage = Math.Max(1, (int)Math.Round(playerAttack * 0.5f));
            var counterTotal = 0;
            var killCoinGain = 0L;
            boltTargets.Clear();
            foreach (var monster in monsters.Where(monster => monster.IsAlive))
            {
                boltTargets.Add(monster);
                monster.Hp = Math.Max(0, monster.Hp - boltDamage);
                hitMonster = monster;
                hitShakeStartedMs = nowMs;
                counterTotal += monster.Attack;
                if (!monster.IsAlive)
                {
                    killCoinGain += GetMonsterKillCoinReward();
                    if (monster == markedTarget)
                    {
                        markedTarget = null;
                    }
                }
                damageNumbers.Add(new DamageNumber
                {
                    Value = boltDamage,
                    X = monster.CenterX,
                    Y = MonsterCenterY - MonsterHeight / 2f + 40f,
                    StartMs = nowMs,
                });
            }

            // 群体武器施法时主角承受的反击伤害减半。
            var counterDamage = (int)Math.Round(counterTotal * 0.5f, MidpointRounding.AwayFromZero);
            if (counterDamage > 0)
            {
                playerHp = Math.Max(0, playerHp - counterDamage);
                damageNumbers.Add(new DamageNumber
                {
                    Value = counterDamage,
                    X = PlayerCenterX + 90f,
                    Y = PlayerImageY + 120f,
                    StartMs = nowMs,
                });
            }

            AwardMonsterKillCoins(killCoinGain);
            return;
        }

        if (attackWeapon == Pistol)
        {
            // 手枪：对单体连射 3 发，每发 40% 攻击力伤害（合计 120%）。
            // 三发各飘一个数字，时间错开 120ms，位置错开±30px。
            // 算一次攻击，只受到一次反击（怪物 100% 攻击力）。
            var perShotDamage = Math.Max(1, (int)Math.Round(playerAttack * 0.4f));
            var totalDamage = perShotDamage * 3;
            attackTarget.Hp = Math.Max(0, attackTarget.Hp - totalDamage);
            hitMonster = attackTarget;
            hitShakeStartedMs = nowMs;

            if (!attackTarget.IsAlive)
            {
                AwardMonsterKillCoins(GetMonsterKillCoinReward());
                if (attackTarget == markedTarget) markedTarget = null;
            }

            playerHp = Math.Max(0, playerHp - attackTarget.Attack);

            // 3 个伤害飘字：位置错开 + 时间错开，模拟三发子弹各自命中。
            var baseX = attackTarget.CenterX;
            var baseY = MonsterCenterY - MonsterHeight / 2f + 40f;
            for (var i = 0; i < 3; i++)
            {
                damageNumbers.Add(new DamageNumber
                {
                    Value = perShotDamage,
                    X = baseX + (i - 1) * 30f,
                    Y = baseY,
                    StartMs = nowMs + i * 120,
                });
            }
            // 反击飘字（主角受击）。
            damageNumbers.Add(new DamageNumber
            {
                Value = attackTarget.Attack,
                X = PlayerCenterX + 90f,
                Y = PlayerImageY + 120f,
                StartMs = nowMs,
            });
            return;
        }

        attackTarget.Hp = Math.Max(0, attackTarget.Hp - playerAttack);
        hitMonster = attackTarget;
        hitShakeStartedMs = nowMs;

        if (!attackTarget.IsAlive)
        {
            AwardMonsterKillCoins(GetMonsterKillCoinReward());
            if (attackTarget == markedTarget)
            {
                markedTarget = null;
            }
        }

        // 攻击必然互相扣血：即使本次攻击把怪物打死，主角也要承受该怪物的伤害。
        playerHp = Math.Max(0, playerHp - attackTarget.Attack);

        // 双方扣血都飘一个数字，数值就是本次实际扣掉的血量。
        damageNumbers.Add(new DamageNumber
        {
            Value = playerAttack,
            X = attackTarget.CenterX,
            Y = MonsterCenterY - MonsterHeight / 2f + 40f,
            StartMs = nowMs,
        });
        damageNumbers.Add(new DamageNumber
        {
            Value = attackTarget.Attack,
            X = PlayerCenterX + 90f,
            Y = PlayerImageY + 120f,
            StartMs = nowMs,
        });
    }


    internal static Equipment? WeaponById(int id)
    {
        if (NoviceSword.Id == id) return NoviceSword;
        if (MagicWand.Id == id) return MagicWand;
        if (Pistol.Id == id) return Pistol;
        return null;
    }


    /// <summary>某槽位武器在当前强化与增幅下的实际攻击加成（增幅只对已装备的武器生效）。</summary>
    internal static int GetEffectiveAttackBonus(Equipment weapon, int slotIndex)
    {
        var mult = 1f + AmplifyPerLevel * slotAmplifyLevels[slotIndex];
        return (int)Math.Round(weapon.AttackBonus * (weapon.EnhanceLevel + 1) * weapon.GradeMultiplier * mult, MidpointRounding.AwayFromZero);
    }


    /// <summary>某槽位武器在当前强化与增幅下的实际生命加成。</summary>
    internal static int GetEffectiveMaxHpBonus(Equipment weapon, int slotIndex)
    {
        var mult = 1f + AmplifyPerLevel * slotAmplifyLevels[slotIndex];
        return (int)Math.Round(weapon.MaxHpBonus * (weapon.EnhanceLevel + 1) * weapon.GradeMultiplier * mult, MidpointRounding.AwayFromZero);
    }


    internal static float GetAttackProgress(long nowMs)
    {
        long duration;
        if (attackWeapon is null)
        {
            duration = AttackDurationMs;
        }
        else
        {
            duration = attackWeapon == MagicWand ? WandAttackDurationMs
                     : attackWeapon == Pistol ? PistolAttackDurationMs
                     : SwordAttackDurationMs;
        }

        return Math.Clamp((nowMs - attackStartedMs) / (float)duration, 0f, 1f);
    }


    /// <summary>按本次使用的武器绘制攻击特效。</summary>
    internal static void DrawWeaponAttack(Canvas target, long nowMs)
    {
        if (phase != Phase.Attacking || attackTarget is null || attackWeapon is null)
        {
            return;
        }

        if (attackWeapon == MagicWand)
        {
            DrawWandAttack(target, nowMs, attackWeapon);
            return;
        }

        if (attackWeapon == Pistol)
        {
            DrawPistolAttack(target, nowMs, attackWeapon);
            return;
        }

        DrawSwordAttack(target, nowMs, attackWeapon);
    }


    internal static int GetEquippedSlotIndex(Equipment weapon)
    {
        var index = Array.IndexOf(equippedSlots, weapon);
        return index >= 0 ? index : 0;
    }


    /// <summary>
    /// 新手剑特效：先从装备位旋转两圈移到主角身上，再快速撞向怪物，最后回到装备位。
    /// </summary>
    internal static void DrawSwordAttack(Canvas target, long nowMs, Equipment weapon)
    {
        var progress = GetAttackProgress(nowMs);
        var slot = EquipmentSlots[GetEquippedSlotIndex(weapon)];
        var player = new PointF(PlayerCenterX, PlayerCenterY);
        var targetPoint = new PointF(attackTarget!.CenterX, MonsterCenterY);
        PointF position;
        float angle;
        // 武器槽位的默认角度即剑在槽位里展示的角度，动画从这里开始旋转。
        var baseAngle = weapon.SlotAngle;

        if (progress < SwordFirstEndProgress)
        {
            var t = progress / SwordFirstEndProgress;
            position = Lerp(slot, player, SmoothStep(t));
            var direction = ToDegrees(MathF.Atan2(player.Y - slot.Y, player.X - slot.X)) + 180f;
            angle = baseAngle + (direction + 720f - baseAngle) * t;
        }
        else if (progress < SwordImpactProgress)
        {
            var t = SmoothStep(
                (progress - SwordFirstEndProgress) / (SwordImpactProgress - SwordFirstEndProgress));
            position = Lerp(player, targetPoint, t);
            angle = ToDegrees(MathF.Atan2(targetPoint.Y - player.Y, targetPoint.X - player.X)) + 180f;
        }
        else
        {
            var t = Math.Clamp(
                (progress - SwordImpactProgress) / (SwordReturnEndProgress - SwordImpactProgress),
                0f,
                1f);
            position = Lerp(targetPoint, slot, SmoothStep(t));
            // 回到槽位时角度对齐槽位默认角度（不是 SwordBaseAngle 常量）。
            angle = ToDegrees(MathF.Atan2(slot.Y - targetPoint.Y, slot.X - targetPoint.X)) + 180f;
            // 最后 25% 时间平滑旋回 baseAngle，使回槽动作自然对接。
            var backT = Math.Clamp((progress - (SwordImpactProgress + (SwordReturnEndProgress - SwordImpactProgress) * 0.75f)) /
                                   ((SwordReturnEndProgress - SwordImpactProgress) * 0.25f), 0f, 1f);
            if (backT > 0f)
                angle = angle + (baseAngle - angle) * backT;
        }

        target.SaveState();
        target.Translate(position.X, position.Y);
        target.RotateDegrees(angle);
        target.DrawImage(
            weapon.Icon,
            -SwordSlotWidth / 2f,
            -SwordSlotHeight / 2f,
            SwordSlotWidth,
            SwordSlotHeight);
        target.RestoreState();
    }


    /// <summary>魔法杖特效：在装备栏转一圈并放大到 200%，然后向所有怪物发射魔法弹。</summary>
    internal static void DrawWandAttack(Canvas target, long nowMs, Equipment weapon)
    {
        var progress = GetAttackProgress(nowMs);
        var slot = EquipmentSlots[GetEquippedSlotIndex(weapon)];
        float angle;
        float scale;
        if (progress < WandSpinEndProgress)
        {
            var t = progress / WandSpinEndProgress;
            angle = t * 360f;
            scale = 1f + t;
        }
        else
        {
            var t = Math.Clamp(
                (progress - WandSpinEndProgress) / (WandBoltEndProgress - WandSpinEndProgress),
                0f,
                1f);
            angle = 360f;
            scale = 2f - t;
        }

        target.SaveState();
        target.Translate(slot.X, slot.Y);
        target.RotateDegrees(weapon.SlotAngle + angle);
        target.DrawImage(
            weapon.Icon,
            -weapon.SlotWidth * scale / 2f,
            -weapon.SlotHeight * scale / 2f,
            weapon.SlotWidth * scale,
            weapon.SlotHeight * scale);
        target.RestoreState();

        if (progress < WandFireProgress || progress >= WandBoltEndProgress)
        {
            return;
        }

        // 魔法弹从装备位同时飞向所有本次被攻击的怪物。
        var boltT = SmoothStep(
            (progress - WandFireProgress) / (WandBoltEndProgress - WandFireProgress));
        var from = new PointF(slot.X, slot.Y);
        foreach (var monster in boltTargets)
        {
            var position = Lerp(from, new PointF(monster.CenterX, MonsterCenterY), boltT);
            var size = WandBoltSize * (0.65f + 0.35f * boltT);
            target.DrawImage(
                MagicBoltImage,
                position.X - size / 2f,
                position.Y - size / 2f,
                size,
                size);
        }
    }


    /// <summary>手枪攻击：武器从装备位飞到主角身上 → 连续发射 3 枚子弹飞向单体目标。</summary>
    internal static void DrawPistolAttack(Canvas target, long nowMs, Equipment weapon)
    {
        var slotIndex = GetEquippedSlotIndex(weapon);
        if (slotIndex < 0 || slotIndex >= EquipmentSlots.Length) return;
        var slot = EquipmentSlots[slotIndex];

        var duration = PistolAttackDurationMs;
        var tTotal = Math.Clamp((nowMs - attackStartedMs) / (float)duration, 0f, 1f);

        // 阶段 1（0 ~ 0.27）：武器从装备槽中心飞到主角图片中心。
        // 阶段 2（0.27 ~ 1.0）：武器固定在主角中心位置，连续发射 3 枚子弹。
        const float flyEndProgress = 0.27f;
        var from = new PointF(slot.X, slot.Y);
        var playerCenter = new PointF(PlayerCenterX, PlayerImageY + PlayerImageHeight / 2f);
        PointF gunPos;
        if (tTotal < flyEndProgress)
        {
            var ft = SmoothStep(tTotal / flyEndProgress);
            gunPos = Lerp(from, playerCenter, ft);
        }
        else
        {
            gunPos = playerCenter;
        }

        // 画手枪（武器朝向怪物方向，先简单固定向下）。
        target.SaveState();
        target.Translate(gunPos.X, gunPos.Y);
        target.RotateDegrees(-25f);
        target.DrawImage(
            Pistol.Icon!,
            -Pistol.SlotWidth / 2f,
            -Pistol.SlotHeight / 2f,
            Pistol.SlotWidth,
            Pistol.SlotHeight);
        target.RestoreState();

        // 子弹：3 发，每发从发射时刻起飞向目标。
        if (attackTarget is null || !attackTarget.IsAlive) return;
        var targetPos = new PointF(attackTarget.CenterX, MonsterCenterY);
        var totalMs = nowMs - attackStartedMs;

        float[] fireMomentMs = { PistolFire1AtMs, PistolFire2AtMs, PistolFire3AtMs };
        foreach (var fireAt in fireMomentMs)
        {
            if (totalMs <= fireAt) continue;
            // 每发子弹飞行 180ms
            var travel = Math.Clamp((totalMs - fireAt) / 180f, 0f, 1f);
            var bt = SmoothStep(travel);
            var p = Lerp(playerCenter, targetPos, bt);
            var size = PistolBulletSize * (0.7f + 0.3f * bt);
            target.DrawImage(
                PistolBulletImage,
                p.X - size / 2f,
                p.Y - size / 2f,
                size,
                size);
        }
    }
}
#endif
