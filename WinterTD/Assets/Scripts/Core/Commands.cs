using System.IO;

namespace WinterTD.Core
{
    public enum CommandType : byte { Build = 1, Upgrade = 2, Sell = 3, Ready = 4, Surrender = 5 }

    /// <summary>
    /// 플레이어 입력의 유일한 형태. 락스텝 멀티에서는 이 5바이트만 네트워크로 오간다.
    /// </summary>
    public struct Command
    {
        public CommandType Type;
        public byte Player;
        public byte X, Y;
        public TowerType Tower;

        public static Command Build(int p, int x, int y, TowerType t) => new Command { Type = CommandType.Build, Player = (byte)p, X = (byte)x, Y = (byte)y, Tower = t };
        public static Command Upgrade(int p, int x, int y) => new Command { Type = CommandType.Upgrade, Player = (byte)p, X = (byte)x, Y = (byte)y };
        public static Command Sell(int p, int x, int y) => new Command { Type = CommandType.Sell, Player = (byte)p, X = (byte)x, Y = (byte)y };
        public static Command Ready(int p) => new Command { Type = CommandType.Ready, Player = (byte)p };
        public static Command Surrender(int p) => new Command { Type = CommandType.Surrender, Player = (byte)p };

        public void Write(BinaryWriter w) { w.Write((byte)Type); w.Write(Player); w.Write(X); w.Write(Y); w.Write((byte)Tower); }
        public static Command Read(BinaryReader r) => new Command
        {
            Type = (CommandType)r.ReadByte(), Player = r.ReadByte(), X = r.ReadByte(), Y = r.ReadByte(), Tower = (TowerType)r.ReadByte(),
        };

        public override string ToString() => $"{Type} p{Player} ({X},{Y}) {Tower}";
    }

    public enum MatchEventType : byte
    {
        PhaseChanged, RoundStarted,
        TowerBuilt, TowerUpgraded, TowerSold, TowerFired,
        SoldierSpawned, SoldierHit, SoldierKilled, SoldierLeaked,
        CoreDamaged, PlayerEliminated, IncomeGained, GameOver,
        CommandRejected,
    }

    /// <summary>뷰(이펙트/사운드/UI)가 소비하는 이벤트. 시뮬레이션 결과에는 영향 없음.</summary>
    public struct MatchEvent
    {
        public MatchEventType Type;
        public int Board;   // 이벤트가 일어난 보드(=플레이어) 인덱스
        public int A, B;    // 타입별 의미: 타워/병사 Id, 금액, 대상 등
        public int Value;
        public FixVec2 Pos;

        public override string ToString() => $"[{Type}] board{Board} A={A} B={B} V={Value}";
    }
}
