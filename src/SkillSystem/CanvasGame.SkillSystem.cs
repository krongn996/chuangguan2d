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

        // 先机/常驻优先释放：释放动画播完之前，攻击武器不出手。
        if (effectCastPending)
        {
            if (Environment.TickCount64 < effectCastEndMs)
            {
                nextAttackMs = effectCastEndMs;
                return;
            }

            effectCastPending = false;
        }

        // 本关第一轮开始：先机/常驻在全场第一次攻击前优先发动。
        if (!effectRoundStarted)
        {
            effectRoundStarted = true;
            if (BeginEffectRound())
            {
                effectCastPending = true;
                effectCastEndMs = Environment.TickCount64 + EffectSpinDurationMs;
                nextAttackMs = effectCastEndMs;
                return;
            }
        }

        attackWeapon = PickNextWeapon();
        if (attackWeapon is null)
        {
            // 本轮先释放先机/常驻，释放动画结束后再开始攻击。
            nextAttackMs = effectCastPending ? effectCastEndMs : Environment.TickCount64 + AutoAttackDelayMs;
            return;
        }
        boltTargets.Clear();
        if (attackWeapon == AncientBow)
        {
            // 长弓从攻击开始就准备三连发目标，否则伤害结算前不会绘制箭矢，前两支箭的动画会被跳过。
            boltTargets.Add(attackTarget);
            foreach (var monster in monsters.Where(monster => monster.IsAlive && !boltTargets.Contains(monster)))
            {
                if (boltTargets.Count >= BowShotCount)
                {
                    break;
                }

                boltTargets.Add(monster);
            }
        }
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
        // 一轮结束：下一轮先释放先机/常驻，释放完才轮到攻击武器（此处返回 null 表示本轮先做释放）。
        if (BeginEffectRound())
        {
            effectCastPending = true;
            effectCastEndMs = Environment.TickCount64 + EffectSpinDurationMs;
            return null;
        }

        return FindUnusedWeapon();
    }


    /// <summary>
    /// 每轮开始时的效果装备处理：
    /// 先机——清除旧效果后重新获得（默认 1 轮），同时播放发动动画并结算使用代价；
    /// 常驻——只在首轮发动一次，持续到死亡或过关；
    /// 普通——和武器一样在轮转中发动。
    /// 先机与常驻的发动动画同时触发。
    /// </summary>
    internal static bool BeginEffectRound()
    {
        if (attackTarget is null || !attackTarget.IsAlive)
        {
            return false;
        }

        var nowMs = Environment.TickCount64;
        var statsChanged = false;
        var activated = false;

        // 先机：每轮优先发动，临时效果每轮重新获得。
        foreach (var weapon in equippedSlots)
        {
            if (weapon is null || !weapon.Tags.Contains(EquipTag.Effect) || weapon.EffectKind != EquipEffectKind.Priority)
            {
                continue;
            }

            effectBuffRounds[weapon.Id] = weapon.EffectRounds;
            effectBurstStartedMs[weapon.Id] = nowMs;
            ApplyEffectActivation(weapon, nowMs);
            statsChanged = true;
            activated = true;
        }

        // 常驻：本关只在首轮发动一次。
        if (!permanentEffectActive)
        {
            foreach (var weapon in equippedSlots)
            {
                if (weapon is null || !weapon.Tags.Contains(EquipTag.Effect) || weapon.EffectKind != EquipEffectKind.Permanent)
                {
                    continue;
                }

                effectBurstStartedMs[weapon.Id] = nowMs;
                ApplyEffectActivation(weapon, nowMs);
                activated = true;
            }

            permanentEffectActive = equippedSlots.Any(weapon => weapon is not null && weapon.EffectKind == EquipEffectKind.Permanent);
        }

        if (statsChanged)
        {
            // 先机里的攻击加成需要立即反映到面板。
            RecalculatePlayerStats();
        }

        return activated;
    }


    /// <summary>效果装备发动：结算即时效果（古树之心回血等），并让主角承受所有存活怪物攻击力总和的 30%。</summary>
    internal static void ApplyEffectActivation(Equipment weapon, long nowMs)
    {
        SchedulePlayerBuffAnimation(weapon, nowMs);
        ApplyEffectWeaponAction(weapon, nowMs);
        if (attackTarget is null || !attackTarget.IsAlive)
        {
            return;
        }

        var attackers = monsters.Where(monster => monster.IsAlive).ToList();
        var totalMonsterAttack = attackers.Sum(monster => monster.Attack);
        var selfDamage = Math.Max(1, (int)Math.Round(totalMonsterAttack * EffectUseSelfDamageRatio, MidpointRounding.AwayFromZero));
        DamagePlayer(selfDamage, null, nowMs);
        damageNumbers.Add(new DamageNumber
        {
            Value = selfDamage,
            X = PlayerCenterX + 90f,
            Y = PlayerImageY + 120f,
            StartMs = nowMs,
        });

        if (!HasThornGauntlet || !permanentEffectActive)
        {
            return;
        }

        // 本次伤害视为来自所有存活怪物，每只怪物按自己的伤害贡献分别受到反伤。
        foreach (var monster in attackers)
        {
            var contribution = Math.Max(1, (int)Math.Round(monster.Attack * EffectUseSelfDamageRatio, MidpointRounding.AwayFromZero));
            ApplyReflectDamage(monster, contribution, nowMs);
        }
    }


    /// <summary>人物 buff 图标按发动顺序错开 240ms 启动，相邻动画保留一半时长的重叠。</summary>
    internal static void SchedulePlayerBuffAnimation(Equipment weapon, long nowMs)
    {
        var startMs = Math.Max(nowMs, nextPlayerBuffStartMs);
        playerBuffStartedMs[weapon.Id] = startMs;
        nextPlayerBuffStartMs = startMs + PlayerBuffStaggerMs;
    }


    internal static Equipment? FindUnusedWeapon()
    {
        for (var step = 0; step < equippedSlots.Length; step++)
        {
            var index = (weaponCursor + step) % equippedSlots.Length;
            var weapon = equippedSlots[index];
            // 先机/常驻不参与攻击轮转；普通效果装备与武器一样轮到就发动。
            if (weapon is null || usedThisCycle.Contains(weapon) ||
                (weapon.Tags.Contains(EquipTag.Effect) && weapon.EffectKind != EquipEffectKind.Normal))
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

        ApplyAttackImpactCore();
    }


    /// <summary>本轮武器全部释放且仍有可结算的中毒时，在最后一段攻击动画结束后延迟结算。</summary>
    internal static bool ShouldSettlePoisonAtRoundEnd()
    {
        if (!monsters.Any(monster => monster.IsAlive && monster.PoisonStacks > 0))
        {
            return false;
        }

        return equippedSlots
            .OfType<Equipment>()
            .Where(weapon => !weapon.Tags.Contains(EquipTag.Effect) || weapon.EffectKind == EquipEffectKind.Normal)
            .All(weapon => usedThisCycle.Contains(weapon));
    }


    internal static void ApplyAttackImpactCore()
    {
        var nowMs = Environment.TickCount64;

        // 森林系装备：牙刃（单体+易伤）、长弓（三连发）、其余为效果装备（无伤害、不受反击）。
        if (attackWeapon == MoonFangBlade)
        {
            ApplyMoonFangHit(nowMs);
            return;
        }

        if (attackWeapon == AncientBow)
        {
            ApplyAncientBowShots(nowMs);
            return;
        }

        if (attackWeapon is not null && attackWeapon.Tags.Contains(EquipTag.Effect))
        {
            // 普通效果装备：轮到它时发动（无伤害、不受反击，但要付使用代价）。
            ApplyEffectActivation(attackWeapon, nowMs);
            return;
        }

        if (attackWeapon == MagicWand)
        {
            // 魔法杖：对所有存活怪物释放攻击力 50% 的魔法弹，并各自反击一次。
            var baseBoltDamage = Math.Max(1, (int)Math.Round(playerAttack * 0.5f));
            var killCoinGain = 0L;
            boltTargets.Clear();
            foreach (var monster in monsters.Where(monster => monster.IsAlive))
            {
                boltTargets.Add(monster);
                var boltDamage = VulnerableDamage(monster, baseBoltDamage);
                monster.Hp = Math.Max(0, monster.Hp - boltDamage);
                monster.HitShakeStartedMs = nowMs;
                TryApplyPoison(monster);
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
            ApplyGroupCounter(boltTargets, nowMs);

            AwardMonsterKillCoins(killCoinGain);
            return;
        }

        if (attackWeapon == Pistol)
        {
            // 手枪：对单体连射 3 发，每发 40% 攻击力伤害（合计 120%）。
            // 三发各飘一个数字，时间错开 120ms，位置错开±30px。
            // 算一次攻击，只受到一次反击（怪物 100% 攻击力）。
            var pistolTarget = attackTarget!;
            var perShotDamage = VulnerableDamage(pistolTarget, Math.Max(1, (int)Math.Round(playerAttack * 0.4f)));
            var totalDamage = perShotDamage * 3;
            pistolTarget.Hp = Math.Max(0, pistolTarget.Hp - totalDamage);
            pistolTarget.HitShakeStartedMs = nowMs;
            TryApplyPoison(pistolTarget);

            if (!pistolTarget.IsAlive)
            {
                AwardMonsterKillCoins(GetMonsterKillCoinReward());
                if (pistolTarget == markedTarget) markedTarget = null;
            }

            DamagePlayer(pistolTarget.Attack, pistolTarget, nowMs);

            // 毒囊：每一次伤害都叠一层毒，手枪三发就是三层。
            TryApplyPoison(pistolTarget);
            TryApplyPoison(pistolTarget);

            // 3 个伤害飘字：位置错开 + 时间错开，模拟三发子弹各自命中。
            var baseX = pistolTarget.CenterX;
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
                Value = pistolTarget.Attack,
                X = PlayerCenterX + 90f,
                Y = PlayerImageY + 120f,
                StartMs = nowMs,
            });
            return;
        }

        var swordTarget = attackTarget!;
        var swordDamage = VulnerableDamage(swordTarget, playerAttack);
        swordTarget.Hp = Math.Max(0, swordTarget.Hp - swordDamage);
        swordTarget.HitShakeStartedMs = nowMs;
        TryApplyPoison(swordTarget);

        if (!swordTarget.IsAlive)
        {
            AwardMonsterKillCoins(GetMonsterKillCoinReward());
            if (swordTarget == markedTarget)
            {
                markedTarget = null;
            }
        }

        // 攻击必然互相扣血：即使本次攻击把怪物打死，主角也要承受该怪物的伤害。
        DamagePlayer(swordTarget.Attack, swordTarget, nowMs);

        // 双方扣血都飘一个数字，数值就是本次实际扣掉的血量。
        damageNumbers.Add(new DamageNumber
        {
            Value = swordDamage,
            X = swordTarget.CenterX,
            Y = MonsterCenterY - MonsterHeight / 2f + 40f,
            StartMs = nowMs,
        });
        damageNumbers.Add(new DamageNumber
        {
            Value = swordTarget.Attack,
            X = PlayerCenterX + 90f,
            Y = PlayerImageY + 120f,
            StartMs = nowMs,
        });
    }


    // ===== 森林系装备（啸月牙刃/孤狼之戒/森源长弓/古树之心/刺藤护手/蚀心毒囊）结算 =====

    /// <summary>易伤：被牙刃标记的目标受到的所有伤害 +20%（不叠加）。</summary>
    internal static int VulnerableDamage(Monster? monster, int damage)
    {
        if (monster is null || !monster.Vulnerable)
        {
            return damage;
        }

        return Math.Max(1, (int)Math.Round(damage * (1f + VulnerabilityDamageRatio), MidpointRounding.AwayFromZero));
    }


    /// <summary>蚀心毒囊：每次命中叠 1 层中毒，最多 10 层。</summary>
    internal static void TryApplyPoison(Monster monster)
    {
        // 毒囊属于先机装备：只有本轮已发动（buff 生效）时才附带中毒。
        if (!HasEffectBuff(VenomSac))
        {
            return;
        }

        monster.PoisonStacks = Math.Min(PoisonMaxStacks, monster.PoisonStacks + 1);
    }


    /// <summary>中毒结算：每层造成目标生命上限 2% 的毒伤，每层不超过当前攻击力的 50%。</summary>
    internal static void TickPoisonStacks()
    {
        var nowMs = Environment.TickCount64;
        var cap = Math.Max(1, (int)Math.Round(playerAttack * PoisonStackAttackCapRatio, MidpointRounding.AwayFromZero));
        foreach (var monster in monsters.Where(monster => monster.IsAlive && monster.PoisonStacks > 0))
        {
            var perStack = (int)Math.Round(monster.MaxHp * PoisonPerStackHpRatio, MidpointRounding.AwayFromZero);
            var damage = Math.Max(1, Math.Min(perStack, cap)) * monster.PoisonStacks;
            monster.Hp = Math.Max(0, monster.Hp - damage);
            monster.HitShakeStartedMs = nowMs;
            damageNumbers.Add(new DamageNumber
            {
                Value = damage,
                X = monster.CenterX,
                Y = MonsterCenterY - MonsterHeight / 2f + 40f,
                StartMs = nowMs,
            });
            if (!monster.IsAlive)
            {
                AwardMonsterKillCoins(GetMonsterKillCoinReward());
                if (monster == markedTarget)
                {
                    markedTarget = null;
                }
            }
        }
    }


    /// <summary>主角受伤统一入口：扣血，并在装备刺藤护手时把 20% 伤害返还给来源怪物。</summary>
    internal static void DamagePlayer(int amount, Monster? source, long nowMs)
    {
        if (amount <= 0)
        {
            return;
        }

        playerHp = Math.Max(0, playerHp - amount);
        if (source is null || !HasThornGauntlet || !permanentEffectActive || !source.IsAlive)
        {
            return;
        }

        ApplyReflectDamage(source, amount, nowMs);
    }


    /// <summary>刺藤护手反弹：把伤害的 20% 打回怪物。</summary>
    internal static void ApplyReflectDamage(Monster monster, int incomingDamage, long nowMs)
    {
        var reflect = Math.Max(1, (int)Math.Round(incomingDamage * ThornReflectRatio, MidpointRounding.AwayFromZero));
        monster.Hp = Math.Max(0, monster.Hp - reflect);
        monster.HitShakeStartedMs = nowMs;
        // 反伤飘字放在普通攻击伤害下方，避免同帧重叠。
        damageNumbers.Add(new DamageNumber
        {
            Value = reflect,
            X = monster.CenterX,
            Y = MonsterCenterY - MonsterHeight / 2f + 100f,
            StartMs = nowMs,
        });
        if (!monster.IsAlive)
        {
            AwardMonsterKillCoins(GetMonsterKillCoinReward());
            if (monster == markedTarget)
            {
                markedTarget = null;
            }
        }
    }


    /// <summary>群体武器的反击：主角承受目标攻击力总和的一半，护手按每只怪的贡献分别反弹。</summary>
    internal static void ApplyGroupCounter(List<Monster> hitMonsters, long nowMs)
    {
        var counterTotal = hitMonsters.Sum(monster => monster.Attack);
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

        if (!HasThornGauntlet || !permanentEffectActive)
        {
            return;
        }

        foreach (var monster in hitMonsters.Where(monster => monster.IsAlive))
        {
            var contribution = (int)Math.Round(monster.Attack * 0.5f, MidpointRounding.AwayFromZero);
            if (contribution > 0)
            {
                ApplyReflectDamage(monster, contribution, nowMs);
            }
        }
    }


    /// <summary>啸月牙刃：造成 100% 攻击伤害，并给目标挂上 20% 易伤（不叠加）。</summary>
    internal static void ApplyMoonFangHit(long nowMs)
    {
        if (attackTarget is null)
        {
            return;
        }

        var damage = VulnerableDamage(attackTarget, playerAttack);
        attackTarget.Hp = Math.Max(0, attackTarget.Hp - damage);
        attackTarget.HitShakeStartedMs = nowMs;
        attackTarget.Vulnerable = true;
        TryApplyPoison(attackTarget);

        if (!attackTarget.IsAlive)
        {
            AwardMonsterKillCoins(GetMonsterKillCoinReward());
            if (attackTarget == markedTarget)
            {
                markedTarget = null;
            }
        }

        DamagePlayer(attackTarget.Attack, attackTarget, nowMs);
        damageNumbers.Add(new DamageNumber
        {
            Value = damage,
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


    /// <summary>森源长弓：三连发（80%/20%/20%），优先命中不同目标，群体反击减半。</summary>
    internal static void ApplyAncientBowShots(long nowMs)
    {
        var targets = new List<Monster>();
        if (attackTarget is not null && attackTarget.IsAlive)
        {
            targets.Add(attackTarget);
        }

        foreach (var monster in monsters.Where(monster => monster.IsAlive && !targets.Contains(monster)))
        {
            if (targets.Count >= BowShotCount)
            {
                break;
            }

            targets.Add(monster);
        }

        if (targets.Count == 0)
        {
            return;
        }

        // 记录本次三连发的目标，供箭矢绘制复用。
        boltTargets.Clear();
        boltTargets.AddRange(targets);

        for (var shot = 0; shot < BowShotCount; shot++)
        {
            // 目标不足 3 只时，多出来的箭继续打默认目标。
            var target = targets[shot % targets.Count];
            var ratio = shot == 0 ? BowFirstShotRatio : BowFollowShotRatio;
            var damage = VulnerableDamage(target, Math.Max(1, (int)Math.Round(playerAttack * ratio)));
            target.Hp = Math.Max(0, target.Hp - damage);
            target.HitShakeStartedMs = nowMs;
            TryApplyPoison(target);

            if (!target.IsAlive)
            {
                AwardMonsterKillCoins(GetMonsterKillCoinReward());
                if (target == markedTarget)
                {
                    markedTarget = null;
                }
            }

            damageNumbers.Add(new DamageNumber
            {
                Value = damage,
                X = target.CenterX,
                Y = MonsterCenterY - MonsterHeight / 2f + 40f,
                StartMs = nowMs + (long)(shot * BowShotStaggerMs),
            });
        }

        ApplyGroupCounter(targets, nowMs);
    }


    /// <summary>效果装备的回合动作：古树之心回血，其余装备只是旋转展示（无伤害、不受反击）。</summary>
    internal static void ApplyEffectWeaponAction(Equipment weapon, long nowMs)
    {
        if (weapon != AncientHeart || playerHp >= playerMaxHp)
        {
            return;
        }

        var heal = Math.Max(1, (int)Math.Round(playerMaxHp * AncientHeartHealRatio, MidpointRounding.AwayFromZero));
        var before = playerHp;
        playerHp = Math.Min(playerMaxHp, playerHp + heal);
        var healed = playerHp - before;
        if (healed <= 0)
        {
            return;
        }

        // 回血与发动装备的自伤同帧出现，左右分开避免飘字重叠。
        damageNumbers.Add(new DamageNumber
        {
            Value = healed,
            X = PlayerCenterX - 90f,
            Y = PlayerImageY + 120f,
            StartMs = nowMs,
            IsHeal = true,
        });
    }


    internal static Equipment? WeaponById(int id)
    {
        if (NoviceSword.Id == id) return NoviceSword;
        if (MagicWand.Id == id) return MagicWand;
        if (Pistol.Id == id) return Pistol;
        if (MoonFangBlade.Id == id) return MoonFangBlade;
        if (LoneWolfRing.Id == id) return LoneWolfRing;
        if (AncientBow.Id == id) return AncientBow;
        if (AncientHeart.Id == id) return AncientHeart;
        if (ThornGauntlet.Id == id) return ThornGauntlet;
        if (VenomSac.Id == id) return VenomSac;
        if (EquipmentTemplate.Id == id) return EquipmentTemplate;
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
                     : attackWeapon == MoonFangBlade ? MoonFangAttackDurationMs
                     : attackWeapon == AncientBow ? AncientBowAttackDurationMs
                     : attackWeapon.Tags.Contains(EquipTag.Effect) ? EffectSpinDurationMs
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

        // 先机/常驻装备的发动动画在主绘制里播放（见 DrawEffectBursts）。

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

        if (attackWeapon == MoonFangBlade)
        {
            DrawMoonFangAttack(target, nowMs, attackWeapon);
            return;
        }

        if (attackWeapon == AncientBow)
        {
            DrawAncientBowAttack(target, nowMs, attackWeapon);
            return;
        }

        if (attackWeapon.Tags.Contains(EquipTag.Effect))
        {
            DrawEffectSpin(target, nowMs, attackWeapon);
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

        foreach (var fireAt in PistolFireMomentMs)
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


    /// <summary>啸月牙刃特效：在装备栏旋转三圈 → 从主角冲向怪物 → 回到装备位。</summary>
    internal static void DrawMoonFangAttack(Canvas target, long nowMs, Equipment weapon)
    {
        if (attackTarget is null)
        {
            return;
        }

        var progress = GetAttackProgress(nowMs);
        var slot = EquipmentSlots[GetEquippedSlotIndex(weapon)];
        var targetPoint = new PointF(attackTarget!.CenterX, MonsterCenterY);
        const float spinMs = 180f;                              // 旋转段固定 180ms
        const float travelSpeedPxPerMs = 4f;                    // 出屏与返程统一 4px/ms
        const float offScreenMargin = 240f;

        // 旋转量 = 飞行方向角 − 刃尖基准角（基准角由图标像素实测：刃尖位于中心左下方约 115°）。
        var dashDirection = ToDegrees(MathF.Atan2(targetPoint.Y - slot.Y, targetPoint.X - slot.X));
        var aimAngle = dashDirection - MoonFangTipAngle + MoonFangAimOffsetDegrees;

        // 旋转两圈多一点：最后一小段正好把中线转到对准怪物。
        var spinTotal = 720f + NormalizeAngle(aimAngle - weapon.SlotAngle);

        // 冲刺终点：沿「装备位 → 怪物」方向，取最近的屏幕边界（真正飞出屏幕的距离）。
        var offsetX = targetPoint.X - slot.X;
        var offsetY = targetPoint.Y - slot.Y;
        var distance = MathF.Max(1f, MathF.Sqrt(offsetX * offsetX + offsetY * offsetY));
        var unitX = offsetX / distance;
        var unitY = offsetY / distance;
        var exitDistance = float.MaxValue;
        if (unitX < -0.001f) exitDistance = MathF.Min(exitDistance, (-offScreenMargin - slot.X) / unitX);
        if (unitX > 0.001f) exitDistance = MathF.Min(exitDistance, (DesignWidth + offScreenMargin - slot.X) / unitX);
        if (unitY < -0.001f) exitDistance = MathF.Min(exitDistance, (-offScreenMargin - slot.Y) / unitY);
        if (unitY > 0.001f) exitDistance = MathF.Min(exitDistance, (DesignHeight + offScreenMargin - slot.Y) / unitY);
        if (exitDistance == float.MaxValue || exitDistance <= 0f)
        {
            exitDistance = distance;
        }

        var exitPoint = new PointF(slot.X + unitX * exitDistance, slot.Y + unitY * exitDistance);

        // 回收起点：按装备栏位置取最近的边框（左半屏的槽位从左边框外回来），与打哪只怪无关。
        var returnStart = new PointF(
            slot.X < DesignWidth / 2f ? -offScreenMargin : DesignWidth + offScreenMargin,
            slot.Y);
        var returnAimAngle = ToDegrees(MathF.Atan2(slot.Y - returnStart.Y, slot.X - returnStart.X)) - MoonFangTipAngle;

        // 出屏与返程都按 4px/ms 走；若总里程超出动画周期，按比例压缩（正常三只怪都不会触发）。
        var returnOffsetX = slot.X - returnStart.X;
        var returnOffsetY = slot.Y - returnStart.Y;
        var returnDistance = MathF.Sqrt(returnOffsetX * returnOffsetX + returnOffsetY * returnOffsetY);
        var dashTravelMs = exitDistance / travelSpeedPxPerMs;
        var returnTravelMs = returnDistance / travelSpeedPxPerMs;
        var travelBudgetMs = MoonFangAttackDurationMs - spinMs;
        var travelScale = dashTravelMs + returnTravelMs > travelBudgetMs
            ? travelBudgetMs / (dashTravelMs + returnTravelMs)
            : 1f;
        var spinEnd = spinMs / MoonFangAttackDurationMs;
        var dashEnd = spinEnd + dashTravelMs * travelScale / MoonFangAttackDurationMs;

        PointF position;
        float angle;
        if (progress < spinEnd)
        {
            var t = progress / spinEnd;
            position = slot;
            angle = weapon.SlotAngle + spinTotal * t;
        }
        else if (progress < dashEnd)
        {
            // 已经是瞄准角度，冲刺期间不再旋转。
            var t = (progress - spinEnd) / (dashEnd - spinEnd);
            position = Lerp(slot, exitPoint, t);
            angle = weapon.SlotAngle + spinTotal;
        }
        else
        {
            // 从屏幕外匀速飞回装备位，中线沿飞行方向。
            var t = (progress - dashEnd) / (1f - dashEnd);
            position = Lerp(returnStart, slot, t);
            angle = returnAimAngle;
        }

        target.SaveState();
        target.Translate(position.X, position.Y);
        target.RotateDegrees(angle);
        target.DrawImage(
            weapon.Icon,
            -weapon.SlotWidth / 2f,
            -weapon.SlotHeight / 2f,
            weapon.SlotWidth,
            weapon.SlotHeight);
        target.RestoreState();
    }


    /// <summary>把角度规整到 [0, 360)，旋转总角度计算用。</summary>
    internal static float NormalizeAngle(float angle)
    {
        var normalized = angle % 360f;
        if (normalized < 0f)
        {
            normalized += 360f;
        }

        return normalized;
    }


    /// <summary>把角度差规整到 (-180, 180]，旋转动画取最短路径用。</summary>
    internal static float ShortestAngleDelta(float from, float to)
    {
        var delta = (to - from) % 360f;
        if (delta > 180f)
        {
            delta -= 360f;
        }
        else if (delta < -180f)
        {
            delta += 360f;
        }

        return delta;
    }


    /// <summary>森源长弓特效：先移到主角身上，再依次向三个目标射出箭矢。</summary>
    internal static void DrawAncientBowAttack(Canvas target, long nowMs, Equipment weapon)
    {
        var progress = GetAttackProgress(nowMs);
        var slot = EquipmentSlots[GetEquippedSlotIndex(weapon)];
        var playerCenter = new PointF(PlayerCenterX, PlayerImageY + PlayerImageHeight / 2f);
        const float moveEnd = 0.28f;
        var bowPosition = progress < moveEnd
            ? Lerp(slot, playerCenter, SmoothStep(progress / moveEnd))
            : playerCenter;

        target.SaveState();
        target.Translate(bowPosition.X, bowPosition.Y);
        target.RotateDegrees(weapon.SlotAngle);
        target.DrawImage(
            weapon.Icon,
            -weapon.SlotWidth / 2f,
            -weapon.SlotHeight / 2f,
            weapon.SlotWidth,
            weapon.SlotHeight);
        target.RestoreState();

        if (progress < moveEnd || boltTargets.Count == 0)
        {
            return;
        }

        // 三支箭按伤害飘字的节奏依次飞出，每支箭在飞行阶段完整播放一次序列帧。
        const float baseArrowWidth = 192f;
        for (var shot = 0; shot < BowShotCount; shot++)
        {
            // 第一支在当前尺寸上再放大 30%，第二、第三支缩小到当前尺寸的 80%。
            var arrowWidth = baseArrowWidth * (shot == 0 ? 1.3f : 0.8f);
            var arrowHeight = arrowWidth * ArrowFrameHeight / ArrowFrameWidth;
            var target2 = boltTargets[shot % boltTargets.Count];
            var startT = moveEnd + shot * 0.12f;
            var endT = startT + 0.24f;
            if (progress < startT)
            {
                continue;
            }

            var flightProgress = Math.Clamp((progress - startT) / (endT - startT), 0f, 1f);
            var t = SmoothStep(flightProgress);
            var destination = new PointF(target2.CenterX, MonsterCenterY);
            var position = Lerp(playerCenter, destination, t);
            var angle = ToDegrees(MathF.Atan2(destination.Y - playerCenter.Y, destination.X - playerCenter.X));
            var frameIndex = Math.Min(ArrowFrameCount - 1, (int)(flightProgress * ArrowFrameCount));
            var frameX = frameIndex % ArrowFrameColumns * ArrowFrameWidth;
            var frameY = frameIndex / ArrowFrameColumns * ArrowFrameHeight;

            target.SaveState();
            target.Translate(position.X, position.Y);
            target.RotateDegrees(angle);
            target.DrawImage(
                ArrowImage,
                frameX,
                frameY,
                ArrowFrameWidth,
                ArrowFrameHeight,
                -arrowWidth / 2f,
                -arrowHeight / 2f,
                arrowWidth,
                arrowHeight);
            target.RestoreState();
        }
    }


    /// <summary>先机/常驻装备的发动动画：在各自装备栏位置旋转三圈，动画时长与攻击特效一致。</summary>
    internal static void DrawEffectBursts(Canvas target, long nowMs)
    {
        foreach (var weapon in equippedSlots)
        {
            if (weapon is null || !weapon.Tags.Contains(EquipTag.Effect))
            {
                continue;
            }

            if (!effectBurstStartedMs.TryGetValue(weapon.Id, out var startedMs))
            {
                continue;
            }

            var elapsed = nowMs - startedMs;
            if (elapsed < 0 || elapsed > EffectSpinDurationMs)
            {
                continue;
            }

            var progress = elapsed / (float)EffectSpinDurationMs;
            var slot = EquipmentSlots[GetEquippedSlotIndex(weapon)];
            var angle = weapon.SlotAngle + 1080f * progress;

            target.SaveState();
            target.Translate(slot.X, slot.Y);
            target.RotateDegrees(angle);
            target.DrawImage(
                weapon.Icon,
                -weapon.SlotWidth / 2f,
                -weapon.SlotHeight / 2f,
                weapon.SlotWidth,
                weapon.SlotHeight);
            target.RestoreState();
        }
    }


    /// <summary>效果装备特效：在装备栏原地旋转三圈。</summary>
    internal static void DrawEffectSpin(Canvas target, long nowMs, Equipment weapon)
    {
        var progress = GetAttackProgress(nowMs);
        var slot = EquipmentSlots[GetEquippedSlotIndex(weapon)];
        var angle = weapon.SlotAngle + 1080f * progress;

        target.SaveState();
        target.Translate(slot.X, slot.Y);
        target.RotateDegrees(angle);
        target.DrawImage(
            weapon.Icon,
            -weapon.SlotWidth / 2f,
            -weapon.SlotHeight / 2f,
            weapon.SlotWidth,
            weapon.SlotHeight);
        target.RestoreState();
    }
}
#endif
