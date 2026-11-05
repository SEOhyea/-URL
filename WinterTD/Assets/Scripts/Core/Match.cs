using System;
using System.Collections.Generic;

namespace WinterTD.Core
{
    public enum MatchPhase : byte { Prep, Battle, RoundEnd, GameOver }

    public sealed class PlayerSlot
    {
        public string Name;
        public bool IsBot;
        public BotDifficulty Difficulty = BotDifficulty.Normal;
    }

    public sealed class MatchConfig
    {
        public ulong Seed;
        public List<PlayerSlot> Players = new List<PlayerSlot>();
    }

    /// <summary>
    /// 한 판 전체의 결정론적 시뮬레이션. Unity 의존성 없음.
    /// 같은 Seed + 같은 (틱, 명령) 순서 → 모든 기기에서 동일한 결과.
    /// </summary>
    public sealed class Match
    {
        public readonly PlayerState[] Players;
        public readonly BoardLayout Layout;
        public readonly DeterministicRandom Rng;

        public int Tick { get; private set; }
        public int Round { get; private set; } = 1;
        public MatchPhase Phase { get; private set; } = MatchPhase.Prep;
        public int PhaseTicksLeft { get; private set; } = GameRules.PrepTicks;
        public int Winner { get; private set; } = -1;

        public bool RecordEvents = true;
        private readonly List<MatchEvent> _events = new List<MatchEvent>();
        private readonly List<int> _pendingEliminations = new List<int>();
        private int _battleTicks;

        public Match(MatchConfig config, BoardLayout layout = null)
        {
            if (config.Players.Count < 1 || config.Players.Count > GameRules.MaxPlayers)
                throw new ArgumentException("players must be 1..8");
            Layout = layout ?? BoardLayout.Default;
            Rng = new DeterministicRandom(config.Seed);
            Players = new PlayerState[config.Players.Count];
            for (int i = 0; i < Players.Length; i++)
            {
                var slot = config.Players[i];
                Players[i] = new PlayerState
                {
                    Index = i, Name = slot.Name, IsBot = slot.IsBot, Difficulty = slot.Difficulty,
                    Board = new Board(i, Layout),
                };
                if (slot.IsBot) Players[i].Bot = new BotBrain(i, slot.Difficulty, Rng.NextULong());
            }
        }

        public int AliveCount
        {
            get { int n = 0; foreach (var p in Players) if (p.Alive) n++; return n; }
        }

        // ───────────────────────── 이벤트 ─────────────────────────
        public void Emit(MatchEvent e) { if (RecordEvents) _events.Add(e); }

        /// <summary>뷰가 매 프레임 호출. 쌓인 이벤트를 넘기고 비운다.</summary>
        public void DrainEvents(List<MatchEvent> into)
        {
            into.AddRange(_events);
            _events.Clear();
        }

        // ───────────────────────── 명령 ─────────────────────────
        public bool Apply(Command c)
        {
            if (Phase == MatchPhase.GameOver || c.Player >= Players.Length) return false;
            var p = Players[c.Player];
            if (!p.Alive) return false;
            bool ok = c.Type switch
            {
                CommandType.Build => TryBuild(p, c.X, c.Y, c.Tower),
                CommandType.Upgrade => TryUpgrade(p, c.X, c.Y),
                CommandType.Sell => TrySell(p, c.X, c.Y),
                CommandType.Ready => SetReady(p),
                CommandType.Surrender => Surrender(p),
                _ => false,
            };
            if (!ok) Emit(new MatchEvent { Type = MatchEventType.CommandRejected, Board = p.Index, A = (int)c.Type });
            return ok;
        }

        public bool CanBuild(PlayerState p, int x, int y, TowerType t)
        {
            if (t == TowerType.None || (int)t >= Database.Towers.Length) return false;
            return p.Alive && Layout.IsBuildable(x, y) && p.Board.TowerAt(x, y) == null && p.Gold >= Database.Tower(t).Cost[0];
        }

        public int UpgradeCost(Tower t) => t.Level >= TowerDef.MaxLevel ? -1 : t.Def.Cost[t.Level];
        public int SellValue(Tower t) => t.Def.TotalSpent(t.Level) * GameRules.SellRefundPercent / 100;

        private bool TryBuild(PlayerState p, int x, int y, TowerType t)
        {
            if (!CanBuild(p, x, y, t)) return false;
            p.Gold -= Database.Tower(t).Cost[0];
            var tower = p.Board.PlaceTower(x, y, t);
            Emit(new MatchEvent { Type = MatchEventType.TowerBuilt, Board = p.Index, A = tower.Id, B = (int)t, Value = 1, Pos = FixVec2.FromInt(x, y) });
            return true;
        }

        private bool TryUpgrade(PlayerState p, int x, int y)
        {
            var t = p.Board.TowerAt(x, y);
            if (t == null) return false;
            int cost = UpgradeCost(t);
            if (cost < 0 || p.Gold < cost) return false;
            p.Gold -= cost;
            t.Level++;
            Emit(new MatchEvent { Type = MatchEventType.TowerUpgraded, Board = p.Index, A = t.Id, B = (int)t.Type, Value = t.Level, Pos = FixVec2.FromInt(x, y) });
            return true;
        }

        private bool TrySell(PlayerState p, int x, int y)
        {
            var t = p.Board.TowerAt(x, y);
            if (t == null) return false;
            int refund = SellValue(t);
            p.Gold += refund;
            p.Board.RemoveTower(t);
            Emit(new MatchEvent { Type = MatchEventType.TowerSold, Board = p.Index, A = t.Id, B = (int)t.Type, Value = refund, Pos = FixVec2.FromInt(x, y) });
            return true;
        }

        private bool SetReady(PlayerState p)
        {
            if (Phase != MatchPhase.Prep) return false;
            p.Ready = true;
            return true;
        }

        private bool Surrender(PlayerState p)
        {
            p.Hp = 0;
            if (!_pendingEliminations.Contains(p.Index)) _pendingEliminations.Add(p.Index);
            return true;
        }

        // ───────────────────────── 틱 ─────────────────────────
        public void Step()
        {
            if (Phase == MatchPhase.GameOver) return;
            Tick++;

            // 봇은 시뮬레이션 내부에서 결정론적으로 명령을 낸다 → 멀티에 봇을 섞어도 동기화 유지
            for (int i = 0; i < Players.Length; i++)
            {
                var p = Players[i];
                if (p.Alive && p.Bot != null) p.Bot.Think(this, p);
            }

            switch (Phase)
            {
                case MatchPhase.Prep:
                    PhaseTicksLeft--;
                    if (AllHumansReady() && PhaseTicksLeft > GameRules.TicksPerSecond) PhaseTicksLeft = GameRules.TicksPerSecond;
                    if (PhaseTicksLeft <= 0) StartBattle();
                    break;

                case MatchPhase.Battle:
                    _battleTicks++;
                    PhaseTicksLeft--;
                    for (int i = 0; i < Players.Length; i++)
                        if (Players[i].Alive) Players[i].Board.Tick(this);
                    if (PhaseTicksLeft <= 0) ForceLeakRemaining();
                    if (AllBoardsIdle() || PhaseTicksLeft <= 0) EndBattle();
                    break;

                case MatchPhase.RoundEnd:
                    PhaseTicksLeft--;
                    if (PhaseTicksLeft <= 0) StartPrep();
                    break;
            }

            ProcessEliminations();
        }

        private bool AllHumansReady()
        {
            bool anyHuman = false;
            foreach (var p in Players)
            {
                if (!p.Alive || p.IsBot) continue;
                anyHuman = true;
                if (!p.Ready) return false;
            }
            return anyHuman;
        }

        private bool AllBoardsIdle()
        {
            foreach (var p in Players) if (p.Alive && !p.Board.IsIdle) return false;
            return true;
        }

        private void SetPhase(MatchPhase ph, int ticks)
        {
            Phase = ph;
            PhaseTicksLeft = ticks;
            Emit(new MatchEvent { Type = MatchEventType.PhaseChanged, Board = -1, A = (int)ph, B = Round, Value = ticks });
        }

        /// <summary>TFT처럼 매 라운드 상대가 바뀐다. 생존자를 섞어 원형으로 연결 → 홀수 인원도 OK.</summary>
        private void AssignPairings()
        {
            var alive = new List<int>();
            foreach (var p in Players) { p.SendingTo = -1; p.ReceivingFrom = -1; if (p.Alive) alive.Add(p.Index); }
            for (int i = alive.Count - 1; i > 0; i--)
            {
                int j = Rng.Range(i + 1);
                (alive[i], alive[j]) = (alive[j], alive[i]);
            }
            if (alive.Count < 2) return;
            for (int k = 0; k < alive.Count; k++)
            {
                int from = alive[k], to = alive[(k + 1) % alive.Count];
                Players[from].SendingTo = to;
                Players[to].ReceivingFrom = from;
            }
        }

        private void StartBattle()
        {
            AssignPairings();
            _battleTicks = 0;
            foreach (var defender in Players)
            {
                if (!defender.Alive) continue;
                var neutrals = new List<SpawnOrder>();
                int count = GameRules.NeutralCount(Round);
                int hpPct = GameRules.NeutralHpPercent(Round);
                for (int i = 0; i < count; i++) neutrals.Add(new SpawnOrder { Type = SoldierType.Wraith, Sender = -1, HpPercent = hpPct });
                if (GameRules.IsBossRound(Round)) neutrals.Add(new SpawnOrder { Type = SoldierType.Yeti, Sender = -1, HpPercent = hpPct });

                var sent = new List<SpawnOrder>();
                if (defender.ReceivingFrom >= 0)
                {
                    var attacker = Players[defender.ReceivingFrom];
                    foreach (var t in attacker.Board.Towers)
                    {
                        if (t.Def.Role != TowerRole.Spawner) continue;
                        int n = t.Def.SpawnCount[t.LevelIndex];
                        for (int i = 0; i < n; i++)
                            sent.Add(new SpawnOrder { Type = t.Def.Spawns, Sender = attacker.Index, HpPercent = GameRules.SentHpPercent(Round, t.Level) });
                    }
                }
                // 중립과 파견병을 번갈아 배치
                int a = 0, b = 0;
                while (a < neutrals.Count || b < sent.Count)
                {
                    if (a < neutrals.Count) defender.Board.SpawnQueue.Enqueue(neutrals[a++]);
                    if (b < sent.Count) defender.Board.SpawnQueue.Enqueue(sent[b++]);
                }
            }
            SetPhase(MatchPhase.Battle, GameRules.BattleMaxTicks);
        }

        private void ForceLeakRemaining()
        {
            foreach (var p in Players)
            {
                if (!p.Alive) continue;
                var b = p.Board;
                foreach (var s in b.Soldiers) if (s.Alive) { s.Alive = false; OnLeak(b, s); }
                while (b.SpawnQueue.Count > 0)
                {
                    var o = b.SpawnQueue.Dequeue();
                    var d = Database.Soldier(o.Type);
                    var ghost = new Soldier { Type = o.Type, Sender = o.Sender, LeakDamage = d.LeakDamage * GameRules.LeakMultiplierPercent(Round) / 100 };
                    OnLeak(b, ghost);
                }
                b.Soldiers.Clear();
                b.Hits.Clear();
            }
        }

        private void EndBattle()
        {
            foreach (var p in Players)
            {
                if (!p.Alive) continue;
                int interest = Math.Min(p.Gold / GameRules.InterestPer, GameRules.InterestMax);
                int mines = 0;
                foreach (var t in p.Board.Towers) mines += t.Def.Income[t.LevelIndex];
                int income = GameRules.BaseIncome + interest + mines;
                p.Gold += income;
                Emit(new MatchEvent { Type = MatchEventType.IncomeGained, Board = p.Index, A = GameRules.BaseIncome, B = interest, Value = income });
            }
            SetPhase(MatchPhase.RoundEnd, GameRules.RoundEndTicks);
        }

        private void StartPrep()
        {
            Round++;
            foreach (var p in Players) p.Ready = false;
            Emit(new MatchEvent { Type = MatchEventType.RoundStarted, Board = -1, A = Round });
            SetPhase(MatchPhase.Prep, GameRules.PrepTicks);
        }

        // ───────────────────────── 보드 콜백 ─────────────────────────
        internal void OnLeak(Board board, Soldier s)
        {
            var defender = Players[board.Owner];
            defender.Hp -= s.LeakDamage;
            defender.Leaks++;
            if (s.Sender >= 0 && Players[s.Sender].Alive) Players[s.Sender].Gold += GameRules.LeakGoldToSender;
            Emit(new MatchEvent { Type = MatchEventType.SoldierLeaked, Board = board.Owner, A = s.Id, B = (int)s.Type, Value = s.Sender });
            Emit(new MatchEvent { Type = MatchEventType.CoreDamaged, Board = board.Owner, A = s.LeakDamage, Value = defender.Hp });
            if (defender.Hp <= 0 && !_pendingEliminations.Contains(defender.Index)) _pendingEliminations.Add(defender.Index);
        }

        internal void OnKill(Board board, Soldier s)
        {
            var defender = Players[board.Owner];
            defender.Gold += s.Bounty;
            defender.Kills++;
            Emit(new MatchEvent { Type = MatchEventType.SoldierKilled, Board = board.Owner, A = s.Id, B = (int)s.Type, Value = s.Bounty, Pos = s.Pos });
        }

        private void ProcessEliminations()
        {
            if (_pendingEliminations.Count == 0) return;
            int aliveBefore = AliveCount;
            _pendingEliminations.RemoveAll(i => !Players[i].Alive);
            // 같은 틱에 여럿 탈락하면 남은 체력이 높은 쪽이 더 좋은 순위 (동률은 인덱스 순)
            _pendingEliminations.Sort((a, b) => Players[a].Hp != Players[b].Hp ? Players[b].Hp - Players[a].Hp : a - b);
            int best = aliveBefore - _pendingEliminations.Count + 1;
            for (int k = 0; k < _pendingEliminations.Count; k++)
            {
                var p = Players[_pendingEliminations[k]];
                p.Alive = false;
                p.Placement = best + k;
                p.Board.ClearUnits();
                Emit(new MatchEvent { Type = MatchEventType.PlayerEliminated, Board = p.Index, Value = p.Placement });
                if (p.Placement == 1) Winner = p.Index;
                p.Hp = Math.Max(0, p.Hp);
            }
            _pendingEliminations.Clear();

            int alive = AliveCount;
            if (alive <= 1 && Players.Length > 1 || alive == 0)
            {
                foreach (var p in Players) if (p.Alive) { p.Placement = 1; Winner = p.Index; }
                Phase = MatchPhase.GameOver;
                Emit(new MatchEvent { Type = MatchEventType.GameOver, Board = -1, A = Winner });
            }
        }

        // ───────────────────────── 동기화 검증 ─────────────────────────
        public ulong StateHash()
        {
            ulong h = 1469598103934665603UL;
            Mix(ref h, Tick); Mix(ref h, Round); Mix(ref h, (int)Phase); Mix(ref h, PhaseTicksLeft);
            Mix(ref h, (long)Rng.State);
            foreach (var p in Players)
            {
                Mix(ref h, p.Hp); Mix(ref h, p.Gold); Mix(ref h, p.Alive ? 1 : 0);
                p.Board.HashInto(ref h);
            }
            return h;
        }

        internal static void Mix(ref ulong h, long v)
        {
            unchecked
            {
                for (int i = 0; i < 8; i++) { h ^= (byte)(v >> (i * 8)); h *= 1099511628211UL; }
            }
        }
    }
}
