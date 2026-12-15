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

/// <summary>
/// 黑白极简 2D 竖版闯关游戏（新手教程）。
/// 步骤 2：点击画面攻击，主角从左到右攻击怪物；怪物死亡变成墓碑，主角死亡返回上一关。
/// 布局参考 res/pic/main.png：顶部关卡信息、怪物位、主角、装备位、底部选项。
/// </summary>
public sealed class CanvasGame : IGameClass
{
    internal enum Phase
    {
        Idle,
        Attacking,
        LevelClear,
        ChestDrop,
        ChestReady,
        ChestOpening,
        ItemReveal,
        ItemFly,
        Walking,
        MonsterDrop,
        MonsterExit,
        Dead,
        TutorialClear,
        // 开局引导：展示魔法少女说明，点击后才开始自动战斗。
        IntroGuide,
        // 第二关结束后暂停游戏，引导玩家把武器强化到 3 级。
        EnhanceGuide,
        // 进入第 1 章前暂停游戏，魔法少女赠送简易魔法杖。
        WeaponGiftGuide,
    }

    internal enum EquipTag
    {
        Single,
        Group,
        Effect,
    }

    /// <summary>装备的作战距离：近战会撞向怪物，远程主角原地施放。</summary>
    internal enum EquipRange
    {
        Melee,
        Ranged,
    }

    /// <summary>效果类装备的发动时机。</summary>
    internal enum EquipEffectKind
    {
        /// <summary>普通：和武器一样，轮到自己的轮次时发动。</summary>
        Normal,
        /// <summary>先机：每轮最优先发动，效果为临时 buff（默认持续 1 轮，每轮重新获得）。</summary>
        Priority,
        /// <summary>常驻：首轮发动一次，效果持续到死亡或通过当前关。</summary>
        Permanent,
    }

    /// <summary>宝箱里掉落的奖励类型。</summary>
    internal enum RewardKind
    {
        None,
        NoviceSword,
        Coins,
        Crystal,
        Pistol,
    }

    /// <summary>装备参数：编号、标签、属性、技能、特效、简介，后续装备沿用同一结构。</summary>
    internal sealed class Equipment
    {
        public int Id { get; init; }
        public string Name { get; init; } = "";
        public EquipTag[] Tags { get; init; } = Array.Empty<EquipTag>();
        public int AttackBonus { get; init; }
        public int MaxHpBonus { get; init; }
        public string Skill { get; init; } = "";
        public string Effect { get; init; } = "";
        public string Description { get; init; } = "";
        // 装备栏与详情里使用的图标和显示尺寸；SlotAngle 为装备栏中的默认旋转角度。
        public GameCore.ResourceType.Image Icon { get; init; }
        // 碎片图标（piece 拼图块 + 武器缩略图合成）。
        public GameCore.ResourceType.Image ShardIcon { get; init; } = null!;
        // 背包专用高质量缩略图，避免直接实时缩小原图造成锯齿。
        public GameCore.ResourceType.Image BackpackIcon { get; init; } = null!;
        public float SlotAngle { get; init; }
        public float SlotWidth { get; init; } = 210f;
        public float SlotHeight { get; init; } = 77f;
        // 强化等级：每级额外获得一份基础属性。
        public int EnhanceLevel { get; set; }
        // 下一次强化需要的金币：每把武器独立计算，首次为基础费用，之后逐次递增。
        public long EnhanceCost { get; set; } = EnhanceBaseCost;
        // 品阶：默认 0 阶，每升一阶武器属性 ×1.1（阶乘）。
        public int Grade { get; set; }
        // 注灵等级：已经连续注灵至 100% 的最大品阶；0 表示尚未注满任何一阶。
        public int InfusionLevel { get; set; }
        // 注灵百分比：InfusionLevel 下一阶的当前进度；全部注满时固定为 0。
        public float InfusionPercent { get; set; }
        /// <summary>效果类装备分类：普通=轮到自己时发动；先机=每轮优先发动（临时效果）；常驻=首轮发动后持续到死亡或过关。</summary>
        public EquipEffectKind EffectKind { get; init; } = EquipEffectKind.Normal;
        /// <summary>先机类临时效果持续轮数，默认 1 轮（后续多轮效果每轮叠加）。</summary>
        public int EffectRounds { get; init; } = 1;
        /// <summary>作战距离：近战（新手剑）会撞向怪物；远程（默认）主角原地不动。</summary>
        public EquipRange Range { get; init; } = EquipRange.Ranged;
        /// <summary>品阶倍率：已满注灵阶每阶 ×1.2，当前注灵阶按百分比放大 10% 加成，其余阶 ×1.1。</summary>
        public float GradeMultiplier => GetGradeMultiplier(Grade);

        /// <summary>计算指定品阶下的倍率，升阶预览沿用当前注灵进度。</summary>
        public float GetGradeMultiplier(int grade)
        {
            grade = Math.Max(0, grade);
            var fullInfusionLevel = Math.Clamp(InfusionLevel, 0, grade);
            var multiplier = (float)Math.Pow(1.2, fullInfusionLevel);
            if (fullInfusionLevel < grade)
            {
                // 注灵只放大本阶那 10% 的加成：100% 时 10%→20%，50% 时 10%→15%。
                multiplier *= 1f + 0.1f * (1f + Math.Clamp(InfusionPercent, 0f, 100f) / 100f);
                // 注灵阶之后仍按每阶 1.1 累乘。
                multiplier *= (float)Math.Pow(1.1, grade - fullInfusionLevel - 1);
            }
            return multiplier;
        }
        /// <summary>实际攻击加成 = 基础 × (1 + EnhanceLevel) × GradeMultiplier。</summary>
        public int EffectiveAttackBonus =>
            (int)Math.Round(AttackBonus * (1 + EnhanceLevel) * GradeMultiplier);
        /// <summary>实际血量加成 = 基础 × (1 + EnhanceLevel) × GradeMultiplier。</summary>
        public int EffectiveMaxHpBonus =>
            (int)Math.Round(MaxHpBonus * (1 + EnhanceLevel) * GradeMultiplier);
        public string TagText => string.Join("、", Tags.Select(TagToText));

        internal static string TagToText(EquipTag tag)
        {
            return tag switch
            {
                EquipTag.Single => "单体",
                EquipTag.Group => "群体",
                _ => "效果",
            };
        }
    }

    internal sealed class Decor
    {
        public required GameCore.ResourceType.Image Image { get; init; }
        public float X { get; init; }
        public float BaseY { get; init; }
        public float Width { get; init; }
        public float Height { get; init; }
    }

    // 怪物源图像素尺寸：绘制时保持 renderW = MonsterWidth * RenderScale 不变，
    // 仅按比例推导 renderH，避免宽图（如金矿中图 565x298，原比例 1.90 被压成 1.44）垂直变形。
    internal const float SlimeImgW = 514f, SlimeImgH = 367f;
    internal const float EliteSlimeImgW = 635f, EliteSlimeImgH = 441f;
    internal const float SlimeKingImgW = 512f, SlimeKingImgH = 343f;
    internal const float SlimeEmperorImgW = 512f, SlimeEmperorImgH = 508f;
    internal const float GoldSmallImgW = 408f, GoldSmallImgH = 274f;
    internal const float GoldMediumImgW = 565f, GoldMediumImgH = 298f;
    internal const float GoldLargeImgW = 653f, GoldLargeImgH = 394f;
    internal const float GoldHugeImgW = 782f, GoldHugeImgH = 527f;

    /// <summary>一套怪物皮肤的 4 级阶梯：普通 → 精英 → 王 → 皇帝（配合关卡分段使用）。</summary>
    internal sealed class MonsterSkin
    {
        public MonsterSkin(GameCore.ResourceType.Image image, float imgW, float imgH)
        {
            Image = image;
            ImgW = imgW;
            ImgH = imgH;
        }

        public GameCore.ResourceType.Image Image { get; }
        public float ImgW { get; }
        public float ImgH { get; }
    }

    internal sealed class Monster
    {        public float CenterX { get; init; }
        public bool IsElite { get; init; }
        /// <summary>怪物外观；主线史莱姆默认，无尽矿坑按体型切换金矿图。</summary>
        public GameCore.ResourceType.Image Image { get; init; } = SlimeImage;
        /// <summary>渲染尺寸倍率：金矿按小/中/大/巨逐级放大。</summary>
        public float RenderScale { get; init; } = 1f;
        /// <summary>源图像素宽高：等比推导 renderH，避免怪物被拉伸。默认史莱姆尺寸。</summary>
        public float ImgW { get; init; } = SlimeImgW;
        public float ImgH { get; init; } = SlimeImgH;
        public int Attack { get; init; } = SlimeAttack;
        public int MaxHp { get; init; } = SlimeMaxHp;
        public int Hp { get; set; } = SlimeMaxHp;
        public bool IsAlive => Hp > 0;
        /// <summary>本只怪物最近一次受击的时间戳；群体攻击时每只各自触发震动。</summary>
        public long HitShakeStartedMs { get; set; }
        /// <summary>易伤：被啸月牙刃标记后受到的伤害 +20%，不叠加。</summary>
        public bool Vulnerable { get; set; }
        /// <summary>中毒层数（0~10）：每次玩家攻击结束后按层结算毒伤。</summary>
        public int PoisonStacks { get; set; }
    }

    /// <summary>一次扣血的飘字：在受击位置向上飘并淡出。</summary>
    internal sealed class DamageNumber
    {
        public int Value { get; init; }
        public float X { get; init; }
        public float Y { get; init; }
        public long StartMs { get; init; }
        /// <summary>回血数字用 + 号显示（默认伤害用 - 号）。</summary>
        public bool IsHeal { get; init; }
    }

    internal const float DesignWidth = 1080f;
    internal const float DesignHeight = 1920f;

    internal static Canvas? canvas;
    internal static Page? page;
    internal static int fontId = -1;

    internal static readonly GameCore.ResourceType.Image SlimeImage = new("image/pic/monster/slime.png");
    internal static readonly GameCore.ResourceType.Image EliteSlimeImage = new("image/pic/monster/slime_elite.png");
    // 第 1 章 1-5 起：史莱姆王与史莱姆皇帝。
    internal static readonly GameCore.ResourceType.Image SlimeKingImage = new("image/pic/monster/slime_king.png");
    internal static readonly GameCore.ResourceType.Image SlimeEmperorImage = new("image/pic/monster/slime_emperor.png");

    // 每套皮肤按「普通、精英、王、皇帝」顺序排列，供各章阵容按关卡分段取用。
    internal static readonly MonsterSkin[] SlimeSkins =
    {
        new(SlimeImage, SlimeImgW, SlimeImgH),
        new(EliteSlimeImage, EliteSlimeImgW, EliteSlimeImgH),
        new(SlimeKingImage, SlimeKingImgW, SlimeKingImgH),
        new(SlimeEmperorImage, SlimeEmperorImgW, SlimeEmperorImgH),
    };
    internal static readonly MonsterSkin[] TreantSkins =
    {
        new(new GameCore.ResourceType.Image("image/pic/monster/treant/treant_1.png"), 247f, 285f),
        new(new GameCore.ResourceType.Image("image/pic/monster/treant/treant_2.png"), 324f, 353f),
        new(new GameCore.ResourceType.Image("image/pic/monster/treant/treant_3.png"), 430f, 439f),
        new(new GameCore.ResourceType.Image("image/pic/monster/treant/treant_4.png"), 475f, 511f),
    };
    internal static readonly MonsterSkin[] WolfSkins =
    {
        new(new GameCore.ResourceType.Image("image/pic/monster/wolf/wolf_1.png"), 269f, 253f),
        new(new GameCore.ResourceType.Image("image/pic/monster/wolf/wolf_2.png"), 349f, 332f),
        new(new GameCore.ResourceType.Image("image/pic/monster/wolf/wolf_3.png"), 452f, 416f),
        new(new GameCore.ResourceType.Image("image/pic/monster/wolf/wolf_4.png"), 483f, 471f),
    };

    // 第 2 章基础数值（2-1 的两侧/中间），后续关卡按同一成长曲线放大。
    internal const int ChapterTwoSideAttack = 1000;
    internal const int ChapterTwoSideMaxHp = 2000;
    internal const int ChapterTwoMiddleAttack = 2500;
    internal const int ChapterTwoMiddleMaxHp = 5000;

    // ===== 第 2 章森林系装备（10004~10009）数值 =====
    internal const float LoneWolfAttackRatio = 0.3f;        // 孤狼之戒：攻击 +30%
    internal const float VulnerabilityDamageRatio = 0.2f;   // 易伤：受到伤害 +20%
    internal const float ThornReflectRatio = 0.2f;          // 刺藤护手：反弹所受伤害的 20%
    internal const float AncientHeartHealRatio = 0.1f;      // 古树之心：回复 10% 最大生命
    internal const float PoisonPerStackHpRatio = 0.02f;     // 中毒：每层 2% 怪物生命上限
    internal const float PoisonStackAttackCapRatio = 0.5f;  // 中毒：每层不超过当前攻击力 50%
    internal const int PoisonMaxStacks = 10;                // 中毒最多 10 层
    internal const long PoisonRoundEndDelayMs = 300L;       // 本轮武器动画结束后，延迟结算毒伤
    internal const float BowFirstShotRatio = 0.8f;          // 长弓第一发 80% 攻击力
    internal const float BowFollowShotRatio = 0.2f;         // 长弓后两发各 20% 攻击力
    internal const int BowShotCount = 3;                    // 长弓三连发
    internal const float BowShotStaggerMs = 140f;           // 三发飘字/箭矢的时间间隔
    internal const int ArrowFrameCount = 9;                 // 箭矢序列帧：3×3 图集，每支箭在飞行阶段完整播放
    internal const int ArrowFrameColumns = 3;
    internal const float ArrowFrameWidth = 446f;
    internal const float ArrowFrameHeight = 176f;

    // 效果装备在人物身上的闪灭图标：160ms 淡入、80ms 常亮、240ms 淡出。
    internal static readonly GameCore.ResourceType.Image WolfBuffImage = new("image/pic/equip/buff/wolf.png");
    internal static readonly GameCore.ResourceType.Image SnakeBuffImage = new("image/pic/equip/buff/snake.png");
    internal static readonly GameCore.ResourceType.Image TreeBuffImage = new("image/pic/equip/buff/tree.png");
    internal static readonly GameCore.ResourceType.Image ThornBuffImage = new("image/pic/equip/buff/thorn.png");
    internal const long PlayerBuffFadeInMs = 160L;
    internal const long PlayerBuffHoldMs = 80L;
    internal const long PlayerBuffFadeOutMs = 240L;
    internal const long PlayerBuffDurationMs = PlayerBuffFadeInMs + PlayerBuffHoldMs + PlayerBuffFadeOutMs;
    internal const long PlayerBuffStaggerMs = 240L;
    internal const float PlayerBuffMaxSize = 320f;
    internal const long MoonFangAttackDurationMs = 720L;    // 牙刃：旋转 + 飞出屏幕 + 飞回（周期越短，飞行越快）
    internal const float MoonFangTipAngle = 120f;           // 牙刃图标里刃尖中线相对中心的基准角（像素实测 115°，取 120 更贴合弯刃尖端）
    internal const float MoonFangAimOffsetDegrees = -5f;    // 刃尖瞄准的整体补偿角（负值 = 逆时针微调）
    internal const long AncientBowAttackDurationMs = 1150L; // 长弓：移动到主角 + 三连发
    internal const long EffectSpinDurationMs = 720L;        // 效果装备：在装备栏旋转三圈
    internal const double WeaponDropChance = 0.1;           // 每次通关 10% 概率掉落武器
    internal const float EffectUseSelfDamageRatio = 0.3f;   // 效果装备每轮触发时承受敌方 30% 攻击力
    internal static readonly GameCore.ResourceType.Image DefeatedImage = new("image/pic/monster/tombstone.png");
    // 无尽矿坑：金矿四种体型（小/中/大/巨）。
    internal static readonly GameCore.ResourceType.Image GoldSmallImage = new("image/pic/monster/gold_small.png");
    internal static readonly GameCore.ResourceType.Image GoldMediumImage = new("image/pic/monster/gold_medium.png");
    internal static readonly GameCore.ResourceType.Image GoldLargeImage = new("image/pic/monster/gold_large.png");
    internal static readonly GameCore.ResourceType.Image GoldHugeImage = new("image/pic/monster/gold_huge.png");
    internal static readonly GameCore.ResourceType.Image PlayerImage001 = new("image/pic/people/hero.png");
    internal static readonly GameCore.ResourceType.Image PlayerImage002 = new("image/pic/people/hero_2.png");
    internal static readonly GameCore.ResourceType.Image PlayerImage003 = new("image/pic/people/hero_3.png");
    internal static readonly GameCore.ResourceType.Image PlayerImage004 = new("image/pic/people/hero_4.png");
    internal static readonly GameCore.ResourceType.Image MagicGirlImage = new("image/pic/people/magic_girl.png");
    // 皮肤定义：id、展示名称、图片、解锁条件类型、解锁条件值（通关关卡序号等）。
    internal sealed class AvatarDef
    {
        public int Id { get; init; }
        public string DisplayName { get; init; } = "";
        public required GameCore.ResourceType.Image Image { get; init; }
        // 解锁条件：0=默认解锁；1=通关指定关卡（levelClearRequirement 为 章节*100+关卡序号，如 108=1-8）。
        public int UnlockType { get; init; }
        public int UnlockArg { get; init; }
        // 原图像素尺寸：等比 contain 绘制用，避免把皮肤拉长变形。
        public float ImgW { get; init; }
        public float ImgH { get; init; }
    }
    // 5 个可选皮肤：4 主角默认解锁 + 魔法少女通关 1-8 解锁。ImgW/ImgH 为实测原图像素。
    internal static readonly AvatarDef[] AvatarList =
    {
        new() { Id = 0, DisplayName = "形象1", Image = PlayerImage001, UnlockType = 0, ImgW = 435f, ImgH = 613f },
        new() { Id = 1, DisplayName = "形象2", Image = PlayerImage002, UnlockType = 0, ImgW = 431f, ImgH = 564f },
        new() { Id = 2, DisplayName = "形象3", Image = PlayerImage003, UnlockType = 0, ImgW = 349f, ImgH = 570f },
        new() { Id = 3, DisplayName = "形象4", Image = PlayerImage004, UnlockType = 0, ImgW = 429f, ImgH = 566f },
        new() { Id = 4, DisplayName = "魔法少女", Image = MagicGirlImage, UnlockType = 1, UnlockArg = 105, ImgW = 427f, ImgH = 545f },
    };
    // 兼容旧引用：PlayerImages 等价于 AvatarList.Select(a => a.Image)。
    internal static readonly GameCore.ResourceType.Image[] PlayerImages = AvatarList.Select(a => a.Image).ToArray();
    internal static readonly GameCore.ResourceType.Image GrassImage = new("image/pic/common/grass.png");
    internal static readonly GameCore.ResourceType.Image StoneImage = new("image/pic/common/stone.png");
    internal static readonly GameCore.ResourceType.Image ChestImage = new("image/pic/common/chest.png");
    internal static readonly GameCore.ResourceType.Image SwordImage = new("image/pic/equip/weapon/novice_sword.png");
    internal static readonly GameCore.ResourceType.Image WandImage = new("image/pic/equip/weapon/magic_wand.png");
    internal static readonly GameCore.ResourceType.Image MagicBoltImage = new("image/pic/equip/effect/magic_bolt.png");
    internal static readonly GameCore.ResourceType.Image PistolImage = new("image/pic/equip/weapon/pistol.png");
    internal static readonly GameCore.ResourceType.Image PistolBulletImage = new("image/pic/equip/effect/bullet.png");
    // 通用测试图标：后续各种装备/功能占位图都用它。
    internal static readonly GameCore.ResourceType.Image TestIconImage = new("image/pic/equip/icon/test.png");
    // 第 2 章森林系装备图标。
    internal static readonly GameCore.ResourceType.Image MoonFangIcon = new("image/pic/equip/weapon/moonfang_blade.png");
    internal static readonly GameCore.ResourceType.Image LoneWolfRingIcon = new("image/pic/equip/accessory/lonewolf_ring.png");
    internal static readonly GameCore.ResourceType.Image AncientBowIcon = new("image/pic/equip/weapon/ancient_bow.png");
    internal static readonly GameCore.ResourceType.Image AncientHeartIcon = new("image/pic/equip/accessory/ancient_heart.png");
    internal static readonly GameCore.ResourceType.Image ThornGauntletIcon = new("image/pic/equip/armor/thorn_gauntlet.png");
    internal static readonly GameCore.ResourceType.Image VenomSacIcon = new("image/pic/equip/accessory/venom_sac.png");
    internal static readonly GameCore.ResourceType.Image ArrowImage = new("image/pic/equip/effect/arrow_sheet.png");
    internal static readonly GameCore.ResourceType.Image SwordShardImage = new("image/pic/equip/shard/novice_sword_shard.png");
    internal static readonly GameCore.ResourceType.Image WandShardImage = new("image/pic/equip/shard/magic_wand_shard.png");
    internal static readonly GameCore.ResourceType.Image PistolShardImage = new("image/pic/equip/shard/pistol_shard.png");
    internal static readonly GameCore.ResourceType.Image MoonFangShardImage = new("image/pic/equip/shard/moonfang_blade_shard.png");
    internal static readonly GameCore.ResourceType.Image LoneWolfRingShardImage = new("image/pic/equip/shard/lonewolf_ring_shard.png");
    internal static readonly GameCore.ResourceType.Image AncientBowShardImage = new("image/pic/equip/shard/ancient_bow_shard.png");
    internal static readonly GameCore.ResourceType.Image AncientHeartShardImage = new("image/pic/equip/shard/ancient_heart_shard.png");
    internal static readonly GameCore.ResourceType.Image ThornGauntletShardImage = new("image/pic/equip/shard/thorn_gauntlet_shard.png");
    internal static readonly GameCore.ResourceType.Image VenomSacShardImage = new("image/pic/equip/shard/venom_sac_shard.png");
    internal static readonly GameCore.ResourceType.Image SwordBackpackImage = new("image/pic/equip/backpack/novice_sword.png");
    internal static readonly GameCore.ResourceType.Image WandBackpackImage = new("image/pic/equip/backpack/magic_wand.png");
    internal static readonly GameCore.ResourceType.Image PistolBackpackImage = new("image/pic/equip/backpack/pistol.png");
    internal static readonly GameCore.ResourceType.Image MoonFangBackpackImage = new("image/pic/equip/backpack/moonfang_blade.png");
    internal static readonly GameCore.ResourceType.Image LoneWolfRingBackpackImage = new("image/pic/equip/backpack/lonewolf_ring.png");
    internal static readonly GameCore.ResourceType.Image AncientBowBackpackImage = new("image/pic/equip/backpack/ancient_bow.png");
    internal static readonly GameCore.ResourceType.Image AncientHeartBackpackImage = new("image/pic/equip/backpack/ancient_heart.png");
    internal static readonly GameCore.ResourceType.Image ThornGauntletBackpackImage = new("image/pic/equip/backpack/thorn_gauntlet.png");
    internal static readonly GameCore.ResourceType.Image VenomSacBackpackImage = new("image/pic/equip/backpack/venom_sac.png");
    internal static readonly GameCore.ResourceType.Image GoldImage = new("image/pic/common/gold.png");
    internal static readonly GameCore.ResourceType.Image GearIcon = new("image/pic/common/gear.png");
    internal static readonly GameCore.ResourceType.Image HomeIcon = new("image/pic/common/home.png");
    internal static readonly GameCore.ResourceType.Image MapIcon = new("image/pic/common/map.png");
    internal static readonly GameCore.ResourceType.Image UnlockIcon = new("image/pic/common/unlock.png");
    internal static readonly GameCore.ResourceType.Image LockIcon = new("image/pic/common/lock.png");
    internal static readonly GameCore.ResourceType.Image Lock2Icon = new("image/pic/common/lock_large.png");
    internal static readonly GameCore.ResourceType.Image ArrowLeftIcon = new("image/pic/common/arrow_left.png");
    internal static readonly GameCore.ResourceType.Image ArrowRightIcon = new("image/pic/common/arrow_right.png");
    internal static readonly GameCore.ResourceType.Image DiamondImage = new("image/pic/common/diamond.png");
    internal static readonly GameCore.ResourceType.Image EnhanceArrowImage = new("image/pic/common/enhance_arrow.png");
    // 选中怪物时头顶的下箭头标记（与关卡箭头同一套素材）。
    internal static readonly GameCore.ResourceType.Image MarkedTargetArrow = new("image/pic/common/arrow_down.png");
    internal static readonly GameCore.ResourceType.Image CrystalImage = new("image/pic/common/crystal.png");
    // 增幅水晶：首次通关尾号为 5 或 0 的关卡获得，用于给装备栏加点增幅。
    internal static readonly GameCore.ResourceType.Image AmplifyCrystalImage = new("image/pic/common/amplify_crystal.png");
    internal static readonly GameCore.ResourceType.Image AmplifyEntryImage = new("image/pic/common/amplify_entry.png");
    internal static readonly GameCore.ResourceType.Image LevelUpIcon = new("image/pic/common/level_up.png");
    internal static readonly GameCore.ResourceType.Image SettingsImage = new("image/pic/common/settings.png");
    internal static readonly GameCore.ResourceType.Image[] ButtonIcons = { GearIcon, HomeIcon, MapIcon };
    // —— 世界地图面板素材（放在 ui/image/pic/ 根目录）——
    internal static readonly GameCore.ResourceType.Image MapTopBanner = new("image/pic/maptop.png");
    internal static readonly GameCore.ResourceType.Image MapReturnBtn = new("image/pic/map_cropped/back.png");
    // 地块图用裁剪了白色边缘的版本（保存在 map_cropped/ 子目录）
    internal static readonly GameCore.ResourceType.Image MapPalaceTile = new("image/pic/map_cropped/palace.png");
    internal static readonly GameCore.ResourceType.Image MapSnowTile = new("image/pic/map_cropped/snow.png");
    internal static readonly GameCore.ResourceType.Image MapVolcanoTile = new("image/pic/map_cropped/volcano.png");
    internal static readonly GameCore.ResourceType.Image MapDesertTile = new("image/pic/map_cropped/desert.png");
    internal static readonly GameCore.ResourceType.Image MapForestTile = new("image/pic/map_cropped/forest.png");
    internal static readonly GameCore.ResourceType.Image MapMineTile = new("image/pic/map_cropped/mine.png");
    internal static readonly GameCore.ResourceType.Image MapGrasslandTile = new("image/pic/map_cropped/grassland.png");

    /// <summary>世界地图里的一个地块定义：图片、显示名、屏幕矩形、原图尺寸。</summary>
    internal sealed class MapTileDef
    {
        public required GameCore.ResourceType.Image Image { get; init; }
        public required string DisplayName { get; init; }
        /// <summary>对应章节：1~6 为主线章节；0 表示副本入口（无尽矿坑）。</summary>
        public int Chapter { get; init; }
        /// <summary>底板左（内容区域内的绝对坐标）。</summary>
        public float X { get; init; }
        public float Y { get; init; }
        public float Width { get; init; }
        public float Height { get; init; }
        /// <summary>原图像素尺寸（contain 计算用）。</summary>
        public float ImgW { get; init; }
        public float ImgH { get; init; }
    }

    internal static readonly Equipment NoviceSword = new()
    {
        Id = 10001,
        Name = "新手剑",
        Tags = new[] { EquipTag.Single },
        AttackBonus = 10,
        MaxHpBonus = 50,
        Skill = "造成攻击力100%的伤害",
        Effect = "先从装备位旋转移到主角身上，再撞向怪物",
        Description = "新手冒险者随身携带的小剑。",
        Icon = SwordImage,
        ShardIcon = SwordShardImage,
        BackpackIcon = SwordBackpackImage,
        // 用户旋转后剑图为竖斜方向（裁剪后约 314x513，ratio≈0.612），槽位按等比放大到 120px 宽 → 高≈196。
        SlotAngle = 0f,
        SlotWidth = 120f,
        SlotHeight = 196f,
        Range = EquipRange.Melee,
    };

    /// <summary>装备模板（10000）：占位装备，属性完全沿用新手剑，图标用通用测试图，便于后续套用任意装备。</summary>
    internal static readonly Equipment EquipmentTemplate = new()
    {
        Id = 10000,
        Name = "装备模板",
        Tags = NoviceSword.Tags,
        AttackBonus = NoviceSword.AttackBonus,
        MaxHpBonus = NoviceSword.MaxHpBonus,
        Skill = NoviceSword.Skill,
        Effect = NoviceSword.Effect,
        Description = NoviceSword.Description,
        Icon = TestIconImage,
        ShardIcon = SwordShardImage,
        BackpackIcon = SwordBackpackImage,
        SlotAngle = NoviceSword.SlotAngle,
        SlotWidth = NoviceSword.SlotWidth,
        SlotHeight = NoviceSword.SlotHeight,
    };

    // ===== 第 2 章森林系 6 件装备（编号 10004~10009，暂不投放） =====

    /// <summary>啸月牙刃：单体 100% 伤害并施加 20% 易伤。</summary>
    internal static readonly Equipment MoonFangBlade = new()
    {
        Id = 10004,
        Name = "啸月牙刃",
        Tags = new[] { EquipTag.Single },
        AttackBonus = 10,
        MaxHpBonus = 50,
        Skill = "造成攻击力100%的伤害，并对目标施加20%易伤",
        Effect = "在装备栏旋转三圈后撞向怪物",
        Description = "以森林狼的獠牙淬炼而成的弯刃",
        Icon = MoonFangIcon,
        ShardIcon = MoonFangShardImage,
        BackpackIcon = MoonFangBackpackImage,
        SlotAngle = 0f,
        SlotWidth = 150f,
        SlotHeight = 158f,
    };

    /// <summary>孤狼之戒：装备期间攻击力 +30%。</summary>
    internal static readonly Equipment LoneWolfRing = new()
    {
        Id = 10005,
        Name = "孤狼之戒",
        Tags = new[] { EquipTag.Effect },
        AttackBonus = 10,
        MaxHpBonus = 50,
        Skill = "获得30%攻击加成",
        Effect = "在装备栏旋转三圈",
        Description = "由孤狼的灵魂凝结而成的戒指",
        Icon = LoneWolfRingIcon,
        ShardIcon = LoneWolfRingShardImage,
        BackpackIcon = LoneWolfRingBackpackImage,
        EffectKind = EquipEffectKind.Priority,
        SlotAngle = 0f,
        SlotWidth = 120f,
        SlotHeight = 139f,
    };

    /// <summary>森源长弓：三连发（80%/20%/20%），优先命中不同目标。</summary>
    internal static readonly Equipment AncientBow = new()
    {
        Id = 10006,
        Name = "森源长弓",
        Tags = new[] { EquipTag.Group },
        AttackBonus = 10,
        MaxHpBonus = 50,
        Skill = "三连发：第一发80%攻击力，后两发各20%，优先选择不同目标",
        Effect = "移动到主角身上后连续射出三支箭，优先指向不同目标",
        Description = "取自远古树精的生命枝干制成的长弓",
        Icon = AncientBowIcon,
        ShardIcon = AncientBowShardImage,
        BackpackIcon = AncientBowBackpackImage,
        SlotAngle = 0f,
        SlotWidth = 160f,
        SlotHeight = 170f,
    };

    /// <summary>古树之心：每次行动回复 10% 最大生命。</summary>
    internal static readonly Equipment AncientHeart = new()
    {
        Id = 10007,
        Name = "古树之心",
        Tags = new[] { EquipTag.Effect },
        AttackBonus = 10,
        MaxHpBonus = 50,
        Skill = "恢复自身10%生命值",
        Effect = "在装备栏旋转三圈",
        Description = "远古森林之树遗留下来的生命核心",
        Icon = AncientHeartIcon,
        ShardIcon = AncientHeartShardImage,
        BackpackIcon = AncientHeartBackpackImage,
        SlotAngle = 0f,
        SlotWidth = 130f,
        SlotHeight = 136f,
    };

    /// <summary>刺藤护手：受到伤害时返还 20%。</summary>
    internal static readonly Equipment ThornGauntlet = new()
    {
        Id = 10008,
        Name = "刺藤护手",
        Tags = new[] { EquipTag.Effect },
        AttackBonus = 10,
        MaxHpBonus = 50,
        Skill = "自身受到伤害时返还20%",
        Effect = "在装备栏旋转三圈",
        Description = "由森林深处的古老荆棘编织而成",
        Icon = ThornGauntletIcon,
        ShardIcon = ThornGauntletShardImage,
        BackpackIcon = ThornGauntletBackpackImage,
        EffectKind = EquipEffectKind.Permanent,
        SlotAngle = 0f,
        SlotWidth = 130f,
        SlotHeight = 139f,
    };

    /// <summary>蚀心毒囊：每次攻击附带中毒（最多 10 层）。</summary>
    internal static readonly Equipment VenomSac = new()
    {
        Id = 10009,
        Name = "蚀心毒囊",
        Tags = new[] { EquipTag.Effect },
        AttackBonus = 10,
        MaxHpBonus = 50,
        Skill = "使自身每次攻击附带中毒效果",
        Effect = "在装备栏旋转三圈",
        Description = "森林毒蛇体内凝结的剧毒囊泡",
        Icon = VenomSacIcon,
        ShardIcon = VenomSacShardImage,
        BackpackIcon = VenomSacBackpackImage,
        EffectKind = EquipEffectKind.Priority,
        SlotAngle = 0f,
        SlotWidth = 130f,
        SlotHeight = 152f,
    };


    internal static readonly Equipment MagicWand = new()
    {
        Id = 10002,
        Name = "简易魔法杖",
        Tags = new[] { EquipTag.Group },
        AttackBonus = 10,
        MaxHpBonus = 50,
        Skill = "对所有敌方单位释放攻击力50%的魔法弹",
        Effect = "在装备栏里转一圈并放大100%，然后释放魔法弹，攻击所有怪物",
        Description = "奇怪少女送的神秘武器，意外的趁手",
        Icon = WandImage,
        ShardIcon = WandShardImage,
        BackpackIcon = WandBackpackImage,
        SlotAngle = 0f,
        SlotWidth = 150f,
        SlotHeight = 180f,
    };

    internal static readonly Equipment Pistol = new()
    {
        Id = 10003,
        Name = "制式手枪",
        Tags = new[] { EquipTag.Single },
        AttackBonus = 10,
        MaxHpBonus = 50,
        Skill = "对单体释放3发攻击力40%伤害的子弹",
        Effect = "武器移到主角身上，对着单体连续发三枚子弹",
        Description = "真是个奇怪的地方，这里怎么会有这东西",
        Icon = PistolImage,
        ShardIcon = PistolShardImage,
        BackpackIcon = PistolBackpackImage,
        SlotAngle = -15f,
        SlotWidth = 216f,
        SlotHeight = 135f,
    };

    // 各章武器掉落池：通关按概率掉其中「尚未获得」的一件，碎片也只从已获得的池内武器掉。
    // 必须声明在所有 Equipment 之后，否则静态初始化顺序会让池子里出现 null。
    internal static readonly Equipment[] ChapterOneWeaponPool = { NoviceSword, MagicWand, Pistol };
    internal static readonly Equipment[] ChapterTwoWeaponPool = { MoonFangBlade, LoneWolfRing, AncientBow, AncientHeart, ThornGauntlet, VenomSac };

    // 背景装饰只放在左右边缘，避免与怪物、装备位、底部图标重叠。
    internal static readonly Decor[] Decorations =
    {
        new() { Image = GrassImage, X = 15f, BaseY = 300f, Width = 110f, Height = 79f },
        new() { Image = StoneImage, X = 55f, BaseY = 620f, Width = 95f, Height = 90f },
        new() { Image = GrassImage, X = 950f, BaseY = 340f, Width = 110f, Height = 79f },
        new() { Image = StoneImage, X = 945f, BaseY = 680f, Width = 95f, Height = 90f },
    };

    internal static readonly Color Ink = Color.FromArgb(255, 26, 26, 26);
    internal static readonly Color Paper = Color.FromArgb(255, 248, 248, 248);
    internal static readonly Color Muted = Color.FromArgb(255, 150, 150, 150);

    internal static readonly SolidPaint InkPaint = new(Ink);
    internal static readonly SolidPaint PaperPaint = new(Paper);
    internal static readonly SolidPaint MutedPaint = new(Muted);
    internal static readonly SolidPaint SlotPaint = new(Color.FromArgb(255, 236, 236, 236));

    // —— 面板/弹窗遮罩与底板：颜色固定，预建后每帧复用，避免绘制时反复 new SolidPaint ——
    // 遮罩按 alpha 区分，不同 alpha 必须是各自独立的字段，不能合并，否则视觉会变。
    internal static readonly SolidPaint PanelMaskPaint = new(Color.FromArgb(120, 0, 0, 0));       // 信息/强化/设置/增幅面板遮罩
    internal static readonly SolidPaint LightMaskPaint = new(Color.FromArgb(130, 0, 0, 0));       // 水晶/武器/换装详情遮罩
    internal static readonly SolidPaint DialogMaskPaint = new(Color.FromArgb(140, 0, 0, 0));      // 改名/邮件/兑换/升级面板遮罩
    internal static readonly SolidPaint PopupMaskPaint = new(Color.FromArgb(90, 0, 0, 0));        // 奖励/倒下弹窗遮罩
    internal static readonly SolidPaint AvatarPickerMaskPaint = new(Color.FromArgb(150, 0, 0, 0)); // 形象选择遮罩
    internal static readonly SolidPaint MapMaskPaint = new(Color.FromArgb(180, 0, 0, 0));         // 世界地图遮罩
    internal static readonly SolidPaint GuideFilterPaint = new(Color.FromArgb(170, 0, 0, 0));     // 引导整屏滤镜
    internal static readonly SolidPaint TutorialClearMaskPaint = new(Color.FromArgb(110, 0, 0, 0)); // 0-3 通关弹窗遮罩
    internal static readonly SolidPaint ScrollTrackPaint = new(Color.FromArgb(60, 0, 0, 0));      // 地图滚动条轨道
    internal static readonly SolidPaint ScrollThumbPaint = new(Color.FromArgb(140, 60, 60, 60));  // 地图滚动条拇指
    internal static readonly SolidPaint ProfileScrollTrackPaint = new(Color.FromArgb(255, 226, 226, 226)); // 背包滚动条轨道
    internal static readonly SolidPaint UnlockBackdropPaint = new(Color.FromArgb(160, 248, 248, 248)); // 解锁态锁图标衬底
    internal static readonly SolidPaint ArrowMaskPaint = new(Color.FromArgb(170, 248, 248, 248)); // 不可用选关箭头蒙层
    internal static readonly SolidPaint GearBackdropPaint = new(Color.FromArgb(255, 255, 255, 255)); // 侧栏齿轮白底
    internal static readonly SolidPaint AvatarLockMaskPaint = new(Color.FromArgb(140, 180, 180, 180)); // 未解锁皮肤遮罩
    internal static readonly SolidPaint SettingsBadgePaint = new(Color.FromArgb(255, 70, 70));    // 邮件未读角标
    internal static readonly SolidPaint ButtonDisabledPaint = new(Color.FromArgb(255, 240, 240, 240)); // 增幅不可用圆底
    internal static readonly SolidPaint AmplifyLvDisabledPaint = new(Color.FromArgb(255, 245, 245, 245)); // 增幅 Lv 空槽圆底
    internal static readonly SolidPaint DisabledFlatPaint = new(Color.FromArgb(140, 140, 140, 140)); // 不可用按钮灰底
    internal static readonly SolidPaint DisabledButtonPaint = new(Color.FromArgb(150, 150, 150, 150)); // 邮件灰按钮
    internal static readonly SolidPaint InfusionBarPaint = new(Color.FromArgb(224, 224, 224));    // 注灵进度条非目标行填充
    internal static readonly SolidPaint MailRowClaimedPaint = new(Color.FromArgb(235, 235, 235)); // 已领取邮件行底色
    internal static readonly SolidPaint MailRowUnclaimedPaint = new(Color.FromArgb(250, 246, 236)); // 未领取邮件行底色

    // —— 顶部整体栏：锁 + 左箭头 + 关卡文字 + 右箭头，作为一个整体等距排布 ——
    // 所有位置只由下面这些常量推导，绘制时再包一层 SaveState/RestoreState，
    // 因此宝箱掉落、战斗等任何状态都不会影响整栏布局。
    internal const float LevelBarCenterX = 540f;
    internal const float LevelBarGap = 40f;
    internal const float LevelTextWidth = 330f;
    internal const float LevelArrowSize = 52f;
    internal const float LevelLockSlotWidth = 80f;
    internal const float LevelArrowCenterY = 170f;
    internal const float LevelLockCenterY = 170f;
    internal const float LevelUnlockWidth = 58f;
    internal const float LevelUnlockHeight = 72f;
    internal const float LevelLockWidth = 66f;
    internal const float LevelLockHeight = 72f;
    // 由整栏中心向两侧等距展开：文字两侧、箭头与文字、箭头与锁之间的间距完全一致。
    internal const float LevelArrowLeftCenterX = LevelBarCenterX - LevelTextWidth / 2f - LevelBarGap - LevelArrowSize / 2f;
    internal const float LevelArrowRightCenterX = LevelBarCenterX + LevelTextWidth / 2f + LevelBarGap + LevelArrowSize / 2f;
    internal const float LevelLockCenterX = LevelArrowLeftCenterX - LevelArrowSize / 2f - LevelBarGap - LevelLockSlotWidth / 2f;
    internal const float LevelButtonHitRadius = 52f;

    // 3 只怪物的横向位置：间距 270，避免 260 宽的怪物互相压住。
    internal static readonly float[] MonsterCentersX = { 270f, 540f, 810f };
    internal const float MonsterCenterY = 450f;
    internal const float MonsterWidth = 260f;
    internal const float MonsterHeight = 180f;
    internal const float MonsterHpBarWidth = 160f;

    internal static readonly PointF[] EquipmentSlots =
    {
        new(275f, 964f),
        new(275f, 1200f),
        new(883f, 964f),
        new(883f, 1200f),
        new(555f, 1380f),
    };
    internal const float EquipmentRadius = 82f;

    internal const float PlayerImageX = 415f;
    internal const float PlayerImageY = 820f;
    internal const float PlayerImageWidth = 280f;
    internal const float PlayerImageHeight = 390f;
    internal const float PlayerCenterX = PlayerImageX + PlayerImageWidth / 2f;
    internal const float PlayerCenterY = PlayerImageY + PlayerImageHeight / 2f;

    internal const float StatsTextY = 1282f;

    internal const float ButtonWidth = 290f;
    internal const float ButtonIconY = 1566f;
    // 图标与文字作为整体：统一图标尺寸，文字紧贴其下并水平居中。
    internal const float ButtonIconSize = 136f;
    internal const float ButtonLabelY = 1740f;
    internal static readonly float[] ButtonX = { 80f, 395f, 710f };
    internal static readonly string[] ButtonLabels = { "装备", "家园", "地图" };

    // —— 个人信息面板（布局参考 res/pic/grxx.png）——
    internal const float ProfilePanelX = 90f;
    internal const float ProfilePanelY = 150f;
    internal const float ProfilePanelWidth = 900f;
    internal const float ProfilePanelHeight = 1600f;
    internal const float ProfileCloseCenterX = 935f;
    internal const float ProfileCloseCenterY = 196f;
    internal const float ProfileCloseHitRadius = 38f;
    // 顶部货币栏与关闭图标所在的标题带（面板顶 150），内容整体从 240 起。
    internal const float ProfileHeaderCenterY = ProfilePanelY + 46f;
    internal const float ProfilePortraitX = 130f;
    internal const float ProfilePortraitY = 240f;
    internal const float ProfilePortraitWidth = 340f;
    internal const float ProfilePortraitHeight = 360f;
    internal const float ProfileInfoX = 520f;
    internal const float ProfileInfoY = 240f;
    internal const float ProfileInfoWidth = 420f;
    internal const float ProfileInfoHeight = 360f;
    // 信息框内文字栏：标签左边缘、冒号竖线与数值起点都固定，保证冒号对齐。
    internal const float ProfileInfoLabelX = ProfileInfoX + 42f;
    internal const float ProfileInfoColonX = ProfileInfoLabelX + 78f;
    internal const float ProfileInfoValueX = ProfileInfoColonX + 34f;
    internal const float ProfileWeaponCenterY = 700f;
    internal const float ProfileWeaponRadius = 68f;
    internal static readonly float[] ProfileWeaponCentersX = { 220f, 380f, 540f, 700f, 860f };
    // 功能按钮栏：武器栏下方独立一行，4 个圆均匀分布，第一个是「增幅」。
    internal const int ProfileFunctionButtonCount = 4;
    internal const float ProfileFunctionButtonRadius = 55f;
    internal const float ProfileFunctionButtonCenterY = 850f;
    // 面板内边距 → 4 个圆在可用宽度内均分（居中 + 半步进）。
    internal const float ProfileFunctionButtonInnerPadX = 70f;

    internal const float ProfileBackpackX = 150f;
    internal const float ProfileBackpackY = 1010f;
    internal const float ProfileBackpackWidth = 790f;
    internal const float ProfileBackpackHeight = 720f;
    internal const int BackpackColumns = 6;
    internal const int BackpackSlotCount = 60;
    internal const float BackpackSlotSize = 110f;
    internal const float BackpackSlotGap = 22f;
    // —— 昵称 / ID ——
    internal const int NicknameChangeCost = 100;
    internal const int NicknameMaxLength = 8;
    // 改名弹窗布局（个人信息内点击昵称打开）。
    internal const float NicknamePopupX = 130f;
    internal const float NicknamePopupY = 700f;
    internal const float NicknamePopupWidth = 820f;
    internal const float NicknamePopupHeight = 460f;
    // 输入框区域：GameUI Input 浮层按同一中心摆放。
    internal const float NicknameInputX = 190f;
    internal const float NicknameInputY = 810f;
    internal const float NicknameInputWidth = 700f;
    internal const float NicknameInputHeight = 90f;
    internal const float NicknameButtonWidth = 240f;
    internal const float NicknameButtonHeight = 88f;
    internal const float NicknameButtonY = NicknamePopupY + 310f;
    // 昵称点击热区（个人信息信息框内）。
    // 昵称首行位置（信息框内，后续各行按 36 递增）。
    internal const float ProfileNicknameCenterY = ProfileInfoY + 78f;
    internal const float ProfileNicknameHitWidth = 380f;
    internal const float ProfileNicknameHitHeight = 56f;

    // —— 武器详情 / 更换装备弹窗 ——
    internal const float WeaponInfoWidth = 720f;
    internal const float WeaponInfoHeight = 900f;
    internal const float WeaponInfoX = (DesignWidth - WeaponInfoWidth) / 2f;
    internal const float WeaponInfoY = 500f;
    internal const float WeaponInfoCloseCenterX = WeaponInfoX + WeaponInfoWidth - 46f;
    internal const float WeaponInfoCloseCenterY = WeaponInfoY + 46f;
    internal const float WeaponInfoButtonWidth = 250f;
    internal const float WeaponInfoButtonHeight = 92f;
    internal const float WeaponInfoButtonY = WeaponInfoY + WeaponInfoHeight - 108f;
    internal const float BackpackItemInfoWidth = 640f;
    internal const float BackpackItemInfoHeight = 620f;
    internal const float BackpackItemInfoX = (DesignWidth - BackpackItemInfoWidth) / 2f;
    internal const float BackpackItemInfoY = 650f;
    internal const float BackpackItemInfoCloseCenterX = BackpackItemInfoX + BackpackItemInfoWidth - 46f;
    internal const float BackpackItemInfoCloseCenterY = BackpackItemInfoY + 46f;
    internal const float WeaponPickerWidth = 720f;
    internal const float WeaponPickerHeight = 800f;
    internal const float WeaponPickerX = (DesignWidth - WeaponPickerWidth) / 2f;
    internal const float WeaponPickerY = 520f;
    internal const float WeaponPickerRowHeight = 140f;
    internal const int WeaponPickerMaxRows = 4;
    internal const float WeaponPickerPageButtonWidth = 160f;
    internal const float WeaponPickerPageButtonHeight = 56f;
    internal const float WeaponPickerPageButtonY = WeaponPickerY + WeaponPickerHeight - 86f;
    internal const float WeaponPickerPreviousButtonX = WeaponPickerX + 50f;
    internal const float WeaponPickerNextButtonX = WeaponPickerX + WeaponPickerWidth - 50f - WeaponPickerPageButtonWidth;
    // 拖动判定：位移超过该距离才算拖动，否则视为点击。
    internal const float WeaponDragThreshold = 18f;

    // —— 形象选择弹窗（个人信息里点击主角立绘打开）——
    internal const float AvatarPickerWidth = 960f;
    internal const float AvatarPickerHeight = 440f;
    internal const float AvatarPickerX = (DesignWidth - AvatarPickerWidth) / 2f;
    internal const float AvatarPickerY = 720f;
    internal const float AvatarPickerSlotSize = 150f;
    internal const float AvatarPickerSlotGap = 22f;

    // —— 增幅面板：纵向 5 行 × 3 列布局 ——
    internal const float AmplifyPanelX = 90f;
    internal const float AmplifyPanelY = 150f;
    internal const float AmplifyPanelWidth = 900f;
    internal const float AmplifyPanelHeight = 1600f;
    internal const float AmplifyPerLevel = 0.1f;
    // 纵向 5 行参数。
    internal const float AmplifyRowTopY = 470f;
    internal const float AmplifyRowStepY = 260f;
    internal const float AmplifyRowEquipR = 72f;
    internal const float AmplifyRowCtrlR = 28f;
    internal const float AmplifyRowLvR = 46f;
    // 三列中心 X（相对 AmplifyPanelX）。
    internal const float AmplifyRowEquipColCenterX = AmplifyPanelX + 320f;
    internal const float AmplifyRowLvColCenterX = AmplifyPanelX + 590f;
    // +/- 按钮与装备大圆的间距。
    internal const float AmplifyRowCtrlGapX = AmplifyRowEquipR + AmplifyRowCtrlR + 30f;

    // —— 强化面板（布局参考 res/pic/qhjm.png）——
    internal const float EnhancePanelX = 90f;
    internal const float EnhancePanelY = 150f;
    internal const float EnhancePanelWidth = 900f;
    internal const float EnhancePanelHeight = 1600f;
    internal const float EnhanceBoxY = 280f;
    internal const float EnhanceBoxWidth = 290f;
    internal const float EnhanceBoxHeight = 320f;
    internal const float EnhanceBeforeX = 150f;
    internal const float EnhanceAfterX = 640f;
    internal const float EnhanceArrowCenterX = 540f;
    internal const float EnhanceArrowCenterY = 440f;
    // 箭头素材实际比例约 1.46:1，按原比例绘制避免拉伸。
    internal const float EnhanceArrowWidth = 146f;
    internal const float EnhanceArrowHeight = 100f;
    internal const float EnhanceCostCenterY = 760f;
    // 主按钮：左半「强化」占 70%，右半当前倍率占 30%，中央竖线分隔。宽 420 / 高 72。
    internal const float EnhanceConfirmX = 330f;
    internal const float EnhanceConfirmY = 810f;
    internal const float EnhanceConfirmWidth = 420f;
    internal const float EnhanceConfirmHeight = 72f;
    // 左/右半边界（左 70% = 294f，右 30% = 126f）。
    internal const float EnhanceConfirmMidX = EnhanceConfirmX + EnhanceConfirmWidth * 0.7f;
    // 升阶 / 注灵 Tab 的主按钮高度（强化 Tab 用 EnhanceConfirmHeight）。
    internal const float EnhanceTabMainBtnHeight = 96f;
    // 注灵 Tab 并排的「注灵 / 快速注灵」按钮宽度与间距。
    internal const float InfusionBtnWidth = 250f;
    internal const float InfusionBtnGap = 24f;
    // 顶部 Tab（强化 / 升阶 / 注灵）：整组左移，强化对齐左侧属性框上方。
    internal const float EnhanceTabY = 205f;
    internal const float EnhanceTabGap = 120f;
    internal const float EnhanceTabFirstCenterX = 180f;
    // 点击判定半径：大于半个间距，实际由「取最近 Tab」决定归属，避免相邻区域抢点击。
    internal const float EnhanceTabHitHalfWidth = 90f;
    // 纵向判定半高：与面板顶部对齐，覆盖文字墨迹上下各留足余量。
    internal const float EnhanceTabHitHalfHeight = 55f;
    internal static float EnhanceTabCenterX(int tab) => EnhanceTabFirstCenterX + tab * EnhanceTabGap;
    // 倍率菜单（4 个：MAX / x100 / x10 / x1，点击右半展开）。
    internal const float EnhanceMenuBtnH = 44f;
    internal const float EnhanceMenuBtnGap = 4f;
    internal const int EnhanceMenuBtnCount = 4;
    internal static float EnhanceMenuX => EnhanceConfirmMidX;
    internal static float EnhanceMenuWidth => EnhanceConfirmX + EnhanceConfirmWidth - EnhanceConfirmMidX;
    internal static float EnhanceMenuBottomY => EnhanceConfirmY;
    internal static float EnhanceMenuTopY =>
        EnhanceMenuBottomY - EnhanceMenuBtnCount * EnhanceMenuBtnH - (EnhanceMenuBtnCount - 1) * EnhanceMenuBtnGap;
    internal const float EnhanceBackpackX = 150f;
    internal const float EnhanceBackpackY = 1020f;
    internal const float EnhanceBackpackWidth = 780f;
    internal const float EnhanceBackpackHeight = 680f;
    internal const int EnhanceBackpackColumns = 5;
    internal const float EnhanceSlotSize = 130f;
    internal const float EnhanceSlotGap = 20f;
    internal const long EnhanceBaseCost = 10L;
    internal const int InfusionCost = 10;
    // 未装备的装备也给主角提供 10% 属性（不含装备栏增幅）。
    internal const float UnequippedStatRatio = 0.1f;
    internal const int InfusionMinGainTenths = 50;
    internal const int InfusionMaxGainTenths = 150;
    /// <summary>强化面板装备背包纵向滚动偏移（设计像素，向上为负）。</summary>
    internal static float enhanceBackpackScrollOffset;
    // 第二关后引导玩家达到的目标强化等级。
    internal const int EnhanceGuideLevel = 3;
    // 强化引导露出区域：上方展示魔法少女与对话，底部露出装备按钮。
    internal const float GuideClearX = 60f;
    internal const float GuideClearY = 460f;
    internal const float GuideClearWidth = 960f;
    internal const float GuideClearHeight = 620f;
    internal const float GuideButtonClearX = 50f;
    internal const float GuideButtonClearY = 1500f;
    internal const float GuideButtonClearWidth = 370f;
    internal const float GuideButtonClearHeight = 320f;
    // 第一关宝箱引导挖洞区域，对齐标注的蓝色框。
    internal const float ChestGuideHoleX = 285f;
    internal const float ChestGuideHoleY = 381f;
    internal const float ChestGuideHoleWidth = 554f;
    internal const float ChestGuideHoleHeight = 540f;

    // —— 第 1 章起的左右功能栏：右侧放设置图标，左侧暂时留空占位 ——
    internal const float SideBarWidth = 76f;
    internal const float SideBarLeftX = 10f;
    internal const float SideBarRightX = DesignWidth - 10f - SideBarWidth;
    internal const float SideBarTop = 300f;
    internal const float SideBarHeight = 1120f;
    internal const float SideIconSize = 58f;
    internal const float SideIconCenterY = SideBarTop + 64f;
    internal const float SettingsIconCenterX = SideBarRightX + SideBarWidth / 2f;
    internal const float SettingsIconCenterY = SideIconCenterY;
    internal const float SideIconHitRadius = 46f;

    // —— 设置面板 ——
    internal const float SettingsPanelX = 220f;
    internal const float SettingsPanelY = 720f;
    internal const float SettingsPanelWidth = 640f;
    internal const float SettingsPanelHeight = 720f;
    internal const float SettingsCheckboxX = SettingsPanelX + 90f;
    internal const float SettingsCheckboxY = SettingsPanelY + 160f;
    internal const float SettingsCheckboxSize = 52f;
    internal const float SettingsCloseCenterX = SettingsPanelX + SettingsPanelWidth - 46f;
    internal const float SettingsCloseCenterY = SettingsPanelY + 46f;
    // 面板底部功能按钮：左「邮件」、右「兑换码」，左右边距各 60，中间留 32 间隔。
    internal const float SettingsButtonWidth = 244f;
    internal const float SettingsButtonHeight = 88f;
    internal const float SettingsButtonGap = 32f;
    internal const float SettingsButtonY = SettingsCheckboxY + 410f;
    internal const float SettingsMailButtonX = SettingsPanelX + 60f;
    internal const float SettingsRedeemButtonX = SettingsMailButtonX + SettingsButtonWidth + SettingsButtonGap;

    // —— 邮件面板 ——
    internal const float MailPanelX = 90f;
    internal const float MailPanelY = 360f;
    internal const float MailPanelWidth = 900f;
    internal const float MailPanelHeight = 1240f;
    internal const float MailRowX = MailPanelX + 40f;
    internal const float MailRowWidth = MailPanelWidth - 80f;
    internal const float MailRowHeight = 200f;
    internal const float MailRowGap = 20f;
    internal const float MailRowsTop = MailPanelY + 130f;
    internal const int MailVisibleRows = 4;
    internal const float MailClaimButtonWidth = 160f;
    internal const float MailClaimButtonHeight = 68f;
    internal const float MailClaimAllButtonWidth = 300f;
    internal const float MailClaimAllButtonHeight = 88f;
    internal const float MailClaimAllButtonY = MailPanelY + 1030f;
    internal const float MailCloseCenterX = MailPanelX + MailPanelWidth - 46f;
    internal const float MailCloseCenterY = MailPanelY + 46f;

    // —— 兑换码弹窗（设置内打开，输入框由 GameUI Input 浮层覆盖） ——
    internal const float RedeemPopupX = 130f;
    internal const float RedeemPopupY = 760f;
    internal const float RedeemPopupWidth = 820f;
    internal const float RedeemPopupHeight = 440f;
    internal const float RedeemInputX = 190f;
    internal const float RedeemInputY = 870f;
    internal const float RedeemInputWidth = 700f;
    internal const float RedeemInputHeight = 90f;
    internal const int RedeemCodeMaxLength = 20;
    internal const float RedeemButtonY = RedeemPopupY + 300f;

    internal const float PopupWidth = 640f;
    internal const float PopupX = (DesignWidth - PopupWidth) / 2f;

    // —— 死亡弹窗：纵向排列四个选项 ——
    internal const float DeadPopupHeight = 750f;
    internal const float DeadPopupY = (DesignHeight - DeadPopupHeight) / 2f;
    internal const float DeadButtonWidth = 460f;
    internal const float DeadButtonHeight = 104f;
    internal const float DeadButtonGap = 26f;
    internal const float DeadButtonX = (DesignWidth - DeadButtonWidth) / 2f;
    internal const float DeadButtonTop = DeadPopupY + 190f;
    internal static readonly string[] DeadButtonTexts = { "重新挑战", "返回上一关", "提升战力", "强化装备" };

    // —— 战斗数值 ——
    internal const int BasePlayerMaxHp = 50;
    internal const int BasePlayerAttack = 10;
    internal const int SlimeMaxHp = 20;
    internal const int SlimeAttack = 10;
    internal const int EliteSlimeMaxHp = 50;
    internal const int EliteSlimeAttack = 50;
    internal const int ChestCoinReward = 100;
    // 0-3 通关额外奖励金币；第 1 章每关奖励从 300 起，每关再多 100。
    internal const long FinalTutorialCoinReward = 200L;
    internal const long ChapterOneBaseCoinReward = 300L;
    internal const long ChapterOneCoinStep = 100L;
    // 第 2 章每关通关金币：2-1 为 2000，之后每关同样 +100。
    internal const long ChapterTwoBaseCoinReward = 2000L;
    internal const int TutorialLevelCount = 3;
    // 章节：第 0 章为新手教程「？？？」，第 1 章「初始之地」关卡数不限。
    internal const string TutorialChapterName = "？？？";
    internal const string ChapterOneName = "初始之地";
    // 无尽矿坑副本（不占章节序号，通过地图中的矿洞进入）。
    internal const string MineDungeonName = "无尽矿坑";
    internal const int GoldAttack = 1;
    internal const int GoldBaseMaxHp = 10;
    // 无尽矿坑金币：第 1 关击杀/通关均为 100，之后每关递增 50%。
    internal const long GoldBaseCoinReward = 100L;
    internal const double GoldCoinGrowth = 1.5;
    // 前 3 关小、4~6 关中、7~9 关大、10 关起巨。
    internal const int GoldLevelsPerTier = 3;
    internal const int ChapterOneSlimeAttack = 15;
    internal const int ChapterOneSlimeMaxHp = 30;
    internal const int ChapterOneEliteAttack = 50;
    internal const int ChapterOneEliteMaxHp = 100;
    // 第 1 章怪物属性：每关增长 60%，每 5 关（第 5、10、15…关）增长 100%。
    internal const double ChapterOneStatGrowth = 1.6;
    internal const double ChapterOneMilestoneGrowth = 2.0;
    internal const int ChapterOneGrowthMilestone = 5;
    // 第 1 章击败单只怪物直接获得本关通关奖励的 20%，并在 90%~110% 之间浮动。
    internal const double ChapterOneKillRewardRatio = 0.2;
    internal const double ChapterOneKillRewardVariance = 0.1;
    internal const long AttackDurationMs = 420;
    internal const long SwordAttackDurationMs = 1000;
    internal const float SwordFirstEndProgress = 0.45f;
    internal const float SwordImpactProgress = 0.57f;
    // 回收段在 80% 进度时结束，让剑更快回到装备位。
    internal const float SwordReturnEndProgress = 0.8f;
    // 简易魔法杖：先在装备栏转一圈并放大 100%，再向所有怪物发射魔法弹。
    // 旋转时长约 325ms（原 650ms 提速 100%）；飞弹飞行约 240ms（原 312ms 提速 30%）。
    internal const long WandAttackDurationMs = 720;
    internal const float WandSpinDurationMs = 325f;
    internal const float WandFireAtMs = 429f;
    internal const float WandBoltEndAtMs = 669f;
    internal const float WandSpinEndProgress = WandSpinDurationMs / WandAttackDurationMs;
    internal const float WandFireProgress = WandFireAtMs / WandAttackDurationMs;
    internal const float WandBoltEndProgress = WandBoltEndAtMs / WandAttackDurationMs;
    internal const float WandBoltSize = 84f;
    internal const long PistolAttackDurationMs = 820;
    // 3 发子弹的发射时刻（相对开始的 ms），命中时机用最后一发为准。
    internal const float PistolFire1AtMs = 220f;
    internal const float PistolFire2AtMs = 430f;
    internal const float PistolFire3AtMs = 640f;
    internal const float PistolFireProgress = PistolFire3AtMs / PistolAttackDurationMs;
    // 3 发子弹的发射时刻表（绘制每帧只读遍历，避免每帧新建数组）。
    internal static readonly float[] PistolFireMomentMs = { PistolFire1AtMs, PistolFire2AtMs, PistolFire3AtMs };
    internal const float PistolBulletSize = 50f;
    internal const long AutoAttackDelayMs = 300;
    internal const long HitShakeDurationMs = 260;
    // 扣血飘字：在受击位置向上飘并淡出。
    internal const long DamageNumberDurationMs = 800;
    internal const float DamageNumberRise = 110f;
    // Canvas 旋转使用角度制：顺时针 60 度。
    // 竖斜剑默认头朝右上约 45°（剑图本身已旋转过）。
    internal const float SwordBaseAngle = 45f;
    // 剑的槽位尺寸直接沿用新手剑模板，保证两处数值同源。
    internal static readonly float SwordSlotWidth = NoviceSword.SlotWidth;
    internal static readonly float SwordSlotHeight = NoviceSword.SlotHeight;
    internal const long LevelClearDelayMs = 700;
    internal const long ChestDropDurationMs = 600;
    internal const float ChestDropDistance = 260f;
    internal const long ChestSwayPeriodMs = 2600;
    internal const long ChestSwayWindowMs = 620;
    internal const long ChestOpenDurationMs = 460;
    internal const long ItemRevealGrowMs = 420;
    internal const long ItemFlyDurationMs = 460;
    // 奖励弹窗：按画布实际尺寸居中显示“恭喜获得”和奖励内容。
    internal const float RewardPopupWidth = 680f;
    internal const float RewardPopupHeight = 720f;
    // 以下偏移量均为设计尺寸，绘制时按画布缩放比例换算。
    internal const float RewardPopupTitleOffset = 100f;
    internal const float RewardPopupAmountOffset = 580f;
    internal const float RewardPopupHintOffset = 656f;
    internal const float RewardCenterY = DesignHeight / 2f;
    internal const float RewardWidth = 480f;
    internal const float RewardHeight = 176f;
    // 金币展示尺寸与右上角金币计数位置。
    internal const float CoinRewardWidth = 400f;
    internal const float CoinRewardHeight = 228f;
    internal const float CrystalRewardWidth = 440f;
    internal const float CrystalRewardHeight = 265f;
    internal const float CoinCounterIconX = 880f;
    internal const float CoinCounterIconY = 96f;
    internal const float CoinCounterIconWidth = 92f;
    internal const float CoinCounterIconHeight = 52f;
    // 金币获得提示：只在获得时显示“+100”，随后淡出。
    internal const long CoinGainDurationMs = 1400;
    internal const long WalkDurationMs = 1000;
    internal const long MonsterDropDurationMs = 520;
    internal const long MonsterDropStaggerMs = 130;
    internal const float MonsterDropDistance = 640f;
    internal const long MonsterExitDurationMs = 460;
    internal const long MonsterExitStaggerMs = 90;
    internal const float MonsterExitDistance = 720f;
    internal const float DecorPeriod = 560f;

    // 第一关宝箱位置（怪物区域下方）
    internal const float ChestCenterX = 555f;
    internal const float ChestCenterY = 640f;
    internal const float ChestWidth = 260f;
    internal const float ChestHeight = 178f;

    internal static readonly List<Monster> monsters = new();
    internal static readonly List<Equipment> ownedEquipment = new();
    internal static readonly List<DamageNumber> damageNumbers = new();
    // 5 个装备槽：攻击时按 0~4 的顺序轮换，每轮每把武器只使用一次。
    internal static readonly Equipment?[] equippedSlots = new Equipment?[5];
    internal static readonly HashSet<Equipment> usedThisCycle = new();
    internal static readonly List<Monster> boltTargets = new();
    internal static readonly Random CoinRandom = new();
    // 武器掉落独立随机源，避免影响击杀金币的随机序列。
    internal static readonly Random WeaponDropRandom = new();
    // 注灵独立随机源：每次以 0.1% 为步长随机 5.0%~15.0%。
    internal static readonly Random InfusionRandom = new();
    internal static int weaponCursor;
    internal static Equipment? attackWeapon;
    // 轮末毒伤的结算时间；0 表示没有待结算毒伤。
    internal static long poisonTickAtMs;
    // 玩家点击怪物指定的目标：单体攻击优先攻击它。
    internal static Monster? markedTarget;
    // 标记怪物在当前关卡怪物列表中的位置下标，跨关卡保留，下一关默认选同样位置的怪物。
    internal static int markedMonsterIndex = -1;
    // 拖动交换武器与武器详情 / 更换装备弹窗。
    internal static int dragSlotIndex = -1;
    internal static bool dragActive;
    internal static bool dragFromProfile;
    internal static float dragStartX;
    internal static float dragStartY;
    internal static float dragX;
    internal static float dragY;
    internal static int weaponInfoSlot = -1;
    // 只读装备详情：用于强化背包等不属于装备槽的武器。
    internal static Equipment? weaponInfoWeapon;
    // 个人信息背包道具详情：0 = 突破水晶，1 = 装备碎片，-1 = 未打开。
    internal static int backpackItemInfoKind = -1;
    internal static Equipment? backpackItemInfoWeapon;
    internal static int weaponPickerSlot = -1;
    internal static int weaponPickerScrollRow;      // 装备列表翻页起始行（超过一屏时上下翻页）
    // 当前章节：0 = 新手教程「？？？」，1 = 初始之地（关卡数不限）。
    internal static int chapter;
    internal static int levelIndex;
    // —— 无尽矿坑副本状态 ——
    // 是否处于副本：副本沿用 chapter=1 的战斗/UI 规则，但关卡与奖励独立。
    internal static bool isMineDungeon;
    // 副本最高已通关层（0 起），存档后再次进入从该层继续。
    internal static int mineDungeonLevel;
    // 进入副本前的主线章节/关卡备份，退出副本时恢复。
    internal static int mainChapter = 1;
    internal static int mainLevelIndex;
    // 各主线章节已通过的最高关（key=章节，value=0 起关卡序号）。
    internal static readonly Dictionary<int, int> chapterProgress = new();
    internal static int playerHp = BasePlayerMaxHp;
    internal static int playerMaxHp = BasePlayerMaxHp;
    internal static int playerAttack = BasePlayerAttack;
    // 当前主角形象索引：默认 002（索引 1），可在角色信息弹窗中点击立绘切换。
    internal static int playerImageIndex = 1;
    // 已解锁的皮肤 id 集合。默认解锁 4 主角形象。
    internal static readonly HashSet<int> unlockedAvatarIds = new() { 0, 1, 2, 3 };
    // 已通关的关卡标识集合（格式：章节*100 + 关卡序号）。用于解锁条件判断和存档。
    internal static readonly HashSet<int> clearedLevelFlags = new();
    // 每关最短通关时长（毫秒），key = 章节*100 + 关卡序号；为后续离线挂机收益估算预留。
    internal static readonly Dictionary<int, long> fastestClearMs = new();
    // 当前关卡计时起点：LoadLevel 时重置，通关时用于统计本关耗时。
    internal static long levelClearTimerStartMs;
    internal static RewardKind rewardKind;
    // 本次宝箱奖励附带的金币数量（0 表示没有金币）。
    internal static long rewardCoins;
    internal static long coinCount;
    internal static int diamondCount;
    // 武器碎片收集：key = 武器 Id，value = 已收集碎片数。
    internal static readonly Dictionary<int, int> weaponShardCounts = new();
    internal static int crystalCount;
    internal static bool enhanceGuideDone;
    internal static bool levelLocked;
    internal static int maxUnlockedLevel;
    internal static int pendingLevelIndex;
    internal static bool levelSwitchQueued;
    internal static long monsterExitStartedMs;
    internal static Phase phase = Phase.Idle;
    internal static Monster? attackTarget;
    internal static long attackStartedMs;
    internal static bool attackImpactApplied;
    internal static long nextAttackMs;
    internal static long levelClearStartedMs;
    internal static long chestDropStartedMs;
    internal static long chestReadyStartedMs;
    internal static long chestOpeningStartedMs;
    internal static long itemRevealStartedMs;
    internal static long itemFlyStartedMs;
    internal static long walkStartedMs;
    internal static long dropStartedMs;
    internal static bool profileOpen;
    internal static float profileScroll;
    internal static bool profileDragging;
    internal static float profileDragLastY;
    internal static float profileDragStartX;
    internal static float profileDragStartY;
    internal static float profileDragLastX;
    // 个人信息里点击主角立绘后弹出的形象选择窗。
    internal static bool avatarPickerOpen;
    internal static bool enhanceOpen;
    internal static bool enhanceDragging;
    internal static float enhanceDragLastY;
    internal static float enhanceDragStartX;
    internal static float enhanceDragStartY;
    // 增幅面板：给装备栏分配增幅水晶点数。
    internal static bool amplifyOpen;
    internal static bool levelUpOpen;
    internal static int amplifyCrystalCount;
    // 5 个装备栏各自的增幅等级（每级 +10%），总和不能超过增幅水晶数量。
    internal static readonly int[] slotAmplifyLevels = new int[5];
    // 已发放过的「每 5 关」突破水晶里程碑数（从第 1 章起按累计通关数计算，避免重复发放）。
    internal static int crystalMilestones;
    // —— 昵称与账号 ID ——
    // 玩家自定义昵称；为空时回退到平台用户名或「玩家+ID」。
    internal static string playerNickname = "";
    // 平台账号 ID；取不到平台账号时由本地生成并写入存档。
    internal static long playerUserId;
    // 首次改名免费，改过一次后开始收费。
    internal static bool nicknameFreeChangeUsed;
    // 改名弹窗是否打开（打开时 GameUI Input 浮层显示）。
    internal static bool nicknamePopupOpen;
    // 邮件：列表（最新在最前）、已使用的兑换码、面板与滚动状态、兑换码弹窗状态。
    internal static readonly List<Mail> mails = new();
    internal static readonly HashSet<string> redeemedCodes = new();
    internal static bool mailOpen;
    internal static float mailScrollOffset;
    internal static bool mailDragging;
    internal static float mailDragStartY;
    internal static float mailDragLastY;
    internal static bool redeemPopupOpen;
    internal static string redeemMessage = "";
    internal static bool redeemMessageIsError;
    // 强化面板中选中的武器（默认第一把已装备武器）。
    internal static Equipment? enhanceSelectedWeapon;
    // 强化面板倍率选择：1 / 10 / 100 / 1000 / 0(MAX)；主按钮右半显示对应标签。
    internal static int enhanceSelectedMultiplier = 1;
    // 主按钮右半被点中展开倍率竖列（1-1 之后、非引导阶段才允许展开）。
    internal static bool enhanceMultiplierExpanded;
    // 强化面板 Tab：0 = 强化，1 = 升阶，2 = 注灵。
    internal static int enhanceTab;
    // 注灵进度条动画：正在增长的阶、起止百分比与开始时间（点击注灵/快速注灵时触发）。
    internal static int infusionAnimGrade = -1;
    internal static float infusionAnimFrom;
    internal static float infusionAnimTo;
    internal static long infusionAnimStartMs;
    internal const int InfusionAnimDurationMs = 300;
    // 注灵三栏的向上滚动动画：已提交的首行、所属武器与动画开始时间（0 = 无动画）。
    internal static int infusionRowFirstGrade = -1;
    internal static int infusionRowWeaponId = -1;
    internal static long infusionRowScrollStartMs;
    internal const int InfusionRowAnimDurationMs = 240;
    // 角色升级等级（每级 +10% 总属性，消耗递增）。0 = 未升级。
    internal static int playerUpgradeLevel;
    // 对外展示的主角等级 = 升级次数 + 1（初始 1 级）。个人信息面板与升级面板共用此值，升级后同步更新。
    internal static int PlayerDisplayLevel => playerUpgradeLevel + 1;

    /// <summary>对外展示的昵称：自定义昵称优先，未设置时用「玩家 + ID 后 6 位」兜底。</summary>
    internal static string PlayerNickname =>
        string.IsNullOrWhiteSpace(playerNickname) ? "玩家" + PlayerIdSuffix : playerNickname;

    /// <summary>展示用账号 ID 文本。</summary>
    internal static string PlayerIdText => playerUserId > 0 ? playerUserId.ToString() : "本地账号";

    /// <summary>账号 ID 后 6 位，用于兜底昵称。</summary>
    internal static string PlayerIdSuffix
    {
        get
        {
            var idText = playerUserId > 0 ? playerUserId.ToString() : "000000";
            return idText.Length > 6 ? idText[^6..] : idText;
        }
    }
    // 升级消耗突破水晶：1~4 级每次 1 个，5~9 级每次 2 个，之后每 5 级 +1 个。
    internal static bool settingsOpen;

    // —— 世界地图面板状态（长条状可上下滑动） ——
    internal static bool mapOpen;
    /// <summary>卷轴总高（宽松值，不精确依赖）。</summary>
    internal const float MapContentHeight = 4500f;
    internal const float MapScrollAreaTop = 0f;
    internal const float MapScrollAreaBottom = DesignHeight;
    internal const float MapScrollAreaHeight = MapScrollAreaBottom - MapScrollAreaTop;
    internal static float mapScrollOffset;
    internal static bool mapDragging;
    internal static float mapDragStartY;
    internal static float mapDragLastY;
    internal const float MapDragThreshold = 8f;
    /// <summary>6 地块统一 boxW=580, boxH=360 → contain 后所有图 drawH=360（视觉等高）。
    /// 左块 X=40，右块 X=460。</summary>
    internal const float MapTileBoxW = 580f;
    internal const float MapTileBoxH = 360f;
    internal const float MapTileLeftX = 40f;
    internal const float MapTileRightX = 460f;
    /// <summary>背景已按角色图方式处理：从四边泛洪去白底 + 边缘羽化 + 内容包围盒裁剪。
    /// Width/Height = contain 后的实际 draw 尺寸，消除白底留白；所有 tile 居中在左轨道 X=330 / 右轨道 X=750。</summary>
    internal const float MapTileLeftCenterX = 330f;
    internal const float MapTileRightCenterX = 750f;
    internal static readonly MapTileDef[] MapTiles =
    {
        new() { Image = MapPalaceTile,    DisplayName = "宫殿",     Chapter = 6, X = 260f, Y = 1572f, Width = 560f, Height = 477f, ImgW = 670f, ImgH = 570f },
        // palace 底 1572+477=2049, gap 20, 每块 Y 差 330
        new() { Image = MapSnowTile,      DisplayName = "冰川",     Chapter = 5, X = MapTileLeftCenterX - 258.5f,  Y = 2069f, Width = 517f, Height = 360f, ImgW = 647f, ImgH = 451f },
        new() { Image = MapVolcanoTile,   DisplayName = "火山",     Chapter = 4, X = MapTileRightCenterX - 287.5f, Y = 2399f, Width = 575f, Height = 360f, ImgW = 602f, ImgH = 377f },
        new() { Image = MapDesertTile,    DisplayName = "沙漠",     Chapter = 3, X = MapTileLeftCenterX - 286f,    Y = 2729f, Width = 572f, Height = 360f, ImgW = 634f, ImgH = 399f },
        new() { Image = MapForestTile,    DisplayName = "森林",     Chapter = 2, X = MapTileRightCenterX - 269f,   Y = 3059f, Width = 538f, Height = 360f, ImgW = 635f, ImgH = 425f },
        new() { Image = MapMineTile,      DisplayName = "矿洞",     Chapter = 0, X = MapTileLeftCenterX - 287f,    Y = 3389f, Width = 574f, Height = 360f, ImgW = 502f, ImgH = 315f },
        new() { Image = MapGrasslandTile, DisplayName = "初始之地", Chapter = 1, X = MapTileRightCenterX - 285.5f, Y = 3719f, Width = 571f, Height = 360f, ImgW = 634f, ImgH = 400f },
    };
    internal static readonly long[] MapTileClickMs = new long[7];
    internal const long MapTileClickAnimMs = 220L;
    // 地图右下角返回按钮：绘制（DrawMapPanel）与命中判定（HandleMapPressed）共用同一坐标。
    internal const float MapReturnBtnX = 960f;
    internal const float MapReturnBtnY = 1700f;
    internal static float MaxMapScroll => Math.Min(0f, MapScrollAreaHeight - MapContentHeight);
    internal static bool skipChestAnimation;
    // 设置项：音量 0-100（整数）。
    internal static int soundVolume = 80;
    internal static int sfxVolume = 80;
    internal static long coinGainAmount;
    internal static long coinGainShownMs;
    // 获得增幅水晶时右上角短暂提示的数值与时间。
    internal static int amplifyGainAmount;
    internal static long amplifyGainShownMs;

    internal static float MaxProfileScroll =>
        BackpackSlotCount / BackpackColumns * BackpackSlotSize +
        (BackpackSlotCount / BackpackColumns - 1) * BackpackSlotGap -
        (ProfileBackpackHeight - 40f);

    /// <summary>新手剑当前是否装备在某个槽位。</summary>
    internal static bool HasNoviceSword => equippedSlots.Contains(NoviceSword);
    // 森林系装备是否已装备（驱动各自的被动/主动效果）。
    internal static bool HasMoonFangBlade => equippedSlots.Contains(MoonFangBlade);
    internal static bool HasLoneWolfRing => equippedSlots.Contains(LoneWolfRing);
    internal static bool HasAncientBow => equippedSlots.Contains(AncientBow);
    internal static bool HasAncientHeart => equippedSlots.Contains(AncientHeart);
    internal static bool HasThornGauntlet => equippedSlots.Contains(ThornGauntlet);
    internal static bool HasVenomSac => equippedSlots.Contains(VenomSac);

    // 效果类装备的运行时状态：先机临时效果的剩余轮数、发动动画时间点、常驻效果是否已生效。
    internal static readonly Dictionary<int, int> effectBuffRounds = new();
    internal static readonly Dictionary<int, long> effectBurstStartedMs = new();
    // 人物身上的 buff 闪灭动画：装备 Id → 开始时间；下次可启动时间用于制造先后与重叠。
    internal static readonly Dictionary<int, long> playerBuffStartedMs = new();
    internal static long nextPlayerBuffStartMs;
    internal static bool permanentEffectActive;
    /// <summary>本关第一轮是否已经开始（先机/常驻要在第一轮开始时发动）。</summary>
    internal static bool effectRoundStarted;
    /// <summary>先机/常驻是否正在释放（释放动画播完前攻击武器不出手）。</summary>
    internal static bool effectCastPending;
    internal static long effectCastEndMs;

    /// <summary>该装备的先机临时效果当前是否生效。</summary>
    internal static bool HasEffectBuff(Equipment weapon) =>
        effectBuffRounds.TryGetValue(weapon.Id, out var rounds) && rounds > 0;

    /// <summary>强化面板当前作用的武器：优先玩家点选的武器，否则按槽位顺序取第一把。</summary>
    internal static Equipment? EnhanceTarget => equippedSlots.FirstOrDefault(weapon => weapon != null);

    /// <summary>强化面板当前选中的武器；选中项失效时回退到第一把已装备或已拥有的武器。</summary>
    internal static Equipment? EnhanceSelectedWeapon =>
        enhanceSelectedWeapon != null && ownedEquipment.Contains(enhanceSelectedWeapon)
            ? enhanceSelectedWeapon
            : EnhanceTarget ?? ownedEquipment.FirstOrDefault();

    /// <summary>本次攻击的命中时机（进度比例），不同武器节奏不同。</summary>
    internal static float AttackImpactProgress
    {
        get
        {
            if (attackWeapon is null)
            {
                return 0.5f;
            }

            return attackWeapon == MagicWand ? WandFireProgress
                 : attackWeapon == Pistol ? PistolFireProgress
                 : SwordImpactProgress;
        }
    }

    /// <summary>关卡信息显示的目标关：开始转场后立即显示目标关卡。</summary>
    internal static int DisplayLevelIndex =>
        levelSwitchQueued || phase == Phase.MonsterExit || phase == Phase.Walking
            ? pendingLevelIndex
            : levelIndex;

    /// <summary>当前主线章节内已解锁的最高关卡索引（各章进度独立，不含无尽矿坑副本）。</summary>
    internal static int ChapterUnlockedIndex => chapter switch
    {
        0 => TutorialLevelCount - 1,
        1 => maxUnlockedLevel,
        _ => Math.Max(0, chapterProgress.GetValueOrDefault(chapter)),
    };

    /// <summary>主线章节名（按地图自下而上推进：初始之地 → 森林 → 沙漠 → 火山 → 冰川 → 宫殿）。</summary>
    internal static readonly string[] ChapterNames =
    {
        TutorialChapterName, ChapterOneName, "森林", "沙漠", "火山", "冰川", "宫殿",
    };

    /// <summary>当前章节名：顶部关卡信息里跟在「0-1」后面的文字。</summary>
    internal static string ChapterName =>
        isMineDungeon ? MineDungeonName
        : chapter >= 0 && chapter < ChapterNames.Length ? ChapterNames[chapter]
        : ChapterOneName;

    /// <summary>顶部关卡信息文字：副本显示「无尽矿坑1」，主线显示「1-3 初始之地」。</summary>
    internal static string LevelLabel => isMineDungeon
        ? MineDungeonName + (DisplayLevelIndex + 1)
        : chapter + "-" + (DisplayLevelIndex + 1) + " " + ChapterName;

    /// <summary>是否可以显示多级强化竖列按钮：第 1 章（含 1-1）之后，且不在强化引导阶段。</summary>
    internal static bool CanShowBatchButtons => chapter >= 1 && phase != Phase.EnhanceGuide;

    /// <summary>当前选中的主角形象。</summary>
    internal static GameCore.ResourceType.Image PlayerImage => PlayerImages[playerImageIndex];

    public static void OnRegisterGameClass()
    {
        Game.OnGameUIInitialization += Start;
        Game.OnGameEnd += Stop;
    }

    internal static void Start()
    {
        if (Game.GameModeLink != ScopeData.GameDataGameMode.MapGameMode)
        {
            return;
        }

        var controls = CanvasProjectData.UI.Data?.CreateDefaultUI();
        page = controls?.OfType<Page>().FirstOrDefault();
        canvas = page?.FindChild("GameCanvas") as Canvas;
        if (canvas is null)
        {
            Game.Logger.LogError("MainPage 中没有找到 GameCanvas，请检查 CanvasProjectData 中的控件定义。");
            return;
        }

        LoadFont();
        // 尝试读档；失败则开新档。
        var hasSave = TryLoad();
        if (!hasSave)
        {
            ResetPlayer();
        }
        // 昵称与账号 ID：自定义昵称 > 平台用户名 > 本地兜底；旧存档缺字段时在这里补齐。
        EnsurePlayerIdentity();
        // 确保加载到存档记录的关卡；新档则从零开始。
        // 第 0 章范围是 0~TutorialLevelCount-1，第 1 章及以后 levelIndex 无上限（按当前关卡表动态生成）。
        if (!hasSave)
        {
            chapter = 0;
            levelIndex = 0;
        }
        else if (chapter == 0)
        {
            levelIndex = Math.Clamp(levelIndex, 0, TutorialLevelCount - 1);
        }
        else
        {
            levelIndex = Math.Max(0, levelIndex);
        }
        LoadLevel(levelIndex);
        // 开局引导：有存档且已过教程关的直接进入战斗；否则停在引导。
        phase = hasSave && chapter > 0 ? Phase.Idle
             : hasSave && chapter == 0 && levelIndex >= TutorialLevelCount ? Phase.Idle
             : Phase.IntroGuide;

        canvas.CoordinateMode = CanvasCoordinateMode.DesignResolution;
        canvas.AutoUpdateResolutionOnResize = true;
        canvas.OnRender += Draw;
        canvas.OnPointerPressed += OnPointerPressed;
        canvas.OnPointerCapturedMove += OnPointerMoved;
        canvas.OnPointerReleased += OnPointerReleased;
    }

    internal static void LoadFont()
    {
        fontId = Canvas.FindFont("GameFont");
        if (fontId >= 0)
        {
            return;
        }

        fontId = Canvas.CreateFont("GameFont", "font/regular/regular.otf");
        if (fontId < 0)
        {
            fontId = Canvas.CreateFont("GameFont", "ui/font/regular/regular.otf");
        }
        if (fontId < 0)
        {
            Game.Logger.LogError("CanvasGame: 中文字体加载失败，界面文字将无法显示。");
        }
    }

    internal static Equipment? shardDropWeapon;
    internal static long shardDropShownMs;

    internal static void UpdatePhase(long nowMs)
    {
        // 开局引导与赠杖引导期间暂停战斗，等待玩家点击。
        if (phase == Phase.IntroGuide || phase == Phase.WeaponGiftGuide)
        {
            return;
        }

        if (phase == Phase.Idle)
        {
            // 只装备效果装备时没有攻击动作，自伤致死要在这里结算（否则 0 血不死）。
            if (playerHp <= 0)
            {
                phase = Phase.Dead;
                CloseProfile();
                enhanceOpen = false;
                return;
            }

            // 本轮武器动画结束后等待片刻，再独立结算毒伤、飘字和怪物受击震动。
            if (poisonTickAtMs > 0)
            {
                if (nowMs < poisonTickAtMs)
                {
                    return;
                }

                poisonTickAtMs = 0;
                TickPoisonStacks();
                if (monsters.All(monster => !monster.IsAlive))
                {
                    phase = Phase.LevelClear;
                    levelClearStartedMs = nowMs;
                    OnLevelCleared();
                }
                else
                {
                    nextAttackMs = nowMs + AutoAttackDelayMs;
                }
                return;
            }

            // 自动攻击：冷却结束后攻击最左侧存活怪物。
            if (nowMs >= nextAttackMs && monsters.Any(monster => monster.IsAlive))
            {
                StartAttack();
            }
            return;
        }

        if (phase == Phase.Attacking)
        {
            var progress = GetAttackProgress(nowMs);
            var impactAt = AttackImpactProgress;
            if (!attackImpactApplied && progress >= impactAt)
            {
                ApplyAttackImpact();
                attackImpactApplied = true;
            }

            if (progress < 1f)
            {
                return;
            }

            if (playerHp <= 0)
            {
                phase = Phase.Dead;
                CloseProfile();
                enhanceOpen = false;
            }
            else if (monsters.All(monster => !monster.IsAlive))
            {
                phase = Phase.LevelClear;
                levelClearStartedMs = nowMs;
                OnLevelCleared();
            }
            else if (ShouldSettlePoisonAtRoundEnd())
            {
                phase = Phase.Idle;
                poisonTickAtMs = nowMs + PoisonRoundEndDelayMs;
            }
            else
            {
                phase = Phase.Idle;
                nextAttackMs = nowMs + AutoAttackDelayMs;
            }
        }
        else if (phase == Phase.LevelClear && nowMs - levelClearStartedMs >= LevelClearDelayMs)
        {
            if (isMineDungeon)
            {
                // 无尽矿坑：只掉落金币宝箱，第 1 关 100，之后每关递增 50%。
                BeginChestReward(RewardKind.Coins, GetMineDungeonCoinReward(), true, nowMs);
            }
            else if (chapter == 1 || chapter == 2)
            {
                // 第 1/2 章每关掉落金币宝箱（第 1 章 1-1 为 300、第 2 章 2-1 为 2000，之后每关 +100）。
                // 1-6 额外掉落制式手枪（首次通关）。
                var levelCoins = GetLevelCoinReward();
                if (chapter == 1 && levelIndex == 5 && !ownedEquipment.Contains(Pistol))
                {
                    // 1-6 给手枪 + 金币；金币通过 rewardCoins 参数携带。
                    BeginChestReward(RewardKind.Pistol, levelCoins, true, nowMs);
                }
                else
                {
                    BeginChestReward(RewardKind.Coins, levelCoins, true, nowMs);
                }
            }
            else if (chapter == 0 && levelIndex >= TutorialLevelCount - 1)
            {
                // 0-3 胜利后掉落突破水晶，并额外奖励 200 金币，开箱后结算教程。
                BeginChestReward(RewardKind.Crystal, FinalTutorialCoinReward, true, nowMs);
            }
            else if (chapter == 0 && levelIndex == 0 && !HasNoviceSword)
            {
                // 0-1 引导宝箱必须点击打开，不参与跳过宝箱动画。
                BeginChestReward(RewardKind.NoviceSword, 0L, false, nowMs);
            }
            else if (chapter == 0 && levelIndex == 1)
            {
                // 0-2 胜利后掉落宝箱，开箱获得 100 金币；锁定循环时可反复获取。
                BeginChestReward(RewardKind.Coins, ChestCoinReward, true, nowMs);
            }
            else
            {
                // 先播放前进动画，再让下一关怪物从上方落下；锁定时重新加载当前关。
                pendingLevelIndex = levelLocked ? levelIndex : levelIndex + 1;
                BeginWalking();
            }
        }
        else if (phase == Phase.ChestDrop && nowMs - chestDropStartedMs >= ChestDropDurationMs)
        {
            if (chapter == 1)
            {
                // 初始之地宝箱落下后自动打开，不需要点击。
                phase = Phase.ChestOpening;
                chestOpeningStartedMs = nowMs;
            }
            else
            {
                phase = Phase.ChestReady;
                chestReadyStartedMs = nowMs;
            }
        }
        else if (phase == Phase.ChestOpening && nowMs - chestOpeningStartedMs >= ChestOpenDurationMs)
        {
            phase = Phase.ItemReveal;
            itemRevealStartedMs = nowMs;
            // 奖励弹窗期间关闭其它面板，保证点击弹窗任意位置都能领奖。
            CloseProfile();
            enhanceOpen = false;
            settingsOpen = false;
        }
        else if (phase == Phase.ItemFly && nowMs - itemFlyStartedMs >= ItemFlyDurationMs)
        {
            if (rewardKind == RewardKind.NoviceSword)
            {
                AcquireNoviceSword();
            }
            else if (rewardKind == RewardKind.Pistol)
            {
                AcquirePistol();
            }
            else if (rewardKind == RewardKind.Crystal)
            {
                crystalCount += 1;
            }

            if (rewardCoins > 0)
            {
                // 金币只增加余额，不常驻显示，只在获得时短暂提示加了多少。
                coinCount += rewardCoins;
                coinGainAmount = rewardCoins;
                coinGainShownMs = nowMs;
                rewardCoins = 0;
            }
            rewardKind = RewardKind.None;
            // 宝箱奖励结算完成后再执行玩家在奖励阶段选择的关卡。
            if (!levelSwitchQueued)
            {
                if (chapter == 1)
                {
                    // 初始之地清关直接前进，锁定时在当前关循环。
                    pendingLevelIndex = levelLocked ? levelIndex : levelIndex + 1;
                }
                else if (chapter == 0 && !levelLocked && levelIndex == 1 && HasNoviceSword &&
                    !enhanceGuideDone && NoviceSword.EnhanceLevel < EnhanceGuideLevel)
                {
                    // 第二关结束并领完金币后暂停游戏，引导强化武器到 3 级（仅新手教程）。
                    pendingLevelIndex = levelIndex + 1;
                    phase = Phase.EnhanceGuide;
                    CloseProfile();
                    enhanceOpen = false;
                    return;
                }
                else if (chapter == 0 && levelIndex >= TutorialLevelCount - 1)
                {
                    // 0-3 收集突破水晶后结算教程；锁定时留在当前关继续循环。
                    if (!levelLocked)
                    {
                        phase = Phase.TutorialClear;
                        CloseProfile();
                        enhanceOpen = false;
                        return;
                    }

                    pendingLevelIndex = levelIndex;
                }
                else
                {
                    // 第 3 章起：暂未配置宝箱，直接前进；上锁时留在当前关循环。
                    pendingLevelIndex = levelLocked ? levelIndex : levelIndex + 1;
                }
            }
            levelSwitchQueued = false;
            BeginWalking();
        }
        else if (phase == Phase.Walking && nowMs - walkStartedMs >= WalkDurationMs)
        {
            LoadLevel(pendingLevelIndex);
            phase = Phase.MonsterDrop;
            dropStartedMs = nowMs;
        }
        else if (phase == Phase.MonsterExit &&
                 nowMs - monsterExitStartedMs >= MonsterExitDurationMs + (monsters.Count - 1) * MonsterExitStaggerMs)
        {
            LoadLevel(pendingLevelIndex);
            phase = Phase.MonsterDrop;
            dropStartedMs = nowMs;
        }
        else if (phase == Phase.MonsterDrop &&
                 nowMs - dropStartedMs >= MonsterDropDurationMs + (monsters.Count - 1) * MonsterDropStaggerMs)
        {
            phase = Phase.Idle;
            nextAttackMs = nowMs + AutoAttackDelayMs;
            // 怪物落位、战斗正式开始才计时（不含掉落动画与引导等待），供最短通关时长统计。
            levelClearTimerStartMs = nowMs;
        }
    }

    internal const string SaveFilePath = "user_files/save.json";
    internal const int SaveDataVersion = 3;
    internal static readonly System.Text.Json.JsonSerializerOptions SaveJsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.Never,
        IncludeFields = true,
    };

    /// <summary>存档数据容器，仅序列化可持久化字段。</summary>
    internal sealed class SaveData
    {
        public int Version = SaveDataVersion;
        public int playerImageIndex = 1;
        public HashSet<int> unlockedAvatarIds = new() { 0, 1, 2, 3 };
        public HashSet<int> clearedLevelFlags = new();
        public int chapter;
        public int levelIndex;
        public long coinCount;
        public int diamondCount;
        public int crystalCount;
        public int playerUpgradeLevel;
        public int playerAttack;
        public int playerMaxHp;
        public int playerHp;
        public bool enhanceGuideDone;
        public bool levelLocked;
        public int maxUnlockedLevel;
        // 已发放的「每 5 关」突破水晶里程碑数（缺省 0，兼容旧存档）。
        public int crystalMilestones;
        // 每关最短通关时长（毫秒），key = 章节*100 + 关卡序号。
        public Dictionary<int, long> fastestClearMs = new();
        // 所有已拥有武器的强化等级（key=武器 Id, value=等级）。自动遍历 ownedEquipment 填充，不再硬编码。
        public Dictionary<int, int> weaponEnhanceLevels = new();
        // 所有已拥有武器的品阶（key=武器 Id, value=Grade，默认 0）。
        public Dictionary<int, int> weaponGrades = new();
        // 每把武器已连续注满的最大品阶，以及下一阶的注灵百分比（缺省 0，兼容旧存档）。
        public Dictionary<int, int> weaponInfusionLevels = new();
        public Dictionary<int, float> weaponInfusionPercents = new();
        // 装备位置：武器 id 数组（长度 5，null 表示空槽）。
        public int?[] equippedWeaponIds = new int?[5];
        // 已拥有武器 id 列表。
        public HashSet<int> ownedWeaponIds = new();
        // 增幅水晶点数（每个槽位的增幅等级，长度 5）。
        public int[] slotAmplifyLevels = new int[5];
        public int amplifyCrystalCount;
        public bool skipChestAnimation;
        public int soundVolume = 80;
        public int sfxVolume = 80;
        // 武器碎片收集：key=武器 Id，value=已收集碎片数。
        public Dictionary<int, int> weaponShardCounts = new();
        // 无尽矿坑已通过的最高层（0 起）。
        public int mineDungeonLevel;
        // 各主线章节已通过的最高关（key=章节，value=已通过的最高关 0 起）。
        public Dictionary<int, int> chapterProgress = new();
        // 玩家昵称、账号 ID 与首次免费改名状态（缺省空值，兼容旧存档）。
        public string nickname = "";
        public long userId;
        public bool nicknameFreeChangeUsed;
        // 邮件（含已领取状态与附件）与已使用过的兑换码（缺省为空，兼容旧存档）。
        public List<Mail> mails = new();
        public HashSet<string> redeemedCodes = new();
    }

    /// <summary>邮件附件中的武器碎片奖励。</summary>
    internal sealed class MailShardReward
    {
        public int WeaponId;
        public int Count;
    }

    /// <summary>一封邮件：标题、正文、附件奖励与领取状态。</summary>
    internal sealed class Mail
    {
        public string Id = "";
        public string Title = "";
        public string Body = "";
        public string TimeText = "";
        public int Diamonds;
        public int Crystals;
        public List<MailShardReward> Shards = new();
        public bool Claimed;
    }

    /// <summary>兑换码定义：兑换成功后按此生成一封带附件的邮件。</summary>
    internal sealed class RedeemCodeDef
    {
        public string Code = "";
        public string Title = "";
        public string Body = "";
        public int Diamonds;
        public int Crystals;
        public int ShardWeaponId;
        public int ShardCount;
    }

    /// <summary>所有内置武器的静态集合，用于批量重置/遍历。</summary>
    internal static readonly Equipment[] AllWeapons = ChapterOneWeaponPool.Concat(ChapterTwoWeaponPool).ToArray();

    /// <summary>内置兑换码：兑换后奖励通过邮件发放（测试用补给）。</summary>
    internal static readonly RedeemCodeDef[] RedeemCodes =
    {
        new()
        {
            Code = "TEST2026",
            Title = "测试资源补给",
            Body = "感谢参与测试，附件奖励请到邮件领取。",
            Diamonds = 10000,
            Crystals = 100,
            ShardWeaponId = 10006, // 森源长弓
            ShardCount = 10000,
        },
    };
    internal static bool drawTopBarLate;

    internal static void Draw(object? sender, EventArgs e)
    {
        if (sender is not Canvas target)
        {
            return;
        }

        var size = target.ActualSize;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        // 兜住任何原因导致的 coinCount 负数（历史溢出 bug 等）。
        if (coinCount < 0) coinCount = 0;
        // 兜住极端值（如修改器写入）导致的 MaxValue 溢出，防 FormatCoin 格式化爆。
        const long CoinCap = long.MaxValue - 1000000;
        if (coinCount > CoinCap) coinCount = CoinCap;

        var nowMs = Environment.TickCount64;
        // 输入框超长兜底：引擎在文本变化回调内忽略回写，改到帧循环里截断。
        ClampTextInputs();
        // 个人信息面板打开时游戏照常运行，不暂停战斗。
        UpdatePhase(nowMs);

        target.ResetState();
        // Contain 模式不裁剪内容，但视口在设计坐标下可能大于 1080×1920（长屏/宽屏）。
        // 用视口实际尺寸铺满 PaperPaint 消除引擎默认黑边，再让 1080×1920 内容居中。
        var layout = GetViewportLayout();

        target.FillPaint = PaperPaint;
        target.FillRectangle(0, 0, layout.ViewW, layout.ViewH);

        target.SaveState();
        target.Translate(layout.OffsetX, layout.OffsetY);
        drawTopBarLate = ShouldDrawTopBarLate();
        DrawScene(target, nowMs);
        if (profileOpen)
        {
            DrawProfilePanel(target);
            if (avatarPickerOpen)
            {
                DrawAvatarPicker(target);
            }
            if (nicknamePopupOpen)
            {
                DrawNicknamePopup(target);
            }
        }
        else if (enhanceOpen)
        {
            DrawEnhancePanel(target);
            if (phase == Phase.EnhanceGuide)
            {
                DrawEnhanceConfirmGuide(target);
            }
        }
        else if (levelUpOpen)
        {
            DrawLevelUpPanel(target);
        }
        else if (amplifyOpen)
        {
            DrawAmplifyPanel(target);
        }
        else if (settingsOpen)
        {
            DrawSettingsPanel(target);
            if (redeemPopupOpen)
            {
                DrawRedeemPopup(target);
            }
        }
        else if (mailOpen)
        {
            DrawMailPanel(target);
        }
        else if (mapOpen)
        {
            DrawMapPanel(target, Environment.TickCount64);
        }

        // 道具详情、武器详情与更换装备弹窗盖在面板之上。
        if (backpackItemInfoKind >= 0)
        {
            DrawBackpackItemInfoPopup(target);
        }
        else if (weaponInfoSlot >= 0 || weaponInfoWeapon is not null)
        {
            DrawWeaponInfoPopup(target);
        }
        else if (weaponPickerSlot >= 0)
        {
            DrawWeaponPickerPopup(target);
        }

        // 拖动中的武器跟随指针。
        if (dragActive && dragSlotIndex >= 0 && equippedSlots[dragSlotIndex] is { } draggedWeapon)
        {
            target.Alpha = 0.85f;
            DrawWeaponIcon(target, draggedWeapon, dragX, dragY, draggedWeapon.SlotWidth, draggedWeapon.SlotHeight);
            target.Alpha = 1f;
        }

        target.RestoreState();

        // 顶部整体栏：重建居中偏移后单独绘制，避免继承主场景任何变换。
        if (drawTopBarLate)
        {
            target.SaveState();
            target.Translate(layout.OffsetX, layout.OffsetY);
            DrawLevelBar(target);
            target.RestoreState();
        }

        // 奖励弹窗在画布实际坐标下绘制，保证任意分辨率下都严格居中。
        if (phase == Phase.ItemReveal)
        {
            DrawItemReveal(target, size, nowMs);
        }
    }

    /// <summary>
    /// 顶部栏是否在帧末单独绘制：常规玩法阶段全部单独绘制；
    /// 有全屏弹窗、面板或引导滤镜时保持原位绘制，沿用原来的压暗效果。
    /// </summary>
    internal static bool AnyOverlayOpen =>
        profileOpen || enhanceOpen || settingsOpen || amplifyOpen || levelUpOpen || mapOpen || mailOpen;

    internal const float SliderTrackHeight = 16f;
    internal const float SliderKnobSize = 36f;
    internal const float LevelUpPanelX = 90f;
    internal const float LevelUpPanelY = 120f;
    internal const float LevelUpPanelWidth = 900f;
    internal const float LevelUpPanelHeight = 1700f;
    internal static float LevelUpPanelCloseCenterX => LevelUpPanelX + LevelUpPanelWidth - 56f;
    internal static float LevelUpPanelCloseCenterY => LevelUpPanelY + 56f;
    internal const float LevelUpPanelCloseHitR = 50f;
    internal const float LevelUpTitleY = LevelUpPanelY + 130f;
    // 主角形象。
    internal const float LevelUpAvatarTop = LevelUpPanelY + 210f;
    internal const float LevelUpAvatarW = 360f;
    internal const float LevelUpAvatarH = 540f;
    internal const float LevelUpLvLabelY = LevelUpAvatarTop + LevelUpAvatarH + 70f;
    // 两属性框：并排居中对称，间距自动均分；框内文字垂直居中。
    internal const float LevelUpStatW = 280f;
    internal const float LevelUpStatH = 360f;
    internal const float LevelUpStatTop = LevelUpLvLabelY + 70f;
    internal static float LevelUpStatGap => (LevelUpPanelWidth - LevelUpStatW * 2) / 3f;
    internal static float LevelUpStatLeftX => LevelUpPanelX + LevelUpStatGap;
    internal static float LevelUpStatRightX => LevelUpPanelX + LevelUpStatGap * 2 + LevelUpStatW;
    internal const float LevelUpConfirmW = 420f;
    internal const float LevelUpConfirmH = 96f;
    internal const float LevelUpConfirmY = LevelUpPanelY + 1450f;
    internal const float LevelUpConfirmX = LevelUpPanelX + (LevelUpPanelWidth - LevelUpConfirmW) / 2f;

    internal static void Stop()
    {
        if (canvas is { IsValid: true })
        {
            canvas.OnRender -= Draw;
            canvas.OnPointerPressed -= OnPointerPressed;
            canvas.OnPointerCapturedMove -= OnPointerMoved;
            canvas.OnPointerReleased -= OnPointerReleased;
        }
        canvas = null;
        if (page is { IsValid: true })
        {
            page.Dispose();
        }
        page = null;
    }
}
#endif
