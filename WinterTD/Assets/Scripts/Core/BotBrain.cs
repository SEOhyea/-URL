using System.Collections.Generic;

namespace WinterTD.Core
{
    public enum BotPersonality : byte { Balanced, Aggressive, Greedy, Turtle }

    /// <summary>
    /// 싱글 모드 상대 + 멀티 빈자리 채우기용 AI.
    /// 시뮬레이션 안에서 자체 RNG로 돌아가므로 결정론적이다.
    /// </summary>
    public sealed class BotBrain
    {
        public readonly int Player;
        public readonly BotDifficulty Difficulty;
        public readonly BotPersonality Personality;
        private readonly DeterministicRandom _rng;
        private readonly int _thinkInterval;
        private readonly int _thinkOffset;

        private static BoardLayout _spotsLayout;
        private static List<(int x, int y, int cover)> _defenseSpots;
        private static List<(int x, int y)> _backSpots;

        public BotBrain(int player, BotDifficulty difficulty, ulong seed)
        {
            Player = player;
            Difficulty = difficulty;
            _rng = new DeterministicRandom(seed);
            Personality = (BotPersonality)_rng.Range(4);
            _thinkInterval = difficulty == BotDifficulty.Easy ? 50 : difficulty == BotDifficulty.Normal ? 30 : 16;
            _thinkOffset = _rng.Range(_thinkInterval);
        }

        private static void EnsureSpots(BoardLayout layout)
        {
            if (_spotsLayout == layout) return;
            _spotsLayout = layout;
            _defenseSpots = new List<(int, int, int)>();
            _backSpots = new List<(int, int)>();
            foreach (var (x, y) in layout.BuildableCells())
            {
                int cover = layout.PathCoverage(x, y, Fix.FromRatio(5, 2));
                _defenseSpots.Add((x, y, cover));
            }
            // 경로를 많이 덮는 칸 = 방어탑 자리, 적게 덮는 칸 = 생산/경제 건물 자리
            _defenseSpots.Sort((a, b) => b.cover != a.cover ? b.cover - a.cover : (a.y * 16 + a.x) - (b.y * 16 + b.x));
            for (int i = _defenseSpots.Count - 1; i >= 0; i--) _backSpots.Add((_defenseSpots[i].x, _defenseSpots[i].y));
        }

        public void Think(Match m, PlayerState p)
        {
            if ((m.Tick + _thinkOffset) % _thinkInterval != 0) return;
            if (m.Phase == MatchPhase.GameOver) return;
            EnsureSpots(m.Layout);

            if (m.Phase == MatchPhase.Prep && !p.Ready && m.PhaseTicksLeft < GameRules.PrepTicks / 2)
                m.Apply(Command.Ready(p.Index));

            // 한 번 생각할 때 최대 2개 행동
            for (int i = 0; i < 2; i++)
                if (!Act(m, p)) break;
        }

        private bool Act(Match m, PlayerState p)
        {
            int defensePower = 0, spawners = 0, mines = 0;
            foreach (var t in p.Board.Towers)
            {
                if (t.Def.Role == TowerRole.Defense) defensePower += t.Def.Damage[t.LevelIndex] * 20 / t.Def.CooldownTicks[t.LevelIndex] * (t.Def.SplashRadius[t.LevelIndex] > Fix.Zero ? 2 : 1);
                else if (t.Def.Role == TowerRole.Spawner) spawners++;
                else mines++;
            }

            // 요구 방어력: 라운드가 오를수록 증가. 쉬움 봇은 위험을 과소평가한다.
            int need = 12 + m.Round * 9;
            if (Personality == BotPersonality.Turtle) need = need * 13 / 10;
            if (Personality == BotPersonality.Aggressive) need = need * 8 / 10;
            if (Difficulty == BotDifficulty.Easy) need = need * 7 / 10;
            if (Difficulty == BotDifficulty.Hard) need = need * 9 / 10;

            int reserve = Personality == BotPersonality.Greedy && m.Round > 2 ? 30 : 0;

            if (defensePower < need) return BuildDefense(m, p);

            int spendable = p.Gold - reserve;
            if (spendable <= 0) return false;

            int roll = _rng.Range(100);
            int mineChance = (Personality == BotPersonality.Greedy ? 35 : 15) - m.Round * 2;
            int spawnChance = Personality == BotPersonality.Aggressive ? 60 : Personality == BotPersonality.Turtle ? 20 : 40;

            if (roll < mineChance && mines < 4) return TryBuildOrUpgrade(m, p, TowerType.CrystalMine, spendable, back: true);
            if (roll < mineChance + spawnChance)
            {
                var type = PickSpawner(m);
                return TryBuildOrUpgrade(m, p, type, spendable, back: true);
            }
            return BuildDefense(m, p);
        }

        private TowerType PickSpawner(Match m)
        {
            int r = _rng.Range(100);
            if (m.Round < 4) return r < 60 ? TowerType.Barracks : TowerType.SledLodge;
            if (r < 40) return TowerType.Barracks;
            if (r < 65) return TowerType.SledLodge;
            return TowerType.GolemForge;
        }

        private bool BuildDefense(Match m, PlayerState p)
        {
            // 기존 방어탑 업그레이드가 가능하면 우선 고려
            Tower bestUp = null;
            foreach (var t in p.Board.Towers)
            {
                if (t.Def.Role != TowerRole.Defense) continue;
                int c = m.UpgradeCost(t);
                if (c > 0 && c <= p.Gold && (bestUp == null || t.Level < bestUp.Level)) bestUp = t;
            }
            int towersOfDefense = 0;
            foreach (var t in p.Board.Towers) if (t.Def.Role == TowerRole.Defense) towersOfDefense++;
            if (bestUp != null && (towersOfDefense >= 5 || _rng.Chance(35)))
                return m.Apply(Command.Upgrade(p.Index, bestUp.X, bestUp.Y));

            int r = _rng.Range(100);
            var type = r < 50 ? TowerType.IcicleTower : r < 80 ? TowerType.SnowMortar : TowerType.FrostSpire;
            if (p.Gold < Database.Tower(type).Cost[0]) type = TowerType.IcicleTower;
            return TryBuildOrUpgrade(m, p, type, p.Gold, back: false);
        }

        private bool TryBuildOrUpgrade(Match m, PlayerState p, TowerType type, int budget, bool back)
        {
            var def = Database.Tower(type);
            // 같은 종류 업그레이드 가능하면 30% 확률로 업그레이드
            if (_rng.Chance(30))
            {
                foreach (var t in p.Board.Towers)
                {
                    int c = m.UpgradeCost(t);
                    if (t.Type == type && c > 0 && c <= budget) return m.Apply(Command.Upgrade(p.Index, t.X, t.Y));
                }
            }
            if (def.Cost[0] > budget) return false;

            if (Difficulty == BotDifficulty.Easy && _rng.Chance(40))
            {
                // 쉬움: 아무 데나 짓는다
                int idx = _rng.Range(_backSpots.Count);
                for (int k = 0; k < _backSpots.Count; k++)
                {
                    var (x, y) = _backSpots[(idx + k) % _backSpots.Count];
                    if (m.CanBuild(p, x, y, type)) return m.Apply(Command.Build(p.Index, x, y, type));
                }
                return false;
            }

            if (back)
            {
                foreach (var (x, y) in _backSpots)
                    if (m.CanBuild(p, x, y, type)) return m.Apply(Command.Build(p.Index, x, y, type));
            }
            else
            {
                foreach (var s in _defenseSpots)
                    if (m.CanBuild(p, s.x, s.y, type)) return m.Apply(Command.Build(p.Index, s.x, s.y, type));
            }
            return false;
        }
    }
}
