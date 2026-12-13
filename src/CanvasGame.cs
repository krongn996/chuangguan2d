#if CLIENT
using GameUI.Control;
using GameUI.Control.Struct;

namespace GameEntry;

/// <summary>
/// 黑白极简 2D 竖版闯关游戏（新手教程）。
/// 步骤 2：点击画面攻击，主角从左到右攻击怪物；怪物死亡变成墓碑，主角死亡返回上一关。
/// 布局参考 res/pic/main.png：顶部关卡信息、怪物位、主角、装备位、底部选项。
/// </summary>
public sealed class CanvasGame : IGameClass
{
    private enum Phase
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

    private enum EquipTag
    {
        Single,
        Group,
        Effect,
    }

    /// <summary>宝箱里掉落的奖励类型。</summary>
    private enum RewardKind
    {
        None,
        NoviceSword,
        Coins,
        Crystal,
        Pistol,
    }

    /// <summary>装备参数：编号、标签、属性、技能、特效、简介，后续装备沿用同一结构。</summary>
    private sealed class Equipment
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

        private static string TagToText(EquipTag tag)
        {
            return tag switch
            {
                EquipTag.Single => "单体",
                EquipTag.Group => "群体",
                _ => "效果",
            };
        }
    }

    private sealed class Decor
    {
        public required GameCore.ResourceType.Image Image { get; init; }
        public float X { get; init; }
        public float BaseY { get; init; }
        public float Width { get; init; }
        public float Height { get; init; }
    }

    // 怪物源图像素尺寸：绘制时保持 renderW = MonsterWidth * RenderScale 不变，
    // 仅按比例推导 renderH，避免宽图（如金矿中图 565x298，原比例 1.90 被压成 1.44）垂直变形。
    private const float SlimeImgW = 514f, SlimeImgH = 367f;
    private const float GoldSmallImgW = 408f, GoldSmallImgH = 274f;
    private const float GoldMediumImgW = 565f, GoldMediumImgH = 298f;
    private const float GoldLargeImgW = 653f, GoldLargeImgH = 394f;
    private const float GoldHugeImgW = 782f, GoldHugeImgH = 527f;

    private sealed class Monster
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
    private sealed class DamageNumber
    {
        public int Value { get; init; }
        public float X { get; init; }
        public float Y { get; init; }
        public long StartMs { get; init; }
    }

    private const float DesignWidth = 1080f;
    private const float DesignHeight = 1920f;

    private static Canvas? canvas;
    private static Page? page;
    private static int fontId = -1;

    private static readonly GameCore.ResourceType.Image SlimeImage = new("image/pic/monster/slm.png");
    private static readonly GameCore.ResourceType.Image EliteSlimeImage = new("image/pic/monster/jyslm.png");
    private static readonly GameCore.ResourceType.Image DefeatedImage = new("image/pic/monster/sw.png");
    // 无尽矿坑：金矿四种体型（小/中/大/巨）。
    private static readonly GameCore.ResourceType.Image GoldSmallImage = new("image/pic/monster/gold_small.png");
    private static readonly GameCore.ResourceType.Image GoldMediumImage = new("image/pic/monster/gold_medium.png");
    private static readonly GameCore.ResourceType.Image GoldLargeImage = new("image/pic/monster/gold_large.png");
    private static readonly GameCore.ResourceType.Image GoldHugeImage = new("image/pic/monster/gold_huge.png");
    private static readonly GameCore.ResourceType.Image PlayerImage001 = new("image/pic/people/zj.png");
    private static readonly GameCore.ResourceType.Image PlayerImage002 = new("image/pic/people/zj002.png");
    private static readonly GameCore.ResourceType.Image PlayerImage003 = new("image/pic/people/zj003.png");
    private static readonly GameCore.ResourceType.Image PlayerImage004 = new("image/pic/people/zj004.png");
    private static readonly GameCore.ResourceType.Image MagicGirlImage = new("image/pic/people/mf001.png");
    // 皮肤定义：id、展示名称、图片、解锁条件类型、解锁条件值（通关关卡序号等）。
    private sealed class AvatarDef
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
    private static readonly AvatarDef[] AvatarList =
    {
        new() { Id = 0, DisplayName = "形象1", Image = PlayerImage001, UnlockType = 0, ImgW = 435f, ImgH = 613f },
        new() { Id = 1, DisplayName = "形象2", Image = PlayerImage002, UnlockType = 0, ImgW = 431f, ImgH = 564f },
        new() { Id = 2, DisplayName = "形象3", Image = PlayerImage003, UnlockType = 0, ImgW = 349f, ImgH = 570f },
        new() { Id = 3, DisplayName = "形象4", Image = PlayerImage004, UnlockType = 0, ImgW = 429f, ImgH = 566f },
        new() { Id = 4, DisplayName = "魔法少女", Image = MagicGirlImage, UnlockType = 1, UnlockArg = 105, ImgW = 427f, ImgH = 545f },
    };
    // 兼容旧引用：PlayerImages 等价于 AvatarList.Select(a => a.Image)。
    private static readonly GameCore.ResourceType.Image[] PlayerImages = AvatarList.Select(a => a.Image).ToArray();
    private static readonly GameCore.ResourceType.Image GrassImage = new("image/pic/common/zc.png");
    private static readonly GameCore.ResourceType.Image StoneImage = new("image/pic/common/st.png");
    private static readonly GameCore.ResourceType.Image ChestImage = new("image/pic/common/bx.png");
    private static readonly GameCore.ResourceType.Image SwordImage = new("image/pic/equip/weapon/xsj.png");
    private static readonly GameCore.ResourceType.Image WandImage = new("image/pic/equip/weapon/mfz.png");
    private static readonly GameCore.ResourceType.Image MagicBoltImage = new("image/pic/equip/effect/mfd.png");
    private static readonly GameCore.ResourceType.Image PistolImage = new("image/pic/equip/weapon/gun.png");
    private static readonly GameCore.ResourceType.Image PistolBulletImage = new("image/pic/equip/effect/bullet.png");
    private static readonly GameCore.ResourceType.Image SwordShardImage = new("image/pic/equip/shard/xsj_shard.png");
    private static readonly GameCore.ResourceType.Image WandShardImage = new("image/pic/equip/shard/mfz_shard.png");
    private static readonly GameCore.ResourceType.Image PistolShardImage = new("image/pic/equip/shard/gun_shard.png");
    private static readonly GameCore.ResourceType.Image GoldImage = new("image/pic/common/gold.png");
    private static readonly GameCore.ResourceType.Image GearIcon = new("image/pic/common/gear.png");
    private static readonly GameCore.ResourceType.Image HomeIcon = new("image/pic/common/home.png");
    private static readonly GameCore.ResourceType.Image MapIcon = new("image/pic/common/map.png");
    private static readonly GameCore.ResourceType.Image UnlockIcon = new("image/pic/common/unlock.png");
    private static readonly GameCore.ResourceType.Image LockIcon = new("image/pic/common/lock.png");
    private static readonly GameCore.ResourceType.Image Lock2Icon = new("image/pic/common/lock2.png");
    private static readonly GameCore.ResourceType.Image ArrowLeftIcon = new("image/pic/common/jtz.png");
    private static readonly GameCore.ResourceType.Image ArrowRightIcon = new("image/pic/common/jty.png");
    private static readonly GameCore.ResourceType.Image DiamondImage = new("image/pic/common/diamond.png");
    private static readonly GameCore.ResourceType.Image EnhanceArrowImage = new("image/pic/common/qhjt.png");
    private static readonly GameCore.ResourceType.Image CrystalImage = new("image/pic/common/tpsj.png");
    // 增幅水晶：首次通关尾号为 5 或 0 的关卡获得，用于给装备栏加点增幅。
    private static readonly GameCore.ResourceType.Image AmplifyCrystalImage = new("image/pic/common/zfsj.png");
    private static readonly GameCore.ResourceType.Image AmplifyEntryImage = new("image/pic/common/zfrk.png");
    private static readonly GameCore.ResourceType.Image LevelUpIcon = new("image/pic/common/jssj.png");
    private static readonly GameCore.ResourceType.Image SettingsImage = new("image/pic/common/set.png");
    private static readonly GameCore.ResourceType.Image[] ButtonIcons = { GearIcon, HomeIcon, MapIcon };
    // —— 世界地图面板素材（放在 ui/image/pic/ 根目录）——
    private static readonly GameCore.ResourceType.Image MapTopBanner = new("image/pic/maptop.png");
    private static readonly GameCore.ResourceType.Image MapReturnBtn = new("image/pic/map_cropped/return.png");
    // 地块图用裁剪了白色边缘的版本（保存在 map_cropped/ 子目录）
    private static readonly GameCore.ResourceType.Image MapPalaceTile = new("image/pic/map_cropped/palace.png");
    private static readonly GameCore.ResourceType.Image MapSnowTile = new("image/pic/map_cropped/snow.png");
    private static readonly GameCore.ResourceType.Image MapVolcanoTile = new("image/pic/map_cropped/volcano.png");
    private static readonly GameCore.ResourceType.Image MapDesertTile = new("image/pic/map_cropped/desert.png");
    private static readonly GameCore.ResourceType.Image MapForestTile = new("image/pic/map_cropped/forest.png");
    private static readonly GameCore.ResourceType.Image MapMineTile = new("image/pic/map_cropped/mine.png");
    private static readonly GameCore.ResourceType.Image MapGrasslandTile = new("image/pic/map_cropped/grassland.png");

    /// <summary>世界地图里的一个地块定义：图片、显示名、屏幕矩形、原图尺寸。</summary>
    private sealed class MapTileDef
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

    private static readonly Equipment NoviceSword = new()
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

    private static readonly Equipment MagicWand = new()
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

    private static readonly Equipment Pistol = new()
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
    private static readonly Decor[] Decorations =
    {
        new() { Image = GrassImage, X = 15f, BaseY = 300f, Width = 110f, Height = 79f },
        new() { Image = StoneImage, X = 55f, BaseY = 620f, Width = 95f, Height = 90f },
        new() { Image = GrassImage, X = 950f, BaseY = 340f, Width = 110f, Height = 79f },
        new() { Image = StoneImage, X = 945f, BaseY = 680f, Width = 95f, Height = 90f },
    };

    private static readonly Color Ink = Color.FromArgb(255, 26, 26, 26);
    private static readonly Color Paper = Color.FromArgb(255, 248, 248, 248);
    private static readonly Color Muted = Color.FromArgb(255, 150, 150, 150);

    private static readonly SolidPaint InkPaint = new(Ink);
    private static readonly SolidPaint PaperPaint = new(Paper);
    private static readonly SolidPaint MutedPaint = new(Muted);
    private static readonly SolidPaint SlotPaint = new(Color.FromArgb(255, 236, 236, 236));

    // —— 顶部整体栏：锁 + 左箭头 + 关卡文字 + 右箭头，作为一个整体等距排布 ——
    // 所有位置只由下面这些常量推导，绘制时再包一层 SaveState/RestoreState，
    // 因此宝箱掉落、战斗等任何状态都不会影响整栏布局。
    private const float LevelBarCenterX = 540f;
    private const float LevelBarGap = 40f;
    private const float LevelTextWidth = 330f;
    private const float LevelArrowSize = 52f;
    private const float LevelLockSlotWidth = 80f;
    private const float LevelArrowCenterY = 170f;
    private const float LevelLockCenterY = 170f;
    private const float LevelUnlockWidth = 58f;
    private const float LevelUnlockHeight = 72f;
    private const float LevelLockWidth = 66f;
    private const float LevelLockHeight = 72f;
    // 由整栏中心向两侧等距展开：文字两侧、箭头与文字、箭头与锁之间的间距完全一致。
    private const float LevelArrowLeftCenterX = LevelBarCenterX - LevelTextWidth / 2f - LevelBarGap - LevelArrowSize / 2f;
    private const float LevelArrowRightCenterX = LevelBarCenterX + LevelTextWidth / 2f + LevelBarGap + LevelArrowSize / 2f;
    private const float LevelLockCenterX = LevelArrowLeftCenterX - LevelArrowSize / 2f - LevelBarGap - LevelLockSlotWidth / 2f;
    private const float LevelButtonHitRadius = 52f;

    private static readonly float[] MonsterCentersX = { 375f, 540f, 705f };
    private const float MonsterCenterY = 450f;
    private const float MonsterWidth = 260f;
    private const float MonsterHeight = 180f;
    private const float MonsterHpBarWidth = 160f;

    private static readonly PointF[] EquipmentSlots =
    {
        new(275f, 964f),
        new(275f, 1200f),
        new(883f, 964f),
        new(883f, 1200f),
        new(555f, 1380f),
    };
    private const float EquipmentRadius = 82f;

    private const float PlayerImageX = 415f;
    private const float PlayerImageY = 820f;
    private const float PlayerImageWidth = 280f;
    private const float PlayerImageHeight = 390f;
    private const float PlayerCenterX = PlayerImageX + PlayerImageWidth / 2f;
    private const float PlayerCenterY = PlayerImageY + PlayerImageHeight / 2f;

    private const float StatsTextY = 1282f;

    private const float ButtonWidth = 290f;
    private const float ButtonIconY = 1566f;
    // 图标与文字作为整体：统一图标尺寸，文字紧贴其下并水平居中。
    private const float ButtonIconSize = 136f;
    private const float ButtonLabelY = 1740f;
    private static readonly float[] ButtonX = { 80f, 395f, 710f };
    private static readonly string[] ButtonLabels = { "装备", "家园", "地图" };

    // —— 个人信息面板（布局参考 res/pic/grxx.png）——
    private const float ProfilePanelX = 90f;
    private const float ProfilePanelY = 150f;
    private const float ProfilePanelWidth = 900f;
    private const float ProfilePanelHeight = 1600f;
    private const float ProfileCloseCenterX = 965f;
    private const float ProfileCloseCenterY = 192f;
    private const float ProfileCloseHitRadius = 38f;
    private const float ProfilePortraitX = 130f;
    private const float ProfilePortraitY = 200f;
    private const float ProfilePortraitWidth = 340f;
    private const float ProfilePortraitHeight = 360f;
    private const float ProfileInfoX = 520f;
    private const float ProfileInfoY = 200f;
    private const float ProfileInfoWidth = 420f;
    private const float ProfileInfoHeight = 360f;
    private const float ProfileWeaponCenterY = 660f;
    private const float ProfileWeaponRadius = 68f;
    private static readonly float[] ProfileWeaponCentersX = { 220f, 380f, 540f, 700f, 860f };
    // 功能按钮栏：武器栏下方独立一行，4 个圆均匀分布，第一个是「增幅」。
    private const int ProfileFunctionButtonCount = 4;
    private const float ProfileFunctionButtonRadius = 55f;
    private const float ProfileFunctionButtonCenterY = 810f;
    // 面板内边距 → 4 个圆在可用宽度内均分（居中 + 半步进）。
    private const float ProfileFunctionButtonInnerPadX = 70f;

    private const float ProfileBackpackX = 150f;
    private const float ProfileBackpackY = 970f;
    private const float ProfileBackpackWidth = 790f;
    private const float ProfileBackpackHeight = 760f;
    private const int BackpackColumns = 6;
    private const int BackpackSlotCount = 60;
    private const float BackpackSlotSize = 110f;
    private const float BackpackSlotGap = 22f;
    private const int PlayerLevel = 1;
    private const string PlayerNickname = "测试";

    // —— 武器详情 / 更换装备弹窗 ——
    private const float WeaponInfoWidth = 720f;
    private const float WeaponInfoHeight = 900f;
    private const float WeaponInfoX = (DesignWidth - WeaponInfoWidth) / 2f;
    private const float WeaponInfoY = 500f;
    private const float WeaponInfoCloseCenterX = WeaponInfoX + WeaponInfoWidth - 46f;
    private const float WeaponInfoCloseCenterY = WeaponInfoY + 46f;
    private const float WeaponInfoButtonWidth = 250f;
    private const float WeaponInfoButtonHeight = 92f;
    private const float WeaponInfoButtonY = WeaponInfoY + WeaponInfoHeight - 108f;
    private const float WeaponPickerWidth = 720f;
    private const float WeaponPickerHeight = 800f;
    private const float WeaponPickerX = (DesignWidth - WeaponPickerWidth) / 2f;
    private const float WeaponPickerY = 520f;
    private const float WeaponPickerRowHeight = 140f;
    private const int WeaponPickerMaxRows = 4;
    // 拖动判定：位移超过该距离才算拖动，否则视为点击。
    private const float WeaponDragThreshold = 18f;

    // —— 形象选择弹窗（个人信息里点击主角立绘打开）——
    private const float AvatarPickerWidth = 960f;
    private const float AvatarPickerHeight = 440f;
    private const float AvatarPickerX = (DesignWidth - AvatarPickerWidth) / 2f;
    private const float AvatarPickerY = 720f;
    private const float AvatarPickerSlotSize = 150f;
    private const float AvatarPickerSlotGap = 22f;

    // —— 增幅面板：纵向 5 行 × 3 列布局 ——
    private const float AmplifyPanelX = 90f;
    private const float AmplifyPanelY = 150f;
    private const float AmplifyPanelWidth = 900f;
    private const float AmplifyPanelHeight = 1600f;
    private const float AmplifyPerLevel = 0.1f;
    // 纵向 5 行参数。
    private const float AmplifyRowTopY = 470f;
    private const float AmplifyRowStepY = 260f;
    private const float AmplifyRowEquipR = 72f;
    private const float AmplifyRowCtrlR = 28f;
    private const float AmplifyRowLvR = 46f;
    // 三列中心 X（相对 AmplifyPanelX）。
    private const float AmplifyRowEquipColCenterX = AmplifyPanelX + 320f;
    private const float AmplifyRowLvColCenterX = AmplifyPanelX + 590f;
    // +/- 按钮与装备大圆的间距。
    private const float AmplifyRowCtrlGapX = AmplifyRowEquipR + AmplifyRowCtrlR + 30f;

    // —— 强化面板（布局参考 res/pic/qhjm.png）——
    private const float EnhancePanelX = 90f;
    private const float EnhancePanelY = 150f;
    private const float EnhancePanelWidth = 900f;
    private const float EnhancePanelHeight = 1600f;
    private const float EnhanceBoxY = 280f;
    private const float EnhanceBoxWidth = 290f;
    private const float EnhanceBoxHeight = 320f;
    private const float EnhanceBeforeX = 150f;
    private const float EnhanceAfterX = 640f;
    private const float EnhanceArrowCenterX = 540f;
    private const float EnhanceArrowCenterY = 440f;
    private const float EnhanceArrowWidth = 150f;
    private const float EnhanceArrowHeight = 96f;
    private const float EnhanceCostCenterY = 760f;
    // 主按钮：左半「强化」占 70%，右半当前倍率占 30%，中央竖线分隔。宽 420 / 高 72。
    private const float EnhanceConfirmX = 330f;
    private const float EnhanceConfirmY = 810f;
    private const float EnhanceConfirmWidth = 420f;
    private const float EnhanceConfirmHeight = 72f;
    // 左/右半边界（左 70% = 294f，右 30% = 126f）。
    private const float EnhanceConfirmMidX = EnhanceConfirmX + EnhanceConfirmWidth * 0.7f;
    // 倍率菜单（4 个：MAX / x100 / x10 / x1，点击右半展开）。
    private const float EnhanceMenuBtnH = 44f;
    private const float EnhanceMenuBtnGap = 4f;
    private const int EnhanceMenuBtnCount = 4;
    private static float EnhanceMenuX => EnhanceConfirmMidX;
    private static float EnhanceMenuWidth => EnhanceConfirmX + EnhanceConfirmWidth - EnhanceConfirmMidX;
    private static float EnhanceMenuBottomY => EnhanceConfirmY;
    private static float EnhanceMenuTopY =>
        EnhanceMenuBottomY - EnhanceMenuBtnCount * EnhanceMenuBtnH - (EnhanceMenuBtnCount - 1) * EnhanceMenuBtnGap;
    private const float EnhanceBackpackX = 150f;
    private const float EnhanceBackpackY = 1020f;
    private const float EnhanceBackpackWidth = 780f;
    private const float EnhanceBackpackHeight = 680f;
    private const int EnhanceBackpackColumns = 5;
    private const float EnhanceSlotSize = 130f;
    private const float EnhanceSlotGap = 20f;
    private const long EnhanceBaseCost = 10L;
    /// <summary>强化面板装备背包纵向滚动偏移（设计像素，向上为负）。</summary>
    private static float enhanceBackpackScrollOffset;
    // 第二关后引导玩家达到的目标强化等级。
    private const int EnhanceGuideLevel = 3;
    // 强化引导露出区域：上方展示魔法少女与对话，底部露出装备按钮。
    private const float GuideClearX = 60f;
    private const float GuideClearY = 460f;
    private const float GuideClearWidth = 960f;
    private const float GuideClearHeight = 620f;
    private const float GuideButtonClearX = 50f;
    private const float GuideButtonClearY = 1500f;
    private const float GuideButtonClearWidth = 370f;
    private const float GuideButtonClearHeight = 320f;
    // 第一关宝箱引导挖洞区域，对齐标注的蓝色框。
    private const float ChestGuideHoleX = 285f;
    private const float ChestGuideHoleY = 381f;
    private const float ChestGuideHoleWidth = 554f;
    private const float ChestGuideHoleHeight = 540f;

    // —— 第 1 章起的左右功能栏：右侧放设置图标，左侧暂时留空占位 ——
    private const float SideBarWidth = 76f;
    private const float SideBarLeftX = 10f;
    private const float SideBarRightX = DesignWidth - 10f - SideBarWidth;
    private const float SideBarTop = 300f;
    private const float SideBarHeight = 1120f;
    private const float SideIconSize = 58f;
    private const float SideIconCenterY = SideBarTop + 64f;
    private const float SettingsIconCenterX = SideBarRightX + SideBarWidth / 2f;
    private const float SettingsIconCenterY = SideIconCenterY;
    private const float SideIconHitRadius = 46f;

    // —— 设置面板 ——
    private const float SettingsPanelX = 220f;
    private const float SettingsPanelY = 720f;
    private const float SettingsPanelWidth = 640f;
    private const float SettingsPanelHeight = 560f;
    private const float SettingsCheckboxX = SettingsPanelX + 90f;
    private const float SettingsCheckboxY = SettingsPanelY + 160f;
    private const float SettingsCheckboxSize = 52f;
    private const float SettingsCloseCenterX = SettingsPanelX + SettingsPanelWidth - 46f;
    private const float SettingsCloseCenterY = SettingsPanelY + 46f;

    private const float PopupWidth = 640f;
    private const float PopupX = (DesignWidth - PopupWidth) / 2f;

    // —— 死亡弹窗：纵向排列三个选项 ——
    private const float DeadPopupHeight = 620f;
    private const float DeadPopupY = (DesignHeight - DeadPopupHeight) / 2f;
    private const float DeadButtonWidth = 460f;
    private const float DeadButtonHeight = 104f;
    private const float DeadButtonGap = 26f;
    private const float DeadButtonX = (DesignWidth - DeadButtonWidth) / 2f;
    private const float DeadButtonTop = DeadPopupY + 190f;
    private static readonly string[] DeadButtonTexts = { "重新挑战", "返回上一关", "强化装备" };

    // —— 战斗数值 ——
    private const int BasePlayerMaxHp = 50;
    private const int BasePlayerAttack = 10;
    private const int SlimeMaxHp = 20;
    private const int SlimeAttack = 10;
    private const int EliteSlimeMaxHp = 50;
    private const int EliteSlimeAttack = 50;
    private const int ChestCoinReward = 100;
    // 0-3 通关额外奖励金币；第 1 章每关奖励从 300 起，每关再多 100。
    private const long FinalTutorialCoinReward = 200L;
    private const long ChapterOneBaseCoinReward = 300L;
    private const long ChapterOneCoinStep = 100L;
    private const int TutorialLevelCount = 3;
    // 章节：第 0 章为新手教程「？？？」，第 1 章「初始之地」关卡数不限。
    private const string TutorialChapterName = "？？？";
    private const string ChapterOneName = "初始之地";
    // 无尽矿坑副本（不占章节序号，通过地图中的矿洞进入）。
    private const string MineDungeonName = "无尽矿坑";
    private const int GoldAttack = 1;
    private const int GoldBaseMaxHp = 10;
    // 无尽矿坑金币：第 1 关击杀/通关均为 100，之后每关递增 50%。
    private const long GoldBaseCoinReward = 100L;
    private const double GoldCoinGrowth = 1.5;
    // 前 3 关小、4~6 关中、7~9 关大、10 关起巨。
    private const int GoldLevelsPerTier = 3;
    private const int ChapterOneSlimeAttack = 15;
    private const int ChapterOneSlimeMaxHp = 30;
    private const int ChapterOneEliteAttack = 50;
    private const int ChapterOneEliteMaxHp = 100;
    // 第 1 章怪物属性：每关增长 60%，每 5 关（第 5、10、15…关）增长 100%。
    private const double ChapterOneStatGrowth = 1.6;
    private const double ChapterOneMilestoneGrowth = 2.0;
    private const int ChapterOneGrowthMilestone = 5;
    // 第 1 章击败单只怪物直接获得本关通关奖励的 20%，并在 90%~110% 之间浮动。
    private const double ChapterOneKillRewardRatio = 0.2;
    private const double ChapterOneKillRewardVariance = 0.1;
    private const long AttackDurationMs = 420;
    private const long SwordAttackDurationMs = 1000;
    private const float SwordFirstEndProgress = 0.45f;
    private const float SwordImpactProgress = 0.57f;
    // 回收段在 80% 进度时结束，让剑更快回到装备位。
    private const float SwordReturnEndProgress = 0.8f;
    // 简易魔法杖：先在装备栏转一圈并放大 100%，再向所有怪物发射魔法弹。
    // 旋转时长约 325ms（原 650ms 提速 100%）；飞弹飞行约 240ms（原 312ms 提速 30%）。
    private const long WandAttackDurationMs = 720;
    private const float WandSpinDurationMs = 325f;
    private const float WandFireAtMs = 429f;
    private const float WandBoltEndAtMs = 669f;
    private const float WandSpinEndProgress = WandSpinDurationMs / WandAttackDurationMs;
    private const float WandFireProgress = WandFireAtMs / WandAttackDurationMs;
    private const float WandBoltEndProgress = WandBoltEndAtMs / WandAttackDurationMs;
    private const float WandBoltSize = 84f;
    private const long PistolAttackDurationMs = 820;
    // 3 发子弹的发射时刻（相对开始的 ms），命中时机用最后一发为准。
    private const float PistolFire1AtMs = 220f;
    private const float PistolFire2AtMs = 430f;
    private const float PistolFire3AtMs = 640f;
    private const float PistolFireProgress = PistolFire3AtMs / PistolAttackDurationMs;
    private const float PistolBulletSize = 50f;
    private const long AutoAttackDelayMs = 300;
    private const long HitShakeDurationMs = 260;
    // 扣血飘字：在受击位置向上飘并淡出。
    private const long DamageNumberDurationMs = 800;
    private const float DamageNumberRise = 110f;
    // Canvas 旋转使用角度制：顺时针 60 度。
    // 竖斜剑默认头朝右上约 45°（剑图本身已旋转过）。
    private const float SwordBaseAngle = 45f;
    private const float SwordSlotWidth = 120f;
    private const float SwordSlotHeight = 196f;
    private const long LevelClearDelayMs = 700;
    private const long ChestDropDurationMs = 600;
    private const float ChestDropDistance = 260f;
    private const long ChestSwayPeriodMs = 2600;
    private const long ChestSwayWindowMs = 620;
    private const long ChestOpenDurationMs = 460;
    private const long ItemRevealGrowMs = 420;
    private const long ItemFlyDurationMs = 460;
    // 奖励弹窗：按画布实际尺寸居中显示“恭喜获得”和奖励内容。
    private const float RewardPopupWidth = 680f;
    private const float RewardPopupHeight = 720f;
    // 以下偏移量均为设计尺寸，绘制时按画布缩放比例换算。
    private const float RewardPopupTitleOffset = 100f;
    private const float RewardPopupAmountOffset = 580f;
    private const float RewardPopupHintOffset = 656f;
    private const float RewardCenterY = DesignHeight / 2f;
    private const float RewardWidth = 480f;
    private const float RewardHeight = 176f;
    // 金币展示尺寸与右上角金币计数位置。
    private const float CoinRewardWidth = 400f;
    private const float CoinRewardHeight = 228f;
    private const float CrystalRewardWidth = 440f;
    private const float CrystalRewardHeight = 265f;
    private const float CoinCounterIconX = 880f;
    private const float CoinCounterIconY = 96f;
    private const float CoinCounterIconWidth = 92f;
    private const float CoinCounterIconHeight = 52f;
    // 金币获得提示：只在获得时显示“+100”，随后淡出。
    private const long CoinGainDurationMs = 1400;
    private const long WalkDurationMs = 1000;
    private const long MonsterDropDurationMs = 520;
    private const long MonsterDropStaggerMs = 130;
    private const float MonsterDropDistance = 640f;
    private const long MonsterExitDurationMs = 460;
    private const long MonsterExitStaggerMs = 90;
    private const float MonsterExitDistance = 720f;
    private const float DecorPeriod = 560f;

    // 第一关宝箱位置（怪物区域下方）
    private const float ChestCenterX = 555f;
    private const float ChestCenterY = 640f;
    private const float ChestWidth = 260f;
    private const float ChestHeight = 178f;

    private static readonly List<Monster> monsters = new();
    private static readonly List<Equipment> ownedEquipment = new();
    private static readonly List<DamageNumber> damageNumbers = new();
    // 5 个装备槽：攻击时按 0~4 的顺序轮换，每轮每把武器只使用一次。
    private static readonly Equipment?[] equippedSlots = new Equipment?[5];
    private static readonly HashSet<Equipment> usedThisCycle = new();
    private static readonly List<Monster> boltTargets = new();
    private static readonly Random CoinRandom = new();
    private static int weaponCursor;
    private static Equipment? attackWeapon;
    // 玩家点击怪物指定的目标：单体攻击优先攻击它。
    private static Monster? markedTarget;
    // 标记怪物在当前关卡怪物列表中的位置下标，跨关卡保留，下一关默认选同样位置的怪物。
    private static int markedMonsterIndex = -1;
    // 拖动交换武器与武器详情 / 更换装备弹窗。
    private static int dragSlotIndex = -1;
    private static bool dragActive;
    private static bool dragFromProfile;
    private static float dragStartX;
    private static float dragStartY;
    private static float dragX;
    private static float dragY;
    private static int weaponInfoSlot = -1;
    private static int weaponPickerSlot = -1;
    // 当前章节：0 = 新手教程「？？？」，1 = 初始之地（关卡数不限）。
    private static int chapter;
    private static int levelIndex;
    // —— 无尽矿坑副本状态 ——
    // 是否处于副本：副本沿用 chapter=1 的战斗/UI 规则，但关卡与奖励独立。
    private static bool isMineDungeon;
    // 副本最高已通关层（0 起），存档后再次进入从该层继续。
    private static int mineDungeonLevel;
    // 进入副本前的主线章节/关卡备份，退出副本时恢复。
    private static int mainChapter = 1;
    private static int mainLevelIndex;
    // 各主线章节已通过的最高关（key=章节，value=0 起关卡序号）。
    private static readonly Dictionary<int, int> chapterProgress = new();
    private static int playerHp = BasePlayerMaxHp;
    private static int playerMaxHp = BasePlayerMaxHp;
    private static int playerAttack = BasePlayerAttack;
    // 当前主角形象索引：默认 002（索引 1），可在角色信息弹窗中点击立绘切换。
    private static int playerImageIndex = 1;
    // 已解锁的皮肤 id 集合。默认解锁 4 主角形象。
    private static readonly HashSet<int> unlockedAvatarIds = new() { 0, 1, 2, 3 };
    // 已通关的关卡标识集合（格式：章节*100 + 关卡序号）。用于解锁条件判断和存档。
    private static readonly HashSet<int> clearedLevelFlags = new();
    private static RewardKind rewardKind;
    // 本次宝箱奖励附带的金币数量（0 表示没有金币）。
    private static long rewardCoins;
    private static long coinCount;
    private static int diamondCount;
    // 武器碎片收集：key = 武器 Id，value = 已收集碎片数。
    private static readonly Dictionary<int, int> weaponShardCounts = new();
    private static int crystalCount;
    private static bool enhanceGuideDone;
    private static bool levelLocked;
    private static int maxUnlockedLevel;
    private static int pendingLevelIndex;
    private static bool levelSwitchQueued;
    private static long monsterExitStartedMs;
    private static Phase phase = Phase.Idle;
    private static Monster? attackTarget;
    private static long attackStartedMs;
    private static bool attackImpactApplied;
    private static long nextAttackMs;
    private static long hitShakeStartedMs;
    private static Monster? hitMonster;
    private static long levelClearStartedMs;
    private static long chestDropStartedMs;
    private static long chestReadyStartedMs;
    private static long chestOpeningStartedMs;
    private static long itemRevealStartedMs;
    private static long itemFlyStartedMs;
    private static long walkStartedMs;
    private static long dropStartedMs;
    private static bool profileOpen;
    private static float profileScroll;
    private static bool profileDragging;
    private static float profileDragLastY;
    // 个人信息里点击主角立绘后弹出的形象选择窗。
    private static bool avatarPickerOpen;
    private static bool enhanceOpen;
    private static bool enhanceDragging;
    private static float enhanceDragLastY;
    private static float enhanceDragStartX;
    private static float enhanceDragStartY;
    // 增幅面板：给装备栏分配增幅水晶点数。
    private static bool amplifyOpen;
    private static bool levelUpOpen;
    private static int amplifyCrystalCount;
    // 5 个装备栏各自的增幅等级（每级 +10%），总和不能超过增幅水晶数量。
    private static readonly int[] slotAmplifyLevels = new int[5];
    // 记录已经首次通关的关卡下标，避免重复获得增幅水晶。
    private static readonly HashSet<int> firstClearedLevels = new();
    // 强化面板中选中的武器（默认第一把已装备武器）。
    private static Equipment? enhanceSelectedWeapon;
    // 强化面板倍率选择：1 / 10 / 100 / 1000 / 0(MAX)；主按钮右半显示对应标签。
    private static int enhanceSelectedMultiplier = 1;
    // 主按钮右半被点中展开倍率竖列（1-1 之后、非引导阶段才允许展开）。
    private static bool enhanceMultiplierExpanded;
    // 强化面板 Tab：0 = 强化，1 = 升阶。
    private static int enhanceTab;
    // 角色升级等级（每级 +10% 总属性，消耗递增）。0 = 未升级。
    private static int playerUpgradeLevel;
    // 对外展示的主角等级 = 升级次数 + 1（初始 1 级）。个人信息面板与升级面板共用此值，升级后同步更新。
    private static int PlayerDisplayLevel => playerUpgradeLevel + 1;
    // 升级消耗突破水晶：初始 1 个，每 5 级 +1 个。
    private static int GetLevelUpCost() => playerUpgradeLevel / 5 + 1;
    // 升阶消耗碎片计算：G=武器品阶，L=人物等级。
    private static int GetGradeUpCost(int weaponGrade)
    {
        var L = PlayerLevel;
        var G = weaponGrade;
        if (G < L - 1) return 1;
        if (G == L - 1) return 10;
        if (G == L) return 100;
        // G > L：每高一级 ×10 → 10^(G-L+2)
        return (int)Math.Pow(10, G - L + 2);
    }
    private static bool CanGradeUp(Equipment weapon)
    {
        return weapon != null &&
               weaponShardCounts.TryGetValue(weapon.Id, out var n) &&
               n >= GetGradeUpCost(weapon.Grade);
    }
    private static bool TryGradeUp(Equipment weapon)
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
    private static bool settingsOpen;

    // —— 世界地图面板状态（长条状可上下滑动） ——
    private static bool mapOpen;
    /// <summary>卷轴总高（宽松值，不精确依赖）。</summary>
    private const float MapContentHeight = 4500f;
    private const float MapScrollAreaTop = 0f;
    private const float MapScrollAreaBottom = DesignHeight;
    private const float MapScrollAreaHeight = MapScrollAreaBottom - MapScrollAreaTop;
    private static float mapScrollOffset;
    private static bool mapDragging;
    private static float mapDragStartY;
    private static float mapDragLastY;
    private const float MapDragThreshold = 8f;
    /// <summary>6 地块统一 boxW=580, boxH=360 → contain 后所有图 drawH=360（视觉等高）。
    /// 左块 X=40，右块 X=460。</summary>
    private const float MapTileBoxW = 580f;
    private const float MapTileBoxH = 360f;
    private const float MapTileLeftX = 40f;
    private const float MapTileRightX = 460f;
    /// <summary>背景已按角色图方式处理：从四边泛洪去白底 + 边缘羽化 + 内容包围盒裁剪。
    /// Width/Height = contain 后的实际 draw 尺寸，消除白底留白；所有 tile 居中在左轨道 X=330 / 右轨道 X=750。</summary>
    private const float MapTileLeftCenterX = 330f;
    private const float MapTileRightCenterX = 750f;
    private static readonly MapTileDef[] MapTiles =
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
    private static readonly long[] MapTileClickMs = new long[7];
    private const long MapTileClickAnimMs = 220L;
    private static float MaxMapScroll => Math.Min(0f, MapScrollAreaHeight - MapContentHeight);
    private static float ClampMapScroll(float v) => Math.Clamp(v, MaxMapScroll, 0f);

    // 设置项：跳过宝箱动画，直接展示奖励入包。
    private static bool skipChestAnimation;
    // 设置项：音量 0-100（整数）。
    private static int soundVolume = 80;
    private static int sfxVolume = 80;
    private static long coinGainAmount;
    private static long coinGainShownMs;
    // 获得增幅水晶时右上角短暂提示的数值与时间。
    private static int amplifyGainAmount;
    private static long amplifyGainShownMs;

    private static float MaxProfileScroll =>
        BackpackSlotCount / BackpackColumns * BackpackSlotSize +
        (BackpackSlotCount / BackpackColumns - 1) * BackpackSlotGap -
        (ProfileBackpackHeight - 40f);

    /// <summary>新手剑当前是否装备在某个槽位。</summary>
    private static bool HasNoviceSword => equippedSlots.Contains(NoviceSword);

    /// <summary>强化面板当前作用的武器：优先玩家点选的武器，否则按槽位顺序取第一把。</summary>
    private static Equipment? EnhanceTarget => equippedSlots.FirstOrDefault(weapon => weapon != null);

    /// <summary>强化面板当前选中的武器；选中项失效时回退到第一把已装备或已拥有的武器。</summary>
    private static Equipment? EnhanceSelectedWeapon =>
        enhanceSelectedWeapon != null && ownedEquipment.Contains(enhanceSelectedWeapon)
            ? enhanceSelectedWeapon
            : EnhanceTarget ?? ownedEquipment.FirstOrDefault();

    /// <summary>本次攻击的命中时机（进度比例），不同武器节奏不同。</summary>
    private static float AttackImpactProgress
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
    private static int DisplayLevelIndex =>
        levelSwitchQueued || phase == Phase.MonsterExit || phase == Phase.Walking
            ? pendingLevelIndex
            : levelIndex;

    /// <summary>主线章节名（按地图自下而上推进：初始之地 → 森林 → 沙漠 → 火山 → 冰川 → 宫殿）。</summary>
    private static readonly string[] ChapterNames =
    {
        TutorialChapterName, ChapterOneName, "森林", "沙漠", "火山", "冰川", "宫殿",
    };

    /// <summary>当前章节名：顶部关卡信息里跟在「0-1」后面的文字。</summary>
    private static string ChapterName =>
        isMineDungeon ? MineDungeonName
        : chapter >= 0 && chapter < ChapterNames.Length ? ChapterNames[chapter]
        : ChapterOneName;

    /// <summary>顶部关卡信息文字：副本显示「无尽矿坑1」，主线显示「1-3 初始之地」。</summary>
    private static string LevelLabel => isMineDungeon
        ? MineDungeonName + (DisplayLevelIndex + 1)
        : chapter + "-" + (DisplayLevelIndex + 1) + " " + ChapterName;

    /// <summary>是否可以显示多级强化竖列按钮：第 1 章（含 1-1）之后，且不在强化引导阶段。</summary>
    private static bool CanShowBatchButtons => chapter >= 1 && phase != Phase.EnhanceGuide;

    /// <summary>当前选中的主角形象。</summary>
    private static GameCore.ResourceType.Image PlayerImage => PlayerImages[playerImageIndex];

    public static void OnRegisterGameClass()
    {
        Game.OnGameUIInitialization += Start;
        Game.OnGameEnd += Stop;
    }

    private static void Start()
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

    private static void LoadFont()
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

    private static void LoadLevel(int index)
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

    private static void StartAttack()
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
    private static Equipment? PickNextWeapon()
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

    private static Equipment? FindUnusedWeapon()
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

    private static void ApplyAttackImpact()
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

    /// <summary>第 1 章击败单只怪物的金币：本关通关奖励的 20%，上下浮动 10%。</summary>
    private static long GetMonsterKillCoinReward()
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
    private static long GetMineDungeonCoinReward()
    {
        var reward = GoldBaseCoinReward * Math.Pow(GoldCoinGrowth, levelIndex);
        return Math.Max(1L, (long)Math.Round(reward, MidpointRounding.AwayFromZero));
    }

    /// <summary>击败怪物的金币直接加到余额，并在右上角显示 +N，不播放掉落动画。</summary>
    private static void AwardMonsterKillCoins(long amount)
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
    private static void OnLevelCleared()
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
    private static void TryDropRandomShard()
    {
        var pool = new[] { NoviceSword, MagicWand, Pistol };
        var pick = pool[CoinRandom.Next(pool.Length)];
        weaponShardCounts[pick.Id] = weaponShardCounts.TryGetValue(pick.Id, out var c) ? c + 1 : 1;

        // 飘字：右上角 +1 [武器名] 碎片（复用 coinGainShownMs 的显示节奏）。
        shardDropWeapon = pick;
        shardDropShownMs = Environment.TickCount64;
        TrySave();
    }

    private static Equipment? shardDropWeapon;
    private static long shardDropShownMs;

    private static void UpdatePhase(long nowMs)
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

    private static void ReturnToPreviousLevel()
    {
        playerHp = playerMaxHp;
        LoadLevel(Math.Max(0, levelIndex - 1));
    }

    /// <summary>死亡弹窗：重新挑战当前关 / 返回上一关 / 打开强化面板。</summary>
    private static void HandleDeadPressed(float x, float y)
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
            else
            {
                // 关闭强化面板后仍停留在死亡弹窗。
                OpenEnhance();
            }
            return;
        }
    }

    /// <summary>进入第 1 章「初始之地」：从 1-1 开始，之后不能再回到第 0 章。</summary>
    private static void EnterChapterOne()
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

    private static void ResetPlayer()
    {
        chapter = 0;
        Array.Clear(equippedSlots);
        ownedEquipment.Clear();
        usedThisCycle.Clear();
        boltTargets.Clear();
        attackWeapon = null;
        markedTarget = null;
        markedMonsterIndex = -1;
        weaponCursor = 0;
        dragSlotIndex = -1;
        dragActive = false;
        dragFromProfile = false;
        weaponInfoSlot = -1;
        weaponPickerSlot = -1;
        damageNumbers.Clear();
        rewardKind = RewardKind.None;
        rewardCoins = 0;
        playerImageIndex = 1;
        coinCount = 0;
        diamondCount = 0;
        crystalCount = 0;
        playerUpgradeLevel = 0;
        weaponShardCounts.Clear();
        // 所有武器强化等级一次性清回初始值（避免新增武器时漏加）。
        foreach (var w in AllWeapons)
        {
            w.EnhanceLevel = 0;
            w.EnhanceCost = EnhanceBaseCost;
            w.Grade = 0;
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
        enhanceSelectedMultiplier = 1;
        enhanceMultiplierExpanded = false;
        amplifyOpen = false;
        amplifyCrystalCount = 0;
        amplifyGainAmount = 0;
        Array.Clear(slotAmplifyLevels);
        firstClearedLevels.Clear();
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
    }

    // ========== 皮肤解锁 ==========

    /// <summary>检查指定索引的皮肤是否已解锁。</summary>
    private static bool IsAvatarUnlocked(int avatarIndex)
    {
        if (avatarIndex < 0 || avatarIndex >= AvatarList.Length) return false;
        return unlockedAvatarIds.Contains(AvatarList[avatarIndex].Id);
    }

    /// <summary>记录通关并检查是否解锁了新皮肤；返回 true 表示有新解锁。</summary>
    private static bool TryRecordLevelClear(int ch, int lv)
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

    private const string SaveFilePath = "user_files/save.json";
    private const int SaveDataVersion = 3;
    private static readonly System.Text.Json.JsonSerializerOptions SaveJsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.Never,
        IncludeFields = true,
    };

    /// <summary>存档数据容器，仅序列化可持久化字段。</summary>
    private sealed class SaveData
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

    private static SaveData CaptureSaveData()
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
            weaponEnhanceLevels = ownedEquipment.ToDictionary(w => w.Id, w => w.EnhanceLevel),
            weaponGrades = ownedEquipment.ToDictionary(w => w.Id, w => w.Grade),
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

    private static void ApplySaveData(SaveData data)
    {
        playerImageIndex = data.playerImageIndex < AvatarList.Length ? data.playerImageIndex : 1;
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
        // 先清所有武器的强化等级（防止旧存档的武器在 ownedEquipment 之外也带着脏等级）。
        foreach (var w in AllWeapons)
        {
            w.EnhanceLevel = 0;
            w.EnhanceCost = EnhanceBaseCost;
            w.Grade = 0;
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
    }

    private static Equipment? WeaponById(int id)
    {
        if (NoviceSword.Id == id) return NoviceSword;
        if (MagicWand.Id == id) return MagicWand;
        if (Pistol.Id == id) return Pistol;
        return null;
    }

    /// <summary>所有内置武器的静态集合，用于批量重置/遍历。</summary>
    private static readonly Equipment[] AllWeapons = { NoviceSword, MagicWand, Pistol };

    /// <summary>写存档。失败静默忽略（WASM 下或首次启动存档文件可能不可写）。</summary>
    private static bool TrySave()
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
    private static bool TryLoad()
    {
        try
        {
            if (!GameCore.Files.GameFiles.Exists(SaveFilePath)) return false;
            var json = GameCore.Files.GameFiles.ReadAllText(SaveFilePath);
            if (string.IsNullOrWhiteSpace(json)) return false;
            var data = System.Text.Json.JsonSerializer.Deserialize<SaveData>(json, SaveJsonOptions);
            if (data == null || data.Version != SaveDataVersion) return false;
            ApplySaveData(data);
            return true;
        }
        catch (Exception ex)
        {
            Game.Logger.LogWarning("读档失败: " + ex.Message);
            return false;
        }
    }

    /// <summary>开新档：重置为初始状态，覆盖旧存档。</summary>
    private static void StartNewRun()
    {
        ResetPlayer();
        TrySave();
    }

    /// <summary>开启第一关宝箱：获得并装备新手剑，属性加在主角面板上。</summary>
    private static void AcquireNoviceSword()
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

    private static void AcquirePistol()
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

    /// <summary>将指定武器放到指定槽位；若已有其他武器在该槽，先移走它；目标武器若在其他槽则先移除原位置。</summary>
    private static void EnsureSlot(int slot, Equipment weapon)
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

    /// <summary>把武器装备到指定槽位；若该武器已在其他槽位，先从原槽位移除。</summary>
    private static void EquipWeapon(Equipment weapon, int slotIndex)
    {
        var existing = Array.IndexOf(equippedSlots, weapon);
        if (existing >= 0)
        {
            equippedSlots[existing] = null;
        }

        equippedSlots[slotIndex] = weapon;
        var oldMaxHp = playerMaxHp;
        RecalculatePlayerStats();
        playerHp = Math.Min(playerMaxHp, playerHp + Math.Max(0, playerMaxHp - oldMaxHp));
        usedThisCycle.Clear();
        weaponCursor = 0;
        TrySave();
    }

    private static void EquipWeaponToFirstEmptySlot(Equipment weapon)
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

    private static void UnequipWeapon(int slotIndex)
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

    private static void SwapEquipmentSlots(int from, int to)
    {
        if (from == to)
        {
            return;
        }

        (equippedSlots[from], equippedSlots[to]) = (equippedSlots[to], equippedSlots[from]);
        usedThisCycle.Clear();
        TrySave();
    }

    /// <summary>某槽位武器在当前强化与增幅下的实际攻击加成（增幅只对已装备的武器生效）。</summary>
    private static int GetEffectiveAttackBonus(Equipment weapon, int slotIndex)
    {
        var mult = 1f + AmplifyPerLevel * slotAmplifyLevels[slotIndex];
        return (int)Math.Round(weapon.AttackBonus * (weapon.EnhanceLevel + 1) * weapon.GradeMultiplier * mult, MidpointRounding.AwayFromZero);
    }

    /// <summary>某槽位武器在当前强化与增幅下的实际生命加成。</summary>
    private static int GetEffectiveMaxHpBonus(Equipment weapon, int slotIndex)
    {
        var mult = 1f + AmplifyPerLevel * slotAmplifyLevels[slotIndex];
        return (int)Math.Round(weapon.MaxHpBonus * (weapon.EnhanceLevel + 1) * weapon.GradeMultiplier * mult, MidpointRounding.AwayFromZero);
    }

    private static void RecalculatePlayerStats()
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

        // 角色升级加成：每级 +10% 总属性（乘算，与武器/强化加成叠加）。
        if (playerUpgradeLevel > 0)
        {
            var mult = 1f + playerUpgradeLevel * 0.1f;
            attack = (int)Math.Round(attack * mult);
            maxHp = (int)Math.Round(maxHp * mult);
        }

        playerAttack = attack;
        playerMaxHp = maxHp;
        playerHp = Math.Min(playerHp, playerMaxHp);
    }

    /// <summary>确认赠杖：获得简易魔法杖，新手剑移到第 2 格，魔法杖放到第 1 格。</summary>
    private static void GrantMagicWand()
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

    /// <summary>
    /// 开始发放宝箱奖励：设置奖励类型与附带金币；
    /// 开启「跳过宝箱动画」时直接进入物品飞入动画，跳过宝箱与奖励弹窗。
    /// </summary>
    private static void BeginChestReward(RewardKind kind, long coins, bool allowSkip, long nowMs)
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

    private static void StartChestOpening()
    {
        phase = Phase.ChestOpening;
        chestOpeningStartedMs = Environment.TickCount64;
    }

    private static void StartItemFly()
    {
        phase = Phase.ItemFly;
        itemFlyStartedMs = Environment.TickCount64;
    }

    private static void BeginWalking()
    {
        phase = Phase.Walking;
        walkStartedMs = Environment.TickCount64;
    }

    private static void OnPointerPressed(object? sender, PointerEventArgs e)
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

        // 武器详情 / 更换装备弹窗优先拦截点击。
        if (weaponInfoSlot >= 0)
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
    private static void OnPointerMoved(object? sender, PointerCapturedMoveEventArgs e)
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

        if (!profileOpen || !profileDragging)
        {
            return;
        }

        profileScroll = Math.Clamp(profileScroll - (y - profileDragLastY), 0f, MaxProfileScroll);
        profileDragLastY = y;
    }

    private static void OnPointerReleased(object? sender, PointerEventArgs e)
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

        // 强化面板背包拖动释放：位移很小当作"点击"切换武器。
        if (enhanceDragging)
        {
            target.ReleasePointer(e.PointerButtons);
            float dy = Math.Abs(enhanceDragLastY - enhanceDragStartY);
            const float Tol = 8f;
            if (dy <= Tol)
            {
                for (var i = 0; i < ownedEquipment.Count; i++)
                {
                    GetEnhanceGridSlot(i, out var sx, out var sy);
                    if (enhanceDragStartX >= sx && enhanceDragStartX <= sx + EnhanceSlotSize &&
                        enhanceDragStartY >= sy && enhanceDragStartY <= sy + EnhanceSlotSize)
                    {
                        enhanceSelectedWeapon = ownedEquipment[i];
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

        profileDragging = false;
        target.ReleasePointer(e.PointerButtons);
    }

    private static void HandleProfilePressed(Canvas target, PointerEventArgs e, float x, float y)
    {
        // 形象选择弹窗优先拦截：选完或点空白关闭，不影响下层面板。
        if (avatarPickerOpen)
        {
            HandleAvatarPickerPressed(x, y);
            return;
        }

        // 关闭按钮或面板外的空白处关闭面板。
        if (IsInsideCircle(x, y, ProfileCloseCenterX, ProfileCloseCenterY, ProfileCloseHitRadius) ||
            x < ProfilePanelX || x > ProfilePanelX + ProfilePanelWidth ||
            y < ProfilePanelY || y > ProfilePanelY + ProfilePanelHeight)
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
            profileDragLastY = y;
            target.CapturePointer(e.PointerButtons);
        }
    }

    /// <summary>按下装备槽：有武器时准备拖动，空槽时直接打开选择装备弹窗。</summary>
    private static void BeginWeaponInteraction(Canvas target, PointerEventArgs e, float x, float y, int slotIndex, bool fromProfile)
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
    private static void HandleWeaponDrop(float x, float y)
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

    private static int HitTestMainWeaponSlot(float x, float y)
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

    private static int HitTestProfileWeaponSlot(float x, float y)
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

    /// <summary>可更换的武器：已拥有且没有装备在任意槽位。</summary>
    private static List<Equipment> GetAvailableWeapons()
    {
        return ownedEquipment.Where(weapon => !equippedSlots.Contains(weapon)).ToList();
    }

    private static void OpenWeaponPicker(int slotIndex)
    {
        weaponInfoSlot = -1;
        weaponPickerSlot = slotIndex;
    }

    /// <summary>武器详情弹窗：点击「更换」打开装备列表，点击「卸下」把武器放回背包。</summary>
    private static void HandleWeaponInfoPressed(float x, float y)
    {
        if (IsInsideCircle(x, y, WeaponInfoCloseCenterX, WeaponInfoCloseCenterY, ProfileCloseHitRadius) ||
            x < WeaponInfoX || x > WeaponInfoX + WeaponInfoWidth ||
            y < WeaponInfoY || y > WeaponInfoY + WeaponInfoHeight)
        {
            weaponInfoSlot = -1;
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

    /// <summary>更换装备弹窗：点击某一行武器即装备到目标槽位。</summary>
    private static void HandleWeaponPickerPressed(float x, float y)
    {
        if (IsInsideCircle(x, y, WeaponPickerX + WeaponPickerWidth - 46f, WeaponPickerY + 46f, ProfileCloseHitRadius) ||
            x < WeaponPickerX || x > WeaponPickerX + WeaponPickerWidth ||
            y < WeaponPickerY || y > WeaponPickerY + WeaponPickerHeight)
        {
            weaponPickerSlot = -1;
            return;
        }

        var available = GetAvailableWeapons();
        var count = Math.Min(available.Count, WeaponPickerMaxRows);
        var rowsTop = WeaponPickerY + 150f;
        for (var i = 0; i < count; i++)
        {
            var rowY = rowsTop + i * WeaponPickerRowHeight;
            if (y < rowY || y > rowY + WeaponPickerRowHeight - 16f)
            {
                continue;
            }

            EquipWeapon(available[i], weaponPickerSlot);
            weaponPickerSlot = -1;
            return;
        }
    }

    private static void OpenProfile()
    {
        enhanceOpen = false;
        settingsOpen = false;
        profileOpen = true;
        profileScroll = 0f;
        profileDragging = false;
    }

    private static void OpenEnhance()
    {
        profileOpen = false;
        profileDragging = false;
        settingsOpen = false;
        enhanceOpen = true;
        enhanceTab = 0; // 默认打开强化 Tab（0 = 强化）
        enhanceDragging = false;
        enhanceMultiplierExpanded = false;
        if (!CanShowBatchButtons) enhanceSelectedMultiplier = 1;
        enhanceBackpackScrollOffset = ClampEnhanceScroll(enhanceBackpackScrollOffset);
    }

    /// <summary>打开设置面板：包含「跳过宝箱动画」开关。</summary>
    private static void OpenSettings()
    {
        profileOpen = false;
        profileDragging = false;
        enhanceOpen = false;
        settingsOpen = true;
    }

    /// <summary>设置面板：点击空白处或关闭按钮关闭，点击开关行切换勾选。</summary>
    private static void HandleSettingsPressed(float x, float y)
    {
        if (IsInsideCircle(x, y, SettingsCloseCenterX, SettingsCloseCenterY, ProfileCloseHitRadius) ||
            x < SettingsPanelX || x > SettingsPanelX + SettingsPanelWidth ||
            y < SettingsPanelY || y > SettingsPanelY + SettingsPanelHeight)
        {
            settingsOpen = false;
            TrySave();
            return;
        }

        // 整行都可以切换，避免只能点中小方框。
        if (x >= SettingsCheckboxX - 24f && x <= SettingsPanelX + SettingsPanelWidth - 60f &&
            y >= SettingsCheckboxY - 26f && y <= SettingsCheckboxY + SettingsCheckboxSize + 26f)
        {
            skipChestAnimation = !skipChestAnimation;
            TrySave();
            return;
        }

        // 音量滑块：点击/拖拽定位。
        var sLeft = SettingsPanelX + 90f;
        var sRight = SettingsPanelX + SettingsPanelWidth - 90f;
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

    /// <summary>强化面板：点击空白处关闭，点背包区域进入拖动/点击二选一。</summary>
    private static void HandleEnhancePressed(float x, float y, Canvas target, PointerEventArgs e)
    {
        // Tab 切换（强化引导期间固定强化 Tab，不允许切）。
        if (phase != Phase.EnhanceGuide)
        {
            const float tabY = 205f;
            const float tabHitY = tabY - 40f;
            const float tabGap = 80f;
            float tabCenterX = DesignWidth / 2f;
            float tabEnhanceCenter = tabCenterX - tabGap / 2f;
            float tabGradeCenter = tabCenterX + tabGap / 2f;
            if (y >= tabHitY && y <= tabY + 30f)
            {
                if (x >= tabEnhanceCenter - 40f && x <= tabEnhanceCenter + 40f)
                {
                    enhanceTab = 0;
                    enhanceMultiplierExpanded = false;
                    return;
                }
                if (x >= tabGradeCenter - 40f && x <= tabGradeCenter + 40f)
                {
                    enhanceTab = 1;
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

        if (IsInsideCircle(x, y, ProfileCloseCenterX, ProfileCloseCenterY, ProfileCloseHitRadius) ||
            x < EnhancePanelX || x > EnhancePanelX + EnhancePanelWidth ||
            y < EnhancePanelY || y > EnhancePanelY + EnhancePanelHeight)
        {
            enhanceOpen = false;
            return;
        }

        // 非背包区域的武器点击（固定位置，不走滚动）。
        for (var i = 0; i < ownedEquipment.Count; i++)
        {
            GetEnhanceGridSlot(i, out var slotX, out var slotY);
            if (x >= slotX && x <= slotX + EnhanceSlotSize &&
                y >= slotY && y <= slotY + EnhanceSlotSize)
            {
                enhanceSelectedWeapon = ownedEquipment[i];
                return;
            }
        }

        // 主按钮：Tab=0 强化（左半执行、右半展开/收起倍率菜单）；Tab=1 升阶（单按钮，不分栏）。
        var hitMainBtn = x >= EnhanceConfirmX && x <= EnhanceConfirmX + EnhanceConfirmWidth &&
                         y >= EnhanceConfirmY && y <= EnhanceConfirmY + EnhanceConfirmHeight;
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
            else
            {
                TryGradeUp(enhanceSelectedWeapon);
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

    /// <summary>
    /// 纯函数：从 EnhanceLevel 反推"下一次强化"需要多少金币。
    /// 费用公式：起始 EnhanceBaseCost，每次 cost = max(cost+1, floor(cost*1.1))。
    /// 完全不依赖 EnhanceCost 字段，避免损坏的缓存值。
    /// </summary>
    private static long GetCostForLevel(int level)
    {
        if (level <= 0) return EnhanceBaseCost;
        if (level > 100000) return long.MaxValue;
        long cost = EnhanceBaseCost;
        const long Cap = long.MaxValue / 12;
        for (int i = 0; i < level; i++)
        {
            if (cost >= Cap) { cost = long.MaxValue; break; }
            cost = Math.Max(cost + 1, (long)Math.Floor(cost * 1.1));
            if (cost < 0) { cost = long.MaxValue; break; }
        }
        return cost;
    }

    /// <summary>
    /// 计算从当前武器等级起，最多能强化多少级（上限 maxCount + 金币限制），
    /// 返回实际升级数和总花费。100% 基于 EnhanceLevel 纯函数，与 EnhanceCost 字段解耦。
    /// maxCount <= 0 表示 MAX：一直升到金币不够。
    /// </summary>
    private static (int count, long cost) CalcEnhanceBatch(Equipment weapon, int maxCount)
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
    private static bool TryEnhance(int count = 1)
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
        RecalculatePlayerStats();
        if (wasEquipped)
        {
            playerHp = Math.Min(playerMaxHp, playerHp + target.MaxHpBonus * actual);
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

    private static bool IsInsideBottomButton(float x, float y, int index)
    {
        return x >= ButtonX[index] && x <= ButtonX[index] + ButtonWidth &&
               y >= ButtonIconY - 24f && y <= ButtonLabelY + 42f;
    }

    private static void CloseProfile()
    {
        profileOpen = false;
        profileDragging = false;
        avatarPickerOpen = false;
        amplifyOpen = false;
        weaponInfoSlot = -1;
        weaponPickerSlot = -1;
    }

    private static void OpenMap()
    {
        profileOpen = false;
        enhanceOpen = false;
        amplifyOpen = false;
        settingsOpen = false;
        weaponInfoSlot = -1;
        weaponPickerSlot = -1;
        mapOpen = true;
        mapScrollOffset = MaxMapScroll; // 打开默认滚到最下面（最新解锁的关卡）
        mapDragging = false;
        Array.Clear(MapTileClickMs);
    }

    private static void CloseMap()
    {
        mapOpen = false;
        mapDragging = false;
        Array.Clear(MapTileClickMs);
        TrySave();
    }

    /// <summary>世界地图面板：关闭按钮 / 启动拖动 / 点击地块（命中坐标要扣 scrollOffset）。</summary>
    private static void HandleMapPressed(Canvas target, PointerEventArgs e, float x, float y)
    {
        // 右下角返回按钮位置（必须与 DrawMapPanel 的绘制坐标完全一致）
        const float MapReturnBtnX = 960f;
        const float MapReturnBtnY = 1700f;
        const float MapReturnBtnHit = 42f;
        if (IsInsideCircle(x, y, MapReturnBtnX, MapReturnBtnY, MapReturnBtnHit))
        {
            CloseMap();
            return;
        }
        // 点击面板外的空白区域也关闭。
        if (x < 0 || x > DesignWidth || y < 0 || y > DesignHeight)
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
    private static void HandleMapTap(float x, float y)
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
    private static void EnterMapDestination(MapTileDef tile)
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
    private static void EnterChapter(int targetChapter)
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
    private static void EnterMineDungeon()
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
    private static bool IsGuideFilterActive()
    {
        return phase == Phase.EnhanceGuide ||
               (phase == Phase.ChestReady && chapter == 0 && levelIndex == 0 && rewardKind == RewardKind.NoviceSword);
    }

    /// <summary>点击主角立绘区域打开个人信息面板。</summary>
    private static bool IsInsidePlayerPortrait(float x, float y)
    {
        return x >= PlayerImageX && x <= PlayerImageX + PlayerImageWidth &&
               y >= PlayerImageY && y <= PlayerImageY + PlayerImageHeight;
    }

    /// <summary>MatchWidth 下的视口布局：宽度恒为 1080，高度随屏幕比例自适应（≥1920）。
    /// 内容顶部对齐，多出的高度由 PaperPaint 铺满，因此不需要任何坐标偏移。</summary>
    private static (float OffsetX, float OffsetY, float ViewW, float ViewH) GetViewportLayout()
    {
        var viewport = GameUI.Device.ScreenViewport.Primary.Size;
        var viewW = viewport.Width > 0f ? viewport.Width : DesignWidth;
        var viewH = viewport.Height > 0f ? viewport.Height : DesignHeight;
        return (0f, 0f, viewW, viewH);
    }

    private static bool TryGetDesignPoint(Canvas target, PointerEventArgs e, out float x, out float y)
    {
        x = 0f;
        y = 0f;
        if (!e.HasPosition)
        {
            return false;
        }
        // MatchWidth 下画布坐标系与设计布局一致（原点对齐、宽度 1080），指针坐标可直接使用。
        x = e.X;
        y = e.Y;
        return true;
    }

    private static bool IsInsideCircle(float x, float y, float centerX, float centerY, float radius)
    {
        var dx = x - centerX;
        var dy = y - centerY;
        return dx * dx + dy * dy <= radius * radius;
    }

    /// <summary>选关：当前怪物退场后切换到上一关/下一关。</summary>
    private static void TrySwitchLevel(int delta)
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
    private static bool drawTopBarLate;

    private static void Draw(object? sender, EventArgs e)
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

    private static void DrawScene(Canvas target, long nowMs)
    {
        // 任意面板打开时不绘制场景装饰，让弹窗看起来更干净。
        if (AnyOverlayOpen) return;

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
        DrawBottomButtons(target);
        DrawCoinGain(target, nowMs);
        DrawAmplifyGain(target, nowMs);
        DrawShardGain(target, nowMs);
        DrawDamageNumbers(target, nowMs);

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

    /// <summary>
    /// 顶部栏是否在帧末单独绘制：常规玩法阶段全部单独绘制；
    /// 有全屏弹窗、面板或引导滤镜时保持原位绘制，沿用原来的压暗效果。
    /// </summary>
    private static bool AnyOverlayOpen =>
        profileOpen || enhanceOpen || settingsOpen || amplifyOpen || levelUpOpen || mapOpen;

    private static bool ShouldDrawTopBarLate()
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

    private static void DrawLevelBar(Canvas target)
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
            target.FillPaint = new SolidPaint(Color.FromArgb(160, 248, 248, 248));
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
                : ((chapter == 0 && displayIndex + 1 < TutorialLevelCount || chapter > 0) &&
                    displayIndex + 1 <= maxUnlockedLevel));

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
    private static void DrawLevelArrow(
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

        target.FillPaint = new SolidPaint(Color.FromArgb(170, 248, 248, 248));
        target.FillCircle(centerX, LevelArrowCenterY, 42f);
    }

    /// <summary>第 1 章起主界面左右两条功能栏：完全透明，只保留图标与文字。</summary>
    private static void DrawSideBars(Canvas target)
    {
        if (chapter < 1 || AnyOverlayOpen)
        {
            return;
        }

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
    private static void DrawSettingsPanel(Canvas target)
    {
        target.FillPaint = new SolidPaint(Color.FromArgb(120, 0, 0, 0));
        target.FillRectangle(0, 0, DesignWidth, DesignHeight);

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(SettingsPanelX, SettingsPanelY, SettingsPanelWidth, SettingsPanelHeight, 30f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 6f;
        target.StrokeRoundedRectangle(SettingsPanelX, SettingsPanelY, SettingsPanelWidth, SettingsPanelHeight, 30f);

        DrawText(target, "设置", SettingsPanelX + SettingsPanelWidth / 2f, SettingsPanelY + 60f, 44f, Ink);
        DrawText(target, "×", SettingsCloseCenterX, SettingsCloseCenterY, 50f, Muted);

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
            SettingsPanelX + SettingsPanelWidth - 90f,
            "音乐音量", soundVolume);

        // 音量滑块 2：音效
        DrawSlider(target,
            SettingsPanelX + 90f, SettingsCheckboxY + 310f,
            SettingsPanelX + SettingsPanelWidth - 90f,
            "音效音量", sfxVolume);

        DrawText(
            target,
            "点击空白处关闭",
            SettingsPanelX + SettingsPanelWidth / 2f,
            SettingsPanelY + SettingsPanelHeight - 34f,
            24f,
            Muted);
    }

    /// <summary>世界地图面板：整条卷轴（banner + 所有地块）整体 translate scrollOffset 上下滑动。
    /// 卷轴从屏幕 (0,0) 开始（无 padding），banner fit to 1080 保持比例。</summary>
    private static void DrawMapPanel(Canvas target, long nowMs)
    {
        var layout = GetViewportLayout();

        // 半透明黑遮罩：铺满整个可视区域（长屏上下不留缝）。
        target.FillPaint = new SolidPaint(Color.FromArgb(180, 0, 0, 0));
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
        const float MapReturnBtnX = 960f;
        const float MapReturnBtnY = 1700f;
        target.DrawImage(MapReturnBtn, MapReturnBtnX - MapReturnBtnSize / 2f, MapReturnBtnY - MapReturnBtnSize / 2f, MapReturnBtnSize, MapReturnBtnSize);

        // 滚动条暂时隐藏
        // DrawMapScrollBar(target, DesignWidth - 24f, 60f, 20f, DesignHeight - 120f);
    }

    /// <summary>右侧滚动条：薄轨道 + 拇指，拇指位置 = scrollOffset 比例。</summary>
    private static void DrawMapScrollBar(Canvas target, float x, float y, float w, float h)
    {
        target.FillPaint = new SolidPaint(Color.FromArgb(60, 0, 0, 0));
        target.FillRoundedRectangle(x, y, w, h, w / 2f);

        var range = -MaxMapScroll;
        if (range <= 0f)
        {
            return;
        }
        var thumbH = Math.Max(60f, h * (MapScrollAreaHeight / MapContentHeight));
        var thumbY = y + (-mapScrollOffset / range) * (h - thumbH);
        target.FillPaint = new SolidPaint(Color.FromArgb(140, 60, 60, 60));
        target.FillRoundedRectangle(x, thumbY, w, thumbH, w / 2f);
    }

    private const float SliderTrackHeight = 16f;
    private const float SliderKnobSize = 36f;

    private static void DrawSlider(Canvas target, float left, float y, float right, string label, int value)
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

    private static void DrawDecorations(Canvas target, long nowMs)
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

    private static float GetWalkProgress(long nowMs)
    {
        if (phase != Phase.Walking)
        {
            return 0f;
        }

        return Math.Clamp((nowMs - walkStartedMs) / (float)WalkDurationMs, 0f, 1f);
    }

    private static float GetMonsterDropOffset(int index, long nowMs)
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

    private static float GetMonsterExitOffset(int index, long nowMs)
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
    private static (float W, float H) GetMonsterRenderSize(Monster monster)
    {
        var w = MonsterWidth * monster.RenderScale;
        var h = MonsterWidth * (monster.ImgH / monster.ImgW) * monster.RenderScale;
        return (w, h);
    }

    /// <summary>点击怪物图标的命中判定，返回存活怪物索引；未命中返回 -1。</summary>
    private static int HitTestMonster(float x, float y)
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

    private static void DrawMonsters(Canvas target, long nowMs)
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
    private static float GetMonsterShakeOffset(Monster monster, long nowMs)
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

    private static void DrawEquipmentSlots(Canvas target)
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

            // 已装备：装备位背景透明，只绘制武器，可超出框外。
            DrawWeaponIcon(target, weapon, slot.X, slot.Y, weapon.SlotWidth, weapon.SlotHeight);
        }
    }

    /// <summary>按武器自带的旋转角度与尺寸绘制图标（装备栏、详情、拖拽共用）。</summary>
    private static void DrawWeaponIcon(Canvas target, Equipment weapon, float centerX, float centerY, float width, float height)
    {
        target.SaveState();
        target.Translate(centerX, centerY);
        target.RotateDegrees(weapon.SlotAngle);
        target.DrawImage(weapon.Icon, -width / 2f, -height / 2f, width, height);
        target.RestoreState();
    }

    private static void DrawChest(Canvas target, long nowMs)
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
    private static float GetChestSwayAngle(long nowMs)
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

    private static float GetAttackProgress(long nowMs)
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
    private static void DrawWeaponAttack(Canvas target, long nowMs)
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

    private static int GetEquippedSlotIndex(Equipment weapon)
    {
        var index = Array.IndexOf(equippedSlots, weapon);
        return index >= 0 ? index : 0;
    }

    /// <summary>
    /// 新手剑特效：先从装备位旋转两圈移到主角身上，再快速撞向怪物，最后回到装备位。
    /// </summary>
    private static void DrawSwordAttack(Canvas target, long nowMs, Equipment weapon)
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
    private static void DrawWandAttack(Canvas target, long nowMs, Equipment weapon)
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
    private static void DrawPistolAttack(Canvas target, long nowMs, Equipment weapon)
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

    private static float ToDegrees(float radians)
    {
        return radians * (180f / MathF.PI);
    }

    /// <summary>
    /// 掉落弹窗：使用画布实际尺寸计算中心点，不经过设计坐标缩放，
    /// 因此在任意分辨率下标题、奖励名称与提示文字都严格居中。
    /// </summary>
    private static void DrawItemReveal(Canvas target, SizeF size, long nowMs)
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
        target.FillPaint = new SolidPaint(Color.FromArgb(90, 0, 0, 0));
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
    private static void DrawRewardImage(Canvas target, float centerX, float centerY, float scale)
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
    private static string GetRewardText()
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
    private static void DrawBackpackRewardPopup(Canvas target, SizeF size, long nowMs)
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
        target.FillPaint = new SolidPaint(Color.FromArgb(90, 0, 0, 0));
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

    /// <summary>点击后奖励缩小飞入对应位置：新手剑飞入左上装备位，金币飞入右上角计数。</summary>
    private static void DrawItemFly(Canvas target, long nowMs)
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
    private static void DrawCoinGain(Canvas target, long nowMs)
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
    private static void DrawAmplifyGain(Canvas target, long nowMs)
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

    private static void DrawShardGain(Canvas target, long nowMs)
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
    private static void DrawDamageNumbers(Canvas target, long nowMs)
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
                "-" + damage.Value,
                damage.X,
                damage.Y - DamageNumberRise * t,
                46f,
                Color.FromArgb(alpha, 26, 26, 26));
        }
    }

    /// <summary>背包网格左上角坐标，绘制与点击共用，保证命中判定与绘制一致。</summary>
    private static void GetBackpackGridOrigin(out float gridX, out float gridY)
    {
        var gridWidth = BackpackColumns * BackpackSlotSize + (BackpackColumns - 1) * BackpackSlotGap;
        gridX = ProfileBackpackX + (ProfileBackpackWidth - gridWidth) / 2f;
        gridY = ProfileBackpackY + 20f;
    }

    /// <summary>个人信息面板里武器栏下方的独立功能按钮栏：4 个圆均匀分布，
    /// 0 = 增幅，1 = 升级，其余占位便于后续扩展。</summary>
    private static void DrawProfileFunctionBar(Canvas target)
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

    private static bool HitTestAmplifyFunctionButton(float x, float y)
    {
        return IsInsideCircle(x, y, GetProfileFunctionButtonCenterX(0), ProfileFunctionButtonCenterY, ProfileFunctionButtonRadius);
    }

    private static bool HitTestLevelUpFunctionButton(float x, float y)
    {
        return IsInsideCircle(x, y, GetProfileFunctionButtonCenterX(1), ProfileFunctionButtonCenterY, ProfileFunctionButtonRadius);
    }

    /// <summary>辅助：第 i 个功能按钮的中心 X（0 = 增幅）。</summary>
    private static float GetProfileFunctionButtonCenterX(int i)
    {
        var panelInnerLeft = ProfilePanelX + ProfileFunctionButtonInnerPadX;
        var panelInnerRight = ProfilePanelX + ProfilePanelWidth - ProfileFunctionButtonInnerPadX;
        var usable = panelInnerRight - panelInnerLeft;
        var step = usable / ProfileFunctionButtonCount;
        return panelInnerLeft + step * (i + 0.5f);
    }

    private static void OpenAmplify()
    {
        profileOpen = false;
        avatarPickerOpen = false;
        amplifyOpen = true;
    }

    private static void CloseAmplify()
    {
        amplifyOpen = false;
        // 增幅面板从个人信息打开，关闭后返回个人信息。
        profileOpen = true;
    }

    private static void OpenLevelUp()
    {
        profileOpen = false;
        enhanceOpen = false;
        amplifyOpen = false;
        levelUpOpen = true;
    }

    private static void CloseLevelUp()
    {
        levelUpOpen = false;
        // 升级面板从个人信息打开，关闭后返回个人信息。
        profileOpen = true;
    }

    private static void HandleLevelUpPressed(float x, float y)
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

    /// <summary>形象选择弹窗：列出全部皮肤，已解锁可点击切换，未解锁显示 lock2 覆盖层。</summary>
    private static void DrawAvatarPicker(Canvas target)
    {
        target.FillPaint = new SolidPaint(Color.FromArgb(150, 0, 0, 0));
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
                target.FillPaint = new SolidPaint(Color.FromArgb(140, 180, 180, 180));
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

    private static void HandleAvatarPickerPressed(float x, float y)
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

    private static void DrawAmplifyButton(Canvas target, float centerX, float centerY, string text, bool enabled, float radius)
    {
        target.FillPaint = enabled ? PaperPaint : new SolidPaint(Color.FromArgb(255, 240, 240, 240));
        target.FillCircle(centerX, centerY, radius);
        target.StrokePaint = enabled ? InkPaint : MutedPaint;
        target.StrokeWidth = 4f;
        target.StrokeCircle(centerX, centerY, radius);
        DrawInkCenteredText(target, text, centerX, centerY, radius * 1.6f, enabled ? Ink : Muted);
    }

    /// <summary>增幅面板：纵向 5 行 × 3 列，每行 [− 大圆 +] [Lv 小圆] [攻+血+ 文字]。</summary>
    private static void DrawAmplifyPanel(Canvas target)
    {
        target.FillPaint = new SolidPaint(Color.FromArgb(255, 0, 0, 0));
        target.FillRectangle(0, 0, DesignWidth, DesignHeight);

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(AmplifyPanelX, AmplifyPanelY, AmplifyPanelWidth, AmplifyPanelHeight, 30f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 6f;
        target.StrokeRoundedRectangle(AmplifyPanelX, AmplifyPanelY, AmplifyPanelWidth, AmplifyPanelHeight, 30f);

        DrawText(target, "×", AmplifyPanelX + AmplifyPanelWidth - 50f, AmplifyPanelY + 55f, 48f, Muted);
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
            target.FillPaint = slotAmplifyLevels[i] > 0 ? PaperPaint : new SolidPaint(Color.FromArgb(255, 245, 245, 245));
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

    private static void HandleAmplifyPressed(float x, float y)
    {
        if (IsInsideCircle(x, y, AmplifyPanelX + AmplifyPanelWidth - 50f, AmplifyPanelY + 55f, 40f) ||
            x < AmplifyPanelX || x > AmplifyPanelX + AmplifyPanelWidth ||
            y < AmplifyPanelY || y > AmplifyPanelY + AmplifyPanelHeight)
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

    /// <summary>个人信息面板：形象、昵称等级攻击生命、武器栏、可下滑的 60 格背包。</summary>
    private static void DrawProfilePanel(Canvas target)
    {
        target.FillPaint = new SolidPaint(Color.FromArgb(120, 0, 0, 0));
        target.FillRectangle(0, 0, DesignWidth, DesignHeight);

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(ProfilePanelX, ProfilePanelY, ProfilePanelWidth, ProfilePanelHeight, 30f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 6f;
        target.StrokeRoundedRectangle(ProfilePanelX, ProfilePanelY, ProfilePanelWidth, ProfilePanelHeight, 30f);

        // 关闭按钮
        DrawText(target, "×", ProfileCloseCenterX, ProfileCloseCenterY, 54f, Muted);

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

        // 金币与钻石数量移到面板顶部一行，避免压住昵称等信息。
        target.DrawImage(GoldImage, ProfilePanelX + 40f, ProfilePanelY + 9f, 60f, 34f);
        DrawTextRight(target, FormatNumber(coinCount), ProfilePanelX + 200f, ProfilePanelY + 26f, 30f, Ink);
        target.DrawImage(DiamondImage, ProfilePanelX + 240f, ProfilePanelY + 9f, 34f, 34f);
        DrawTextRight(target, FormatNumber(diamondCount), ProfilePanelX + 380f, ProfilePanelY + 26f, 30f, Ink);

        DrawText(target, "昵称：" + PlayerNickname, infoCenterX, ProfileInfoY + 150f, 36f, Ink);
        DrawText(target, "等级：" + PlayerDisplayLevel, infoCenterX, ProfileInfoY + 205f, 30f, Ink);
        DrawText(target, "攻击：" + playerAttack, infoCenterX, ProfileInfoY + 250f, 30f, Ink);
        DrawText(target, "生命：" + playerMaxHp, infoCenterX, ProfileInfoY + 295f, 30f, Ink);
        DrawText(target, "点击查看详细属性", infoCenterX, ProfileInfoY + 340f, 24f, Muted);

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

        // 武器碎片清单：只列 ownedEquipment 里拥有的武器（三选一都可能），按武器顺序取有碎片的。
        var shardEntries = ownedEquipment
            .Where(w => weaponShardCounts.TryGetValue(w.Id, out var n) && n > 0)
            .Select(w => (Weapon: w, Count: weaponShardCounts[w.Id]))
            .ToList();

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

            // 突破水晶：背包第一个格子。
            if (i == 0 && crystalCount > 0)
            {
                target.DrawImage(CrystalImage, slotX + 15f, slotY + 30f, 80f, 48f);
                DrawTextRight(
                    target,
                    "x" + crystalCount,
                    slotX + BackpackSlotSize - 12f,
                    slotY + BackpackSlotSize - 18f,
                    24f,
                    Ink);
            }
            // 武器碎片：水晶之后依次填入（剑/杖/枪，按 ownedEquipment 里的顺序）。
            else if (i - 1 >= 0 && i - 1 < shardEntries.Count)
            {
                var (weapon, count) = shardEntries[i - 1];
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
            target.FillPaint = new SolidPaint(Color.FromArgb(255, 226, 226, 226));
            target.FillRoundedRectangle(trackX, trackY, 8f, trackHeight, 4f);
            target.FillPaint = MutedPaint;
            target.FillRoundedRectangle(trackX, thumbY, 8f, thumbHeight, 4f);
        }

        DrawText(target, "点击空白处关闭", DesignWidth / 2f, ProfilePanelY + ProfilePanelHeight + 48f, 26f, Muted);
    }

    /// <summary>强化面板：强化前后属性对比、消耗金币、确认按钮与装备背包。</summary>
    private static void DrawEnhancePanel(Canvas target)
    {
        target.FillPaint = new SolidPaint(Color.FromArgb(120, 0, 0, 0));
        target.FillRectangle(0, 0, DesignWidth, DesignHeight);

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(EnhancePanelX, EnhancePanelY, EnhancePanelWidth, EnhancePanelHeight, 30f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 6f;
        target.StrokeRoundedRectangle(EnhancePanelX, EnhancePanelY, EnhancePanelWidth, EnhancePanelHeight, 30f);

        DrawText(target, "×", ProfileCloseCenterX, ProfileCloseCenterY, 54f, Muted);

        // 顶部 Tab：强化 / 升阶，点击切换。
        const float tabY = 205f;
        const float tabFont = 44f;
        const float tabGap = 80f;
        float tabCenterX = DesignWidth / 2f;
        float tabEnhanceCenter = tabCenterX - tabGap / 2f;
        float tabGradeCenter = tabCenterX + tabGap / 2f;
        DrawText(target, "强化", tabEnhanceCenter, tabY, tabFont, enhanceTab == 0 ? Ink : Muted);
        DrawText(target, "升阶", tabGradeCenter, tabY, tabFont, enhanceTab == 1 ? Ink : Muted);

        // 顶部右侧金币余额。
        target.DrawImage(GoldImage, 760f, 176f, 60f, 34f);
        DrawTextRight(target, FormatNumber(coinCount), 930f, 194f, 28f, Ink);

        var enhanceWeapon = EnhanceSelectedWeapon;

        if (enhanceTab == 0)
        {
            DrawEnhanceTab(target, enhanceWeapon);
        }
        else
        {
            DrawGradeUpTab(target, enhanceWeapon);
        }

        // 两个 Tab 共享的武器背包 + 底文字。
        DrawEnhanceBackpack(target, enhanceWeapon);
    }

    /// <summary>强化/升阶面板共享的装备背包 + 底部提示文字。</summary>
    private static void DrawEnhanceBackpack(Canvas target, Equipment? enhanceWeapon)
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

        for (var i = 0; i < ownedEquipment.Count; i++)
        {
            GetEnhanceGridSlot(i, out var slotX, out var slotY);
            if (slotY + EnhanceSlotSize < slotTop || slotY > slotBot) continue;

            var isSelected = ownedEquipment[i] == enhanceWeapon;
            target.FillPaint = SlotPaint;
            target.FillRoundedRectangle(slotX, slotY, EnhanceSlotSize, EnhanceSlotSize, 12f);
            target.StrokePaint = isSelected ? InkPaint : MutedPaint;
            target.StrokeWidth = isSelected ? 5f : 3f;
            target.StrokeRoundedRectangle(slotX, slotY, EnhanceSlotSize, EnhanceSlotSize, 12f);

            var weapon = ownedEquipment[i];
            float iconW = EnhanceSlotSize * 0.78f;
            float iconH = iconW * weapon.SlotHeight / weapon.SlotWidth;
            if (iconH > EnhanceSlotSize * 0.7f)
            {
                iconH = EnhanceSlotSize * 0.7f;
                iconW = iconH * weapon.SlotWidth / weapon.SlotHeight;
            }
            DrawWeaponIcon(target, weapon, slotX + EnhanceSlotSize / 2f, slotY + EnhanceSlotSize / 2f, iconW, iconH);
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
    private static void DrawGradeUpTab(Canvas target, Equipment? w)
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
        const float btnH = 96f;
        float btnX = (DesignWidth - btnW) / 2f;
        float btnY = EnhanceConfirmY;
        var canUp = CanGradeUp(w);
        target.FillPaint = canUp ? InkPaint : new SolidPaint(Color.FromArgb(140, 140, 140, 140));
        target.FillRoundedRectangle(btnX, btnY, btnW, btnH, 18f);
        DrawInkCenteredText(target, "升阶", btnX + btnW / 2f, btnY + btnH / 2f, 38f, PaperPaint.Color);
    }

    // —— 升级独立弹层 ——
    // 纵向分布（面板 Y=120, H=1700, 底=1820）：
    //   标题(250) → 主角形象(330-810) → Lv(880)
    //   → 属性并排(950-1270) → 消耗(1380) → 确认按钮(1480-1576)
    //   底部留 244f 呼吸，顶部标题距顶 130f 不挤
    private const float LevelUpPanelX = 90f;
    private const float LevelUpPanelY = 120f;
    private const float LevelUpPanelWidth = 900f;
    private const float LevelUpPanelHeight = 1700f;
    private static float LevelUpPanelCloseCenterX => LevelUpPanelX + LevelUpPanelWidth - 56f;
    private static float LevelUpPanelCloseCenterY => LevelUpPanelY + 56f;
    private const float LevelUpPanelCloseHitR = 50f;
    private const float LevelUpTitleY = LevelUpPanelY + 130f;
    // 主角形象。
    private const float LevelUpAvatarTop = LevelUpPanelY + 210f;
    private const float LevelUpAvatarW = 360f;
    private const float LevelUpAvatarH = 540f;
    private const float LevelUpLvLabelY = LevelUpAvatarTop + LevelUpAvatarH + 70f;
    // 两属性框：并排居中对称，间距自动均分；框内文字垂直居中。
    private const float LevelUpStatW = 280f;
    private const float LevelUpStatH = 360f;
    private const float LevelUpStatTop = LevelUpLvLabelY + 70f;
    private static float LevelUpStatGap => (LevelUpPanelWidth - LevelUpStatW * 2) / 3f;
    private static float LevelUpStatLeftX => LevelUpPanelX + LevelUpStatGap;
    private static float LevelUpStatRightX => LevelUpPanelX + LevelUpStatGap * 2 + LevelUpStatW;
    private const float LevelUpConfirmW = 420f;
    private const float LevelUpConfirmH = 96f;
    private const float LevelUpConfirmY = LevelUpPanelY + 1450f;
    private const float LevelUpConfirmX = LevelUpPanelX + (LevelUpPanelWidth - LevelUpConfirmW) / 2f;

    private static bool CanLevelUp() => crystalCount >= GetLevelUpCost();
    private static void TryLevelUp()
    {
        var cost = GetLevelUpCost();
        if (crystalCount < cost) return;
        crystalCount -= cost;
        playerUpgradeLevel += 1;
        RecalculatePlayerStats();
        playerHp = Math.Min(playerHp + playerMaxHp / 10, playerMaxHp); // 升级顺便回 10% 血
        TrySave();
    }

    private static void DrawLevelUpPanel(Canvas target)
    {
        // 背景遮罩。
        target.FillPaint = new SolidPaint(Color.FromArgb(140, 0, 0, 0));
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
        DrawInkCenteredText(target, "×", LevelUpPanelCloseCenterX, LevelUpPanelCloseCenterY, 54f, Muted);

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
        DrawInkCenteredText(target, $"加成 +{playerUpgradeLevel * 10}%", curCx, curY + 290f, 28f, Muted);

        // 升级后属性框（右）。
        int nextLevel = playerUpgradeLevel + 1;
        float nextMult = 1f + nextLevel * 0.1f;
        float baseAttack = playerUpgradeLevel > 0 ? playerAttack / (1f + playerUpgradeLevel * 0.1f) : playerAttack;
        float baseMaxHp = playerUpgradeLevel > 0 ? playerMaxHp / (1f + playerUpgradeLevel * 0.1f) : playerMaxHp;
        int nextAttack = (int)Math.Round(baseAttack * nextMult);
        int nextMaxHp = (int)Math.Round(baseMaxHp * nextMult);

        float nX = LevelUpStatRightX;
        float nCx = nX + LevelUpStatW / 2f;
        target.StrokeRoundedRectangle(nX, curY, LevelUpStatW, LevelUpStatH, 20f);
        DrawInkCenteredText(target, "升级后", nCx, curY + 70f, 30f, Muted);
        DrawInkCenteredText(target, $"攻击 {nextAttack}", nCx, curY + 150f, 40f, Ink);
        DrawInkCenteredText(target, $"生命 {nextMaxHp}", nCx, curY + 220f, 40f, Ink);
        DrawInkCenteredText(target, $"加成 +{nextLevel * 10}%", nCx, curY + 290f, 28f, Muted);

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
        target.FillPaint = ok ? InkPaint : new SolidPaint(Color.FromArgb(140, 140, 140, 140));
        target.FillRoundedRectangle(LevelUpConfirmX, LevelUpConfirmY, LevelUpConfirmW, LevelUpConfirmH, 18f);
        DrawInkCenteredText(target, "升级",
            LevelUpConfirmX + LevelUpConfirmW / 2f,
            LevelUpConfirmY + LevelUpConfirmH / 2f,
            38f, PaperPaint.Color);
    }

    /// <summary>升阶面板的武器品阶+属性框：与 DrawEnhanceBox 同款布局/尺寸。next=false=当前，next=true=升阶后。</summary>
    private static void DrawGradeBox(Canvas target, float leftX, Equipment? w, bool next = false)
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
        float mult = (float)Math.Pow(1.1, g);
        DrawText(target, $"攻击 +{w.AttackBonus * (w.EnhanceLevel + 1) * mult:0}", cx, boxY + boxH + 40f, 30f, Ink);
        DrawText(target, $"生命 +{w.MaxHpBonus * (w.EnhanceLevel + 1) * mult:0}", cx, boxY + boxH + 84f, 30f, Ink);
    }

    /// <summary>Tab=0：原有强化面板内容（前后属性对比 / 金币消耗 / 主按钮 / 倍率）。</summary>
    private static void DrawEnhanceTab(Canvas target, Equipment? enhanceWeapon)
    {
        var enhanceLevel = enhanceWeapon?.EnhanceLevel ?? 0;
        DrawEnhanceBox(target, EnhanceBeforeX, enhanceWeapon, enhanceLevel);
        target.DrawImage(
            EnhanceArrowImage,
            EnhanceArrowCenterX - EnhanceArrowWidth / 2f,
            EnhanceArrowCenterY - EnhanceArrowHeight / 2f,
            EnhanceArrowWidth,
            EnhanceArrowHeight);
        // 右边框：根据当前选中的倍率展示本次实际强化后的等级。
        var mult = CanShowBatchButtons ? enhanceSelectedMultiplier : 1;
        var maxN = mult <= 0 ? int.MaxValue : mult;
        var (actualCount, _) = enhanceWeapon != null ? CalcEnhanceBatch(enhanceWeapon, maxN) : (0, 0L);
        DrawEnhanceBox(target, EnhanceAfterX, enhanceWeapon, enhanceLevel + actualCount);

        DrawEnhanceCostText(target);

        DrawEnhanceMainButton(target);
        // 竖列倍率选项：仅用户点过右半展开、且允许展开时才绘制。
        if (enhanceMultiplierExpanded && CanShowBatchButtons)
        {
            DrawEnhanceSideBatchButtons(target);
        }
    }

    /// <summary>强化面板背包格子的左上角坐标（带滚动偏移）。</summary>
    private static void GetEnhanceGridSlot(int index, out float x, out float y)
    {
        var gridWidth = EnhanceBackpackColumns * EnhanceSlotSize +
                        (EnhanceBackpackColumns - 1) * EnhanceSlotGap;
        var gridX = EnhanceBackpackX + (EnhanceBackpackWidth - gridWidth) / 2f;
        const float gridTopPad = 20f;
        var step = EnhanceSlotSize + EnhanceSlotGap;
        x = gridX + index % EnhanceBackpackColumns * step;
        y = EnhanceBackpackY + gridTopPad + index / EnhanceBackpackColumns * step + enhanceBackpackScrollOffset;
    }

    private static float EnhanceGridTotalHeight(int weaponCount)
    {
        if (weaponCount <= 0) return 0;
        int rows = (weaponCount + EnhanceBackpackColumns - 1) / EnhanceBackpackColumns;
        return rows * EnhanceSlotSize + (rows - 1) * EnhanceSlotGap;
    }

    private static float ClampEnhanceScroll(float offset)
    {
        const float pad = 20f;
        float visible = EnhanceBackpackHeight - pad * 2;
        float total = EnhanceGridTotalHeight(ownedEquipment.Count);
        float min = total > visible ? -(total - visible) : 0f;
        if (offset > 0) offset = 0;
        if (offset < min) offset = min;
        return offset;
    }

    /// <summary>
    /// 强化面板的「消耗金币」文字：根据当前倍率动态计算实际能升几级 + 总消耗。
    /// 单级时等同于"消耗金币 xxx"；批量时显示"强化 x 级  消耗 y 金币"。
    /// 引导挖洞时也要重绘一次。
    /// </summary>
    private static void DrawEnhanceCostText(Canvas target)
    {
        var weapon = EnhanceSelectedWeapon;
        var mult = CanShowBatchButtons ? enhanceSelectedMultiplier : 1;
        if (weapon is null)
        {
            DrawText(target, "消耗金币 0", DesignWidth / 2f, EnhanceCostCenterY, 34f, Muted);
            return;
        }
        var maxN = mult <= 0 ? int.MaxValue : mult;
        var (actual, totalCost) = CalcEnhanceBatch(weapon, maxN);
        var affordable = actual > 0;
        string label = mult == 1
            ? "消耗金币 " + FormatNumber(totalCost)
            : "强化 " + actual + " 级  消耗 " + FormatNumber(totalCost) + " 金币";
        DrawText(target, label, DesignWidth / 2f, EnhanceCostCenterY, 30f, affordable ? Ink : Muted);
    }

    /// <summary>主按钮：左半「强化」70%、右半当前倍率 30%，竖线分隔。</summary>
    private static void DrawEnhanceMainButton(Canvas target)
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
    private static void DrawEnhanceSideBatchButtons(Canvas target)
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
    private static void DrawEnhanceBox(Canvas target, float x, Equipment? weapon, int level)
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

    private static float SmoothStep(float t)
    {
        return t * t * (3f - 2f * t);
    }

    private static PointF Lerp(PointF from, PointF to, float t)
    {
        return new PointF(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t);
    }

    private static void DrawPlayer(Canvas target, long nowMs)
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
    private static PointF GetPlayerOffset(long nowMs)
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

        if (attackWeapon == MagicWand || attackWeapon == Pistol)
        {
            // 远程武器在原地施法/射击，主角保持不动。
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

    private static void DrawBottomButtons(Canvas target)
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
    private static bool IsButtonLocked(int buttonIndex)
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
    private static void DrawEnhanceGuide(Canvas target, long nowMs)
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
    private static void DrawIntroGuide(Canvas target)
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
    private static void DrawWeaponGiftGuide(Canvas target)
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

    /// <summary>武器详情弹窗：属性、技能、特效、简介，并提供「更换」「卸下」。</summary>
    private static void DrawWeaponInfoPopup(Canvas target)
    {
        var weapon = equippedSlots[weaponInfoSlot];
        if (weapon is null)
        {
            return;
        }

        target.FillPaint = new SolidPaint(Color.FromArgb(130, 0, 0, 0));
        target.FillRectangle(0f, 0f, DesignWidth, DesignHeight);

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(WeaponInfoX, WeaponInfoY, WeaponInfoWidth, WeaponInfoHeight, 30f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 6f;
        target.StrokeRoundedRectangle(WeaponInfoX, WeaponInfoY, WeaponInfoWidth, WeaponInfoHeight, 30f);

        DrawText(target, "×", WeaponInfoCloseCenterX, WeaponInfoCloseCenterY, 50f, Muted);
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

        DrawWeaponInfoButton(target, WeaponInfoX + 60f, "更换");
        DrawWeaponInfoButton(target, WeaponInfoX + WeaponInfoWidth - 60f - WeaponInfoButtonWidth, "卸下");
    }

    private static void DrawWeaponInfoButton(Canvas target, float x, string text)
    {
        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(x, WeaponInfoButtonY, WeaponInfoButtonWidth, WeaponInfoButtonHeight, 16f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 5f;
        target.StrokeRoundedRectangle(x, WeaponInfoButtonY, WeaponInfoButtonWidth, WeaponInfoButtonHeight, 16f);
        DrawInkCenteredText(target, text, x + WeaponInfoButtonWidth / 2f, WeaponInfoButtonY + WeaponInfoButtonHeight / 2f, 36f, Ink);
    }

    /// <summary>更换装备弹窗：列出背包里未装备的武器，点击即装备到目标槽位。</summary>
    private static void DrawWeaponPickerPopup(Canvas target)
    {
        target.FillPaint = new SolidPaint(Color.FromArgb(130, 0, 0, 0));
        target.FillRectangle(0f, 0f, DesignWidth, DesignHeight);

        target.FillPaint = PaperPaint;
        target.FillRoundedRectangle(WeaponPickerX, WeaponPickerY, WeaponPickerWidth, WeaponPickerHeight, 30f);
        target.StrokePaint = InkPaint;
        target.StrokeWidth = 6f;
        target.StrokeRoundedRectangle(WeaponPickerX, WeaponPickerY, WeaponPickerWidth, WeaponPickerHeight, 30f);

        DrawText(
            target,
            "×",
            WeaponPickerX + WeaponPickerWidth - 46f,
            WeaponPickerY + 46f,
            50f,
            Muted);
        DrawText(target, "选择装备", DesignWidth / 2f, WeaponPickerY + 72f, 40f, Ink);

        var available = GetAvailableWeapons();
        if (available.Count == 0)
        {
            DrawText(target, "背包里没有其他装备", DesignWidth / 2f, WeaponPickerY + 360f, 30f, Muted);
            return;
        }

        var count = Math.Min(available.Count, WeaponPickerMaxRows);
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

            var weapon = available[i];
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
        }

        DrawText(
            target,
            "点击空白处关闭",
            DesignWidth / 2f,
            WeaponPickerY + WeaponPickerHeight - 42f,
            26f,
            Muted);
    }

    /// <summary>按最大宽度折行绘制文本（中文字符按一个字号宽度估算）。</summary>
    private static void DrawWrappedText(
        Canvas target,
        string text,
        float centerX,
        float startY,
        float fontSize,
        Color color,
        float maxWidth,
        float lineHeight)
    {
        var maxChars = Math.Max(1, (int)(maxWidth / fontSize));
        var lineY = startY;
        for (var index = 0; index < text.Length; index += maxChars)
        {
            var length = Math.Min(maxChars, text.Length - index);
            DrawText(target, text.Substring(index, length), centerX, lineY, fontSize, color);
            lineY += lineHeight;
        }
    }

    /// <summary>
    /// 第一关宝箱引导：全屏暗化后重新绘制洞内场景露出宝箱，
    /// 并由魔法少女提示打开宝箱。
    /// </summary>
    private static void DrawChestGuide(Canvas target, long nowMs)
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
    private static void DrawEnhanceConfirmGuide(Canvas target)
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
    private static void FillPaper(Canvas target)
    {
        target.FillPaint = PaperPaint;
        target.FillRectangle(0f, 0f, DesignWidth, DesignHeight);
    }

    /// <summary>绘制全屏黑色半透明滤镜（单块填充，不会出现拼接亮缝）。</summary>
    private static void FillFilterOverlay(Canvas target)
    {
        target.FillPaint = new SolidPaint(Color.FromArgb(170, 0, 0, 0));
        target.FillRectangle(0f, 0f, DesignWidth, DesignHeight);
    }

    private static void DrawDeadPopup(Canvas target)
    {
        target.FillPaint = new SolidPaint(Color.FromArgb(90, 0, 0, 0));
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
    private static void DrawTutorialClearPopup(Canvas target)
    {
        target.FillPaint = new SolidPaint(Color.FromArgb(110, 0, 0, 0));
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

    /// <summary>
    /// 按实际测量宽度居中绘制文本（左侧对齐 + 手动偏移），
    /// 不依赖对齐标志，保证任意分辨率与缩放比例下都严格居中。
    /// </summary>
    private static void DrawCenteredText(Canvas target, string text, float centerX, float y, float fontSize, Color color)
    {
        if (fontId < 0)
        {
            return;
        }

        target.FontFaceId(fontId);
        target.FontSize = fontSize;
        target.TextAlign = TextAlign.Left | TextAlign.Middle;
        target.FillPaint = color;
        var advance = target.MeasureText(0f, 0f, text).advance;
        target.DrawText(centerX - advance / 2f, y, text);
    }

    /// <summary>
    /// 按实测墨迹框中心绘制文本：水平用 Center 对齐（x 即文本中心），
    /// 垂直用基线 + 实测墨迹上下边界反推，落点只由目标中心决定，
    /// 不依赖 TextAlign.Middle 的行盒换算，也不会因绘制时机不同而上下移动。
    /// </summary>
    private static void DrawInkCenteredText(Canvas target, string text, float centerX, float centerY, float fontSize, Color color)
    {
        if (fontId < 0)
        {
            return;
        }

        target.FontFaceId(fontId);
        target.FontSize = fontSize;
        target.TextAlign = TextAlign.Left;
        target.FillPaint = color;
        var metrics = target.MeasureText(0f, 0f, text);
        var inkCenterOffset = metrics.bounds.Top + metrics.bounds.Height / 2f;
        target.TextAlign = TextAlign.Center;
        target.DrawText(centerX, centerY - inkCenterOffset, text);
    }

    /// <summary>
    /// 等比 contain 绘制图片：在以 (centerX, centerY) 为中心的 maxW×maxH 框内，
    /// 按原图比例 imgW:imgH 缩放后居中绘制，绝不拉长变形。任意分辨率/缩放比例下比例恒定。
    /// </summary>
    private static void DrawImageContain(Canvas target, GameCore.ResourceType.Image image,
        float imgW, float imgH, float centerX, float centerY, float maxW, float maxH)
    {
        if (imgW <= 0f || imgH <= 0f) return;
        float scale = Math.Min(maxW / imgW, maxH / imgH);
        float drawW = imgW * scale;
        float drawH = imgH * scale;
        target.DrawImage(image, centerX - drawW / 2f, centerY - drawH / 2f, drawW, drawH);
    }

    private static void DrawText(Canvas target, string text, float x, float y, float fontSize, Color color)
    {
        if (fontId < 0)
        {
            return;
        }

        target.FontFaceId(fontId);
        target.FontSize = fontSize;
        target.TextAlign = TextAlign.Center | TextAlign.Middle;
        target.FillPaint = color;
        target.DrawText(x, y, text);
    }

    private static void DrawTextRight(Canvas target, string text, float rightX, float y, float fontSize, Color color)
    {
        if (fontId < 0)
        {
            return;
        }

        target.FontFaceId(fontId);
        target.FontSize = fontSize;
        target.TextAlign = TextAlign.Right | TextAlign.Middle;
        target.FillPaint = color;
        target.DrawText(rightX, y, text);
    }

    /// <summary>大数值显示：一万以上按万/亿/兆/京换算，最多保留两位小数。</summary>
    private static string FormatNumber(long value)
    {
        if (value < 10000)
        {
            return value.ToString();
        }

        string[] units = { "", "万", "亿", "兆", "京" };
        var scaled = (double)value;
        var unit = 0;
        while (scaled >= 10000 && unit < units.Length - 1)
        {
            scaled /= 10000;
            unit++;
        }

        return scaled.ToString("0.##") + units[unit];
    }

    private static void Stop()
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
