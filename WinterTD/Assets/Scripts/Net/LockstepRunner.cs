using System.Collections.Generic;
using WinterTD.Core;

namespace WinterTD.Net
{
    /// <summary>턴(100ms)마다 명령 묶음을 공급하는 쪽. 싱글=로컬 시계, 멀티=서버.</summary>
    public interface ITurnSource
    {
        void Submit(Command c);
        void Update(double deltaSeconds);
        bool TryDequeueTurn(out TurnBundle turn);
        void ReportHash(int turn, ulong hash);
        /// <summary>밀려 있는 턴 수 (멀티에서 따라잡기 판단용)</summary>
        int BufferedTurns { get; }
    }

    /// <summary>
    /// 싱글/멀티 공통 실행기. 화면(Unity)은 이 객체만 알면 되고,
    /// 상대가 AI인지 네트워크인지 신경 쓰지 않는다.
    /// </summary>
    public sealed class LockstepRunner
    {
        public readonly Match Match;
        public readonly int LocalPlayer;
        private readonly ITurnSource _source;
        public int TurnsProcessed { get; private set; }

        public LockstepRunner(Match match, int localPlayer, ITurnSource source)
        {
            Match = match;
            LocalPlayer = localPlayer;
            _source = source;
        }

        public PlayerState Me => Match.Players[LocalPlayer];

        public void Submit(Command c)
        {
            c.Player = (byte)LocalPlayer;
            _source.Submit(c);
        }

        /// <summary>프레임마다 호출. 처리한 턴 수 반환.</summary>
        public int Update(double deltaSeconds, int maxTurnsPerFrame = 8)
        {
            _source.Update(deltaSeconds);
            int processed = 0;
            while (processed < maxTurnsPerFrame && _source.TryDequeueTurn(out var turn))
            {
                foreach (var c in turn.Commands) Match.Apply(c);
                for (int i = 0; i < GameRules.TicksPerTurn; i++) Match.Step();
                TurnsProcessed++;
                processed++;
                if (turn.Turn % Protocol.HashEveryTurns == 0) _source.ReportHash(turn.Turn, Match.StateHash());
            }
            return processed;
        }
    }

    /// <summary>싱글 모드: 로컬 시계로 턴 생성. 배속(1x/2x) 및 일시정지 지원.</summary>
    public sealed class LocalTurnSource : ITurnSource
    {
        private readonly List<Command> _pending = new List<Command>();
        private readonly Queue<TurnBundle> _ready = new Queue<TurnBundle>();
        private double _acc;
        private int _turn;
        public double Speed = 1.0;
        public bool Paused;

        public int BufferedTurns => _ready.Count;
        public void Submit(Command c) => _pending.Add(c);
        public void ReportHash(int turn, ulong hash) { }

        public void Update(double dt)
        {
            if (Paused) return;
            _acc += dt * Speed * 1000.0;
            while (_acc >= Protocol.TurnMilliseconds)
            {
                _acc -= Protocol.TurnMilliseconds;
                var b = new TurnBundle { Turn = ++_turn };
                b.Commands.AddRange(_pending);
                _pending.Clear();
                _ready.Enqueue(b);
            }
        }

        public bool TryDequeueTurn(out TurnBundle turn)
        {
            if (_ready.Count > 0) { turn = _ready.Dequeue(); return true; }
            turn = null;
            return false;
        }
    }
}
