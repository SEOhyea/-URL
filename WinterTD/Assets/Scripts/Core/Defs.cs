namespace WinterTD.Core
{
    public enum TowerType : byte
    {
        None = 0,
        IcicleTower = 1, // 고드름 탑 : 단일 대상 속사
        SnowMortar = 2,  // 눈덩이 포대 : 범위 피해
        FrostSpire = 3,  // 서리 첨탑 : 감속
        Barracks = 4,    // 설원 병영 : 설원 보병 파견
        SledLodge = 5,   // 썰매 산장 : 빠른 썰매 척후병 파견
        GolemForge = 6,  // 얼음 골렘 공방 : 탱커 파견
        CrystalMine = 7, // 수정 광산 : 라운드 수입
    }

    public enum TowerRole : byte { Defense, Spawner, Economy }

    public enum SoldierType : byte
    {
        SnowGuard = 0, // 설원 보병
        SledScout = 1, // 썰매 척후병
        IceGolem = 2,  // 얼음 골렘
        Wraith = 3,    // (중립) 서리 망령
        Yeti = 4,      // (중립) 설인 — 5라운드마다 보스
    }

    public sealed class TowerDef
    {
        public TowerType Type;
        public TowerRole Role;
        public string Id;          // 에셋/사운드 키 (snake_case)
        public string NameKo;
        public int[] Cost;         // [건설, 2레벨 업글, 3레벨 업글]
        public int[] Damage;
        public Fix[] Range;
        public int[] CooldownTicks;
        public Fix[] SplashRadius; // 0 이면 단일 대상
        public int[] SlowPercent;
        public int SlowTicks;
        public int ProjectileTicks;
        public SoldierType Spawns;
        public int[] SpawnCount;   // 라운드당 파견 수
        public int[] Income;       // 라운드당 골드

        public const int MaxLevel = 3;

        public int TotalSpent(int level)
        {
            int sum = 0;
            for (int i = 0; i < level; i++) sum += Cost[i];
            return sum;
        }
    }

    public sealed class SoldierDef
    {
        public SoldierType Type;
        public string Id;
        public string NameKo;
        public int Hp;
        public Fix SpeedPerSecond; // 타일/초
        public int Armor;          // 고정 피해 감소 (최소 1 피해)
        public int LeakDamage;     // 코어 도달 시 체력 피해
        public int Bounty;         // 처치 시 방어자 골드
        public bool Neutral;
    }

    /// <summary>모든 밸런스 수치. 정수/고정소수점만 사용.</summary>
    public static class GameRules
    {
        public const int TicksPerSecond = 20;
        public const int TicksPerTurn = 2;          // 락스텝 턴 = 100ms
        public const int MaxPlayers = 8;

        public const int StartGold = 30;
        public const int StartHp = 100;
        public const int PrepTicks = 15 * TicksPerSecond;
        public const int BattleMaxTicks = 60 * TicksPerSecond;
        public const int RoundEndTicks = 3 * TicksPerSecond;
        public const int SpawnIntervalTicks = 10;

        public const int BaseIncome = 8;
        public const int InterestPer = 10;   // 보유 10골드당 +1
        public const int InterestMax = 4;
        public const int SellRefundPercent = 70;
        public const int LeakGoldToSender = 1;

        /// <summary>라운드가 길어질수록 누수 피해 증가 → 게임이 반드시 끝나도록.</summary>
        public static int LeakMultiplierPercent(int round) => 100 + (round / 4) * 50;

        public static int NeutralCount(int round) => 4 + round / 2;
        /// <summary>라운드마다 +NeutralGrowthPercent% 복리. 경제도 복리로 크므로 선형이면 게임이 끝나지 않는다.</summary>
        public const int NeutralGrowthPercent = 17;
        public static int NeutralHpPercent(int round)
        {
            int hp = 100;
            for (int r = 1; r < round; r++) hp = hp * (100 + NeutralGrowthPercent) / 100;
            return hp;
        }
        public static bool IsBossRound(int round) => round % 5 == 0;

        /// <summary>플레이어가 보낸 병사: 병영 레벨과 라운드에 따라 강화.</summary>
        public static int SentHpPercent(int round, int towerLevel) => NeutralHpPercent(round) * (100 + 60 * (towerLevel - 1)) / 100;
    }

    public static class Database
    {
        public static readonly TowerDef[] Towers = new TowerDef[8];
        public static readonly SoldierDef[] Soldiers = new SoldierDef[5];

        public static TowerDef Tower(TowerType t) => Towers[(int)t];
        public static SoldierDef Soldier(SoldierType t) => Soldiers[(int)t];

        private static Fix F(int num, int den = 1) => Fix.FromRatio(num, den);
        private static readonly int[] Zero3 = { 0, 0, 0 };
        private static readonly Fix[] FixZero3 = { Fix.Zero, Fix.Zero, Fix.Zero };

        static Database()
        {
            Towers[1] = new TowerDef
            {
                Type = TowerType.IcicleTower, Role = TowerRole.Defense, Id = "icicle_tower", NameKo = "고드름 탑",
                Cost = new[] { 10, 15, 25 }, Damage = new[] { 8, 14, 24 },
                Range = new[] { F(5, 2), F(11, 4), F(3) }, CooldownTicks = new[] { 12, 11, 10 },
                SplashRadius = FixZero3, SlowPercent = Zero3, ProjectileTicks = 4,
                SpawnCount = Zero3, Income = Zero3,
            };
            Towers[2] = new TowerDef
            {
                Type = TowerType.SnowMortar, Role = TowerRole.Defense, Id = "snow_mortar", NameKo = "눈덩이 포대",
                Cost = new[] { 15, 20, 35 }, Damage = new[] { 14, 24, 40 },
                Range = new[] { F(5, 2), F(5, 2), F(3) }, CooldownTicks = new[] { 30, 28, 25 },
                SplashRadius = new[] { F(1), F(11, 10), F(5, 4) }, SlowPercent = Zero3, ProjectileTicks = 10,
                SpawnCount = Zero3, Income = Zero3,
            };
            Towers[3] = new TowerDef
            {
                Type = TowerType.FrostSpire, Role = TowerRole.Defense, Id = "frost_spire", NameKo = "서리 첨탑",
                Cost = new[] { 12, 16, 28 }, Damage = new[] { 3, 5, 8 },
                Range = new[] { F(9, 4), F(5, 2), F(11, 4) }, CooldownTicks = new[] { 16, 16, 16 },
                SplashRadius = FixZero3, SlowPercent = new[] { 35, 45, 55 }, SlowTicks = 30, ProjectileTicks = 4,
                SpawnCount = Zero3, Income = Zero3,
            };
            Towers[4] = Spawner(TowerType.Barracks, "barracks", "설원 병영", new[] { 12, 18, 30 }, SoldierType.SnowGuard, new[] { 2, 3, 4 });
            Towers[5] = Spawner(TowerType.SledLodge, "sled_lodge", "썰매 산장", new[] { 10, 15, 25 }, SoldierType.SledScout, new[] { 3, 4, 6 });
            Towers[6] = Spawner(TowerType.GolemForge, "golem_forge", "얼음 골렘 공방", new[] { 20, 28, 45 }, SoldierType.IceGolem, new[] { 1, 2, 3 });
            Towers[7] = new TowerDef
            {
                Type = TowerType.CrystalMine, Role = TowerRole.Economy, Id = "crystal_mine", NameKo = "수정 광산",
                Cost = new[] { 15, 20, 30 }, Damage = Zero3, Range = FixZero3, CooldownTicks = Zero3,
                SplashRadius = FixZero3, SlowPercent = Zero3, SpawnCount = Zero3, Income = new[] { 2, 4, 7 },
            };

            Soldiers[0] = new SoldierDef { Type = SoldierType.SnowGuard, Id = "snow_guard", NameKo = "설원 보병", Hp = 60, SpeedPerSecond = F(1), Armor = 0, LeakDamage = 3, Bounty = 2 };
            Soldiers[1] = new SoldierDef { Type = SoldierType.SledScout, Id = "sled_scout", NameKo = "썰매 척후병", Hp = 30, SpeedPerSecond = F(9, 5), Armor = 0, LeakDamage = 2, Bounty = 1 };
            Soldiers[2] = new SoldierDef { Type = SoldierType.IceGolem, Id = "ice_golem", NameKo = "얼음 골렘", Hp = 200, SpeedPerSecond = F(3, 5), Armor = 3, LeakDamage = 6, Bounty = 5 };
            Soldiers[3] = new SoldierDef { Type = SoldierType.Wraith, Id = "frost_wraith", NameKo = "서리 망령", Hp = 25, SpeedPerSecond = F(1), Armor = 0, LeakDamage = 2, Bounty = 1, Neutral = true };
            Soldiers[4] = new SoldierDef { Type = SoldierType.Yeti, Id = "yeti", NameKo = "설인", Hp = 400, SpeedPerSecond = F(1, 2), Armor = 2, LeakDamage = 12, Bounty = 15, Neutral = true };
        }

        private static TowerDef Spawner(TowerType t, string id, string name, int[] cost, SoldierType s, int[] count) => new TowerDef
        {
            Type = t, Role = TowerRole.Spawner, Id = id, NameKo = name, Cost = cost,
            Damage = Zero3, Range = FixZero3, CooldownTicks = Zero3, SplashRadius = FixZero3, SlowPercent = Zero3,
            Spawns = s, SpawnCount = count, Income = Zero3,
        };
    }
}
