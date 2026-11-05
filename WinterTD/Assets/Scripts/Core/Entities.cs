namespace WinterTD.Core
{
    public sealed class Tower
    {
        public int Id;
        public TowerType Type;
        public int Level = 1;
        public int X, Y;
        public int Cooldown;
        public TowerDef Def => Database.Tower(Type);
        public int LevelIndex => Level - 1;
    }

    public sealed class Soldier
    {
        public int Id;
        public SoldierType Type;
        /// <summary>보낸 플레이어 인덱스. 중립이면 -1.</summary>
        public int Sender = -1;
        public int Hp, MaxHp, Armor, LeakDamage, Bounty;
        public Fix Speed;      // 타일/틱
        public Fix Distance;   // 경로상 진행 거리
        public FixVec2 Pos;
        public int SlowTicks, SlowPercent;
        public bool Alive = true;
        public SoldierDef Def => Database.Soldier(Type);
    }

    public struct PendingHit
    {
        public int TowerId;
        public TowerType From;
        public int TargetId;
        public FixVec2 TargetPos;
        public int TicksLeft;
        public int Damage;
        public Fix Splash;
        public int SlowPercent, SlowTicks;
    }

    public struct SpawnOrder
    {
        public SoldierType Type;
        public int Sender;
        public int HpPercent;
    }

    public sealed class PlayerState
    {
        public int Index;
        public string Name;
        public bool IsBot;
        public BotDifficulty Difficulty;
        public int Hp = GameRules.StartHp;
        public int Gold = GameRules.StartGold;
        public bool Alive = true;
        public bool Ready;
        public int Placement;          // 1 = 우승. 0 = 아직 진행 중
        public int SendingTo = -1;     // 이번 라운드 내 병사가 가는 보드
        public int ReceivingFrom = -1; // 이번 라운드 내 보드로 오는 병사의 주인
        public int Kills, Leaks;
        public Board Board;
        public BotBrain Bot;
    }

    public enum BotDifficulty : byte { Easy, Normal, Hard }
}
