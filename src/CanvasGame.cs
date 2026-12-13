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
        public float SlotAngle { get; init; }
        public float SlotWidth { get; init; } = 210f;
        public float SlotHeight { get; init; } = 77f;
        // 强化等级：每级额外获得一份基础属性。
        public int EnhanceLevel { get; set; }
        // 下一次强化需要的金币：每把武器独立计算，首次为基础费用，之后逐次递增。
        public long EnhanceCost { get; set; } = EnhanceBaseCost;
        // 品阶：默认 0 阶，每升一阶武器属性 ×1.1（阶乘）。
        public int Grade { get; set; }
        /// <summary>品阶倍率：Grade 阶 → 1.1^Grade，默认 1。</summary>
        public float GradeMultiplier => (float)Math.Pow(1.1, Grade);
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
    internal const float GoldSmallImgW = 408f, GoldSmallImgH = 274f;
    internal const float GoldMediumImgW = 565f, GoldMediumImgH = 298f;
    internal const float GoldLargeImgW = 653f, GoldLargeImgH = 394f;
    internal const float GoldHugeImgW = 782f, GoldHugeImgH = 527f;

    internal sealed class Monster
    {
        public float CenterX { get; init; }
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
    }

    /// <summary>一次扣血的飘字：在受击位置向上飘并淡出。</summary>
    internal sealed class DamageNumber
    {
        public int Value { get; init; }
        public float X { get; init; }
        public float Y { get; init; }
        public long StartMs { get; init; }
    }

    internal const float DesignWidth = 1080f;
    internal const float DesignHeight = 1920f;

    internal static Canvas? canvas;
    internal static Page? page;
    internal static int fontId = -1;

    internal static readonly GameCore.ResourceType.Image SlimeImage = new("image/pic/monster/slm.png");
    internal static readonly GameCore.ResourceType.Image EliteSlimeImage = new("image/pic/monster/jyslm.png");
    internal static readonly GameCore.ResourceType.Image DefeatedImage = new("image/pic/monster/sw.png");
    // 无尽矿坑：金矿四种体型（小/中/大/巨）。
    internal static readonly GameCore.ResourceType.Image GoldSmallImage = new("image/pic/monster/gold_small.png");
    internal static readonly GameCore.ResourceType.Image GoldMediumImage = new("image/pic/monster/gold_medium.png");
    internal static readonly GameCore.ResourceType.Image GoldLargeImage = new("image/pic/monster/gold_large.png");
    internal static readonly GameCore.ResourceType.Image GoldHugeImage = new("image/pic/monster/gold_huge.png");
    internal static readonly GameCore.ResourceType.Image PlayerImage001 = new("image/pic/people/zj.png");
    internal static readonly GameCore.ResourceType.Image PlayerImage002 = new("image/pic/people/zj002.png");
    internal static readonly GameCore.ResourceType.Image PlayerImage003 = new("image/pic/people/zj003.png");
    internal static readonly GameCore.ResourceType.Image PlayerImage004 = new("image/pic/people/zj004.png");
    internal static readonly GameCore.ResourceType.Image MagicGirlImage = new("image/pic/people/mf001.png");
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
    internal static readonly GameCore.ResourceType.Image GrassImage = new("image/pic/common/zc.png");
    internal static readonly GameCore.ResourceType.Image StoneImage = new("image/pic/common/st.png");
    internal static readonly GameCore.ResourceType.Image ChestImage = new("image/pic/common/bx.png");
    internal static readonly GameCore.ResourceType.Image SwordImage = new("image/pic/equip/weapon/xsj.png");
    internal static readonly GameCore.ResourceType.Image WandImage = new("image/pic/equip/weapon/mfz.png");
    internal static readonly GameCore.ResourceType.Image MagicBoltImage = new("image/pic/equip/effect/mfd.png");
    internal static readonly GameCore.ResourceType.Image PistolImage = new("image/pic/equip/weapon/gun.png");
    internal static readonly GameCore.ResourceType.Image PistolBulletImage = new("image/pic/equip/effect/bullet.png");
    internal static readonly GameCore.ResourceType.Image SwordShardImage = new("image/pic/equip/shard/xsj_shard.png");
    internal static readonly GameCore.ResourceType.Image WandShardImage = new("image/pic/equip/shard/mfz_shard.png");
    internal static readonly GameCore.ResourceType.Image PistolShardImage = new("image/pic/equip/shard/gun_shard.png");
    internal static readonly GameCore.ResourceType.Image GoldImage = new("image/pic/common/gold.png");
    internal static readonly GameCore.ResourceType.Image GearIcon = new("image/pic/common/gear.png");
    internal static readonly GameCore.ResourceType.Image HomeIcon = new("image/pic/common/home.png");
    internal static readonly GameCore.ResourceType.Image MapIcon = new("image/pic/common/map.png");
    internal static readonly GameCore.ResourceType.Image UnlockIcon = new("image/pic/common/unlock.png");
    internal static readonly GameCore.ResourceType.Image LockIcon = new("image/pic/common/lock.png");
    internal static readonly GameCore.ResourceType.Image Lock2Icon = new("image/pic/common/lock2.png");
    internal static readonly GameCore.ResourceType.Image ArrowLeftIcon = new("image/pic/common/jtz.png");
    internal static readonly GameCore.ResourceType.Image ArrowRightIcon = new("image/pic/common/jty.png");
    internal static readonly GameCore.ResourceType.Image DiamondImage = new("image/pic/common/diamond.png");
    internal static readonly GameCore.ResourceType.Image EnhanceArrowImage = new("image/pic/common/qhjt.png");
    internal static readonly GameCore.ResourceType.Image CrystalImage = new("image/pic/common/tpsj.png");
    // 增幅水晶：首次通关尾号为 5 或 0 的关卡获得，用于给装备栏加点增幅。
    internal static readonly GameCore.ResourceType.Image AmplifyCrystalImage = new("image/pic/common/zfsj.png");
    internal static readonly GameCore.ResourceType.Image AmplifyEntryImage = new("image/pic/common/zfrk.png");
    internal static readonly GameCore.ResourceType.Image LevelUpIcon = new("image/pic/common/jssj.png");
    internal static readonly GameCore.ResourceType.Image SettingsImage = new("image/pic/common/set.png");
    internal static readonly GameCore.ResourceType.Image[] ButtonIcons = { GearIcon, HomeIcon, MapIcon };
    // —— 世界地图面板素材（放在 ui/image/pic/ 根目录）——
    internal static readonly GameCore.ResourceType.Image MapTopBanner = new("image/pic/maptop.png");
    internal static readonly GameCore.ResourceType.Image MapReturnBtn = new("image/pic/map_cropped/return.png");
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
        // 用户旋转后剑图为竖斜方向（裁剪后约 314x513，ratio≈0.612），槽位按等比放大到 120px 宽 → 高≈196。
        SlotAngle = 0f,
        SlotWidth = 120f,
        SlotHeight = 196f,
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
        SlotAngle = -15f,
        SlotWidth = 240f,
        SlotHeight = 150f,
    };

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

    internal static readonly float[] MonsterCentersX = { 375f, 540f, 705f };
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
    internal const float ProfileCloseCenterX = 965f;
    internal const float ProfileCloseCenterY = 192f;
    internal const float ProfileCloseHitRadius = 38f;
    internal const float ProfilePortraitX = 130f;
    internal const float ProfilePortraitY = 200f;
    internal const float ProfilePortraitWidth = 340f;
    internal const float ProfilePortraitHeight = 360f;
    internal const float ProfileInfoX = 520f;
    internal const float ProfileInfoY = 200f;
    internal const float ProfileInfoWidth = 420f;
    internal const float ProfileInfoHeight = 360f;
    internal const float ProfileWeaponCenterY = 660f;
    internal const float ProfileWeaponRadius = 68f;
    internal static readonly float[] ProfileWeaponCentersX = { 220f, 380f, 540f, 700f, 860f };
    // 功能按钮栏：武器栏下方独立一行，4 个圆均匀分布，第一个是「增幅」。
    internal const int ProfileFunctionButtonCount = 4;
    internal const float ProfileFunctionButtonRadius = 55f;
    internal const float ProfileFunctionButtonCenterY = 810f;
    // 面板内边距 → 4 个圆在可用宽度内均分（居中 + 半步进）。
    internal const float ProfileFunctionButtonInnerPadX = 70f;

    internal const float ProfileBackpackX = 150f;
    internal const float ProfileBackpackY = 970f;
    internal const float ProfileBackpackWidth = 790f;
    internal const float ProfileBackpackHeight = 760f;
    internal const int BackpackColumns = 6;
    internal const int BackpackSlotCount = 60;
    internal const float BackpackSlotSize = 110f;
    internal const float BackpackSlotGap = 22f;
    internal const int PlayerLevel = 1;
    internal const string PlayerNickname = "测试";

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
    internal const float WeaponPickerWidth = 720f;
    internal const float WeaponPickerHeight = 800f;
    internal const float WeaponPickerX = (DesignWidth - WeaponPickerWidth) / 2f;
    internal const float WeaponPickerY = 520f;
    internal const float WeaponPickerRowHeight = 140f;
    internal const int WeaponPickerMaxRows = 4;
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
    internal const float EnhanceArrowWidth = 150f;
    internal const float EnhanceArrowHeight = 96f;
    internal const float EnhanceCostCenterY = 760f;
    // 主按钮：左半「强化」占 70%，右半当前倍率占 30%，中央竖线分隔。宽 420 / 高 72。
    internal const float EnhanceConfirmX = 330f;
    internal const float EnhanceConfirmY = 810f;
    internal const float EnhanceConfirmWidth = 420f;
    internal const float EnhanceConfirmHeight = 72f;
    // 左/右半边界（左 70% = 294f，右 30% = 126f）。
    internal const float EnhanceConfirmMidX = EnhanceConfirmX + EnhanceConfirmWidth * 0.7f;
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
    internal const float SettingsPanelHeight = 560f;
    internal const float SettingsCheckboxX = SettingsPanelX + 90f;
    internal const float SettingsCheckboxY = SettingsPanelY + 160f;
    internal const float SettingsCheckboxSize = 52f;
    internal const float SettingsCloseCenterX = SettingsPanelX + SettingsPanelWidth - 46f;
    internal const float SettingsCloseCenterY = SettingsPanelY + 46f;

    internal const float PopupWidth = 640f;
    internal const float PopupX = (DesignWidth - PopupWidth) / 2f;

    // —— 死亡弹窗：纵向排列三个选项 ——
    internal const float DeadPopupHeight = 620f;
    internal const float DeadPopupY = (DesignHeight - DeadPopupHeight) / 2f;
    internal const float DeadButtonWidth = 460f;
    internal const float DeadButtonHeight = 104f;
    internal const float DeadButtonGap = 26f;
    internal const float DeadButtonX = (DesignWidth - DeadButtonWidth) / 2f;
    internal const float DeadButtonTop = DeadPopupY + 190f;
    internal static readonly string[] DeadButtonTexts = { "重新挑战", "返回上一关", "强化装备" };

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
    internal const float PistolBulletSize = 50f;
    internal const long AutoAttackDelayMs = 300;
    internal const long HitShakeDurationMs = 260;
    // 扣血飘字：在受击位置向上飘并淡出。
    internal const long DamageNumberDurationMs = 800;
    internal const float DamageNumberRise = 110f;
    // Canvas 旋转使用角度制：顺时针 60 度。
    // 竖斜剑默认头朝右上约 45°（剑图本身已旋转过）。
    internal const float SwordBaseAngle = 45f;
    internal const float SwordSlotWidth = 120f;
    internal const float SwordSlotHeight = 196f;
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
    internal static int weaponCursor;
    internal static Equipment? attackWeapon;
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
    internal static int weaponPickerSlot = -1;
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
    internal static long hitShakeStartedMs;
    internal static Monster? hitMonster;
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
    // 记录已经首次通关的关卡下标，避免重复获得增幅水晶。
    internal static readonly HashSet<int> firstClearedLevels = new();
    // 强化面板中选中的武器（默认第一把已装备武器）。
    internal static Equipment? enhanceSelectedWeapon;
    // 强化面板倍率选择：1 / 10 / 100 / 1000 / 0(MAX)；主按钮右半显示对应标签。
    internal static int enhanceSelectedMultiplier = 1;
    // 主按钮右半被点中展开倍率竖列（1-1 之后、非引导阶段才允许展开）。
    internal static bool enhanceMultiplierExpanded;
    // 强化面板 Tab：0 = 强化，1 = 升阶。
    internal static int enhanceTab;
    // 角色升级等级（每级 +10% 总属性，消耗递增）。0 = 未升级。
    internal static int playerUpgradeLevel;
    // 对外展示的主角等级 = 升级次数 + 1（初始 1 级）。个人信息面板与升级面板共用此值，升级后同步更新。
    internal static int PlayerDisplayLevel => playerUpgradeLevel + 1;
    // 升级消耗突破水晶：初始 1 个，每 5 级 +1 个。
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
            else if (chapter == 1)
            {
                // 初始之地每关掉落金币宝箱：1-1 为 300，之后每关多 100。
                // 1-6 额外掉落制式手枪（首次通关）。
                var levelCoins = ChapterOneBaseCoinReward + ChapterOneCoinStep * levelIndex;
                if (levelIndex == 5 && !ownedEquipment.Contains(Pistol))
                {
                    // 1-6 给手枪 + 金币；金币通过 rewardCoins 参数携带。
                    BeginChestReward(RewardKind.Pistol, levelCoins, true, nowMs);
                }
                else
                {
                    BeginChestReward(RewardKind.Coins, levelCoins, true, nowMs);
                }
            }
            else if (levelIndex >= TutorialLevelCount - 1)
            {
                // 0-3 胜利后掉落突破水晶，并额外奖励 200 金币，开箱后结算教程。
                BeginChestReward(RewardKind.Crystal, FinalTutorialCoinReward, true, nowMs);
            }
            else if (levelIndex == 0 && !HasNoviceSword)
            {
                // 0-1 引导宝箱必须点击打开，不参与跳过宝箱动画。
                BeginChestReward(RewardKind.NoviceSword, 0L, false, nowMs);
            }
            else if (levelIndex == 1)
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
                    pendingLevelIndex = levelIndex + 1;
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
        // 所有已拥有武器的强化等级（key=武器 Id, value=等级）。自动遍历 ownedEquipment 填充，不再硬编码。
        public Dictionary<int, int> weaponEnhanceLevels = new();
        // 所有已拥有武器的品阶（key=武器 Id, value=Grade，默认 0）。
        public Dictionary<int, int> weaponGrades = new();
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
    }

    /// <summary>所有内置武器的静态集合，用于批量重置/遍历。</summary>
    internal static readonly Equipment[] AllWeapons = { NoviceSword, MagicWand, Pistol };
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
        }
        else if (mapOpen)
        {
            DrawMapPanel(target, Environment.TickCount64);
        }

        // 武器详情 / 更换装备弹窗盖在面板之上。
        if (weaponInfoSlot >= 0)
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
        profileOpen || enhanceOpen || settingsOpen || amplifyOpen || levelUpOpen || mapOpen;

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
