using System.Collections.Generic;

namespace WinterTD.Core
{
    /// <summary>
    /// 플레이어 한 명의 전장. 모든 클라이언트가 8개 보드를 전부 시뮬레이션하므로
    /// TFT처럼 "상대 화면 보기"는 카메라만 다른 보드로 옮기면 된다(추가 통신 없음).
    /// </summary>
    public sealed class Board
    {
        public readonly int Owner;
        public readonly BoardLayout Layout;
        public readonly Tower[] Grid = new Tower[BoardLayout.Width * BoardLayout.Height];
        public readonly List<Tower> Towers = new List<Tower>();
        public readonly List<Soldier> Soldiers = new List<Soldier>();
        public readonly List<PendingHit> Hits = new List<PendingHit>();
        public readonly Queue<SpawnOrder> SpawnQueue = new Queue<SpawnOrder>();
        private int _spawnTimer;
        private int _nextId = 1;

        public Board(int owner, BoardLayout layout) { Owner = owner; Layout = layout; }

        public Tower TowerAt(int x, int y) => BoardLayout.InBounds(x, y) ? Grid[y * BoardLayout.Width + x] : null;

        public bool IsIdle => SpawnQueue.Count == 0 && Soldiers.Count == 0 && Hits.Count == 0;

        public Tower PlaceTower(int x, int y, TowerType type)
        {
            var t = new Tower { Id = _nextId++, Type = type, X = x, Y = y };
            Grid[y * BoardLayout.Width + x] = t;
            Towers.Add(t);
            return t;
        }

        public void RemoveTower(Tower t)
        {
            Grid[t.Y * BoardLayout.Width + t.X] = null;
            Towers.Remove(t);
        }

        public void ClearUnits()
        {
            Soldiers.Clear();
            Hits.Clear();
            SpawnQueue.Clear();
        }

        public Soldier FindSoldier(int id)
        {
            for (int i = 0; i < Soldiers.Count; i++) if (Soldiers[i].Id == id) return Soldiers[i];
            return null;
        }

        public void Tick(Match m)
        {
            TickSpawns(m);
            TickMovement(m);
            TickTowers(m);
            TickHits(m);
            Soldiers.RemoveAll(s => !s.Alive);
        }

        private void TickSpawns(Match m)
        {
            if (SpawnQueue.Count == 0) return;
            if (_spawnTimer > 0) { _spawnTimer--; return; }
            var order = SpawnQueue.Dequeue();
            _spawnTimer = GameRules.SpawnIntervalTicks;
            var def = Database.Soldier(order.Type);
            int hp = def.Hp * order.HpPercent / 100;
            var s = new Soldier
            {
                Id = _nextId++, Type = order.Type, Sender = order.Sender,
                Hp = hp, MaxHp = hp, Armor = def.Armor,
                LeakDamage = def.LeakDamage * GameRules.LeakMultiplierPercent(m.Round) / 100,
                Bounty = def.Bounty,
                Speed = def.SpeedPerSecond / GameRules.TicksPerSecond,
                Distance = Fix.Zero, Pos = Layout.PositionAt(Fix.Zero),
            };
            Soldiers.Add(s);
            m.Emit(new MatchEvent { Type = MatchEventType.SoldierSpawned, Board = Owner, A = s.Id, B = (int)s.Type, Value = s.Sender, Pos = s.Pos });
        }

        private void TickMovement(Match m)
        {
            for (int i = 0; i < Soldiers.Count; i++)
            {
                var s = Soldiers[i];
                if (!s.Alive) continue;
                Fix step = s.Speed;
                if (s.SlowTicks > 0)
                {
                    step = step * Fix.FromRatio(100 - s.SlowPercent, 100);
                    s.SlowTicks--;
                }
                s.Distance += step;
                if (s.Distance >= Layout.PathLength)
                {
                    s.Alive = false;
                    s.Pos = Layout.PositionAt(Layout.PathLength);
                    m.OnLeak(this, s);
                    continue;
                }
                s.Pos = Layout.PositionAt(s.Distance);
            }
        }

        private void TickTowers(Match m)
        {
            for (int i = 0; i < Towers.Count; i++)
            {
                var t = Towers[i];
                var def = t.Def;
                if (def.Role != TowerRole.Defense) continue;
                if (t.Cooldown > 0) { t.Cooldown--; continue; }
                var target = FindTarget(t, def.Range[t.LevelIndex]);
                if (target == null) continue;
                t.Cooldown = def.CooldownTicks[t.LevelIndex];
                Hits.Add(new PendingHit
                {
                    TowerId = t.Id, From = t.Type, TargetId = target.Id, TargetPos = target.Pos,
                    TicksLeft = def.ProjectileTicks, Damage = def.Damage[t.LevelIndex],
                    Splash = def.SplashRadius[t.LevelIndex],
                    SlowPercent = def.SlowPercent[t.LevelIndex], SlowTicks = def.SlowTicks,
                });
                m.Emit(new MatchEvent { Type = MatchEventType.TowerFired, Board = Owner, A = t.Id, B = target.Id, Value = def.ProjectileTicks, Pos = target.Pos });
            }
        }

        /// <summary>사거리 안에서 가장 앞서 있는(코어에 가까운) 병사. 동률은 Id가 작은 쪽.</summary>
        private Soldier FindTarget(Tower t, Fix range)
        {
            Fix r2 = range * range;
            var c = FixVec2.FromInt(t.X, t.Y);
            Soldier best = null;
            for (int i = 0; i < Soldiers.Count; i++)
            {
                var s = Soldiers[i];
                if (!s.Alive || FixVec2.SqrDistance(c, s.Pos) > r2) continue;
                if (best == null || s.Distance > best.Distance || (s.Distance == best.Distance && s.Id < best.Id)) best = s;
            }
            return best;
        }

        private void TickHits(Match m)
        {
            for (int i = 0; i < Hits.Count; i++)
            {
                var h = Hits[i];
                h.TicksLeft--;
                if (h.TicksLeft > 0) { Hits[i] = h; continue; }

                var target = FindSoldier(h.TargetId);
                FixVec2 impact = target != null && target.Alive ? target.Pos : h.TargetPos;

                if (h.Splash > Fix.Zero)
                {
                    Fix r2 = h.Splash * h.Splash;
                    for (int k = 0; k < Soldiers.Count; k++)
                    {
                        var s = Soldiers[k];
                        if (s.Alive && FixVec2.SqrDistance(impact, s.Pos) <= r2) Damage(m, s, h);
                    }
                }
                else if (target != null && target.Alive)
                {
                    Damage(m, target, h);
                }
                h.TicksLeft = 0;
                Hits[i] = h;
            }
            Hits.RemoveAll(h => h.TicksLeft <= 0);
        }

        private void Damage(Match m, Soldier s, PendingHit h)
        {
            int dmg = h.Damage - s.Armor;
            if (dmg < 1) dmg = 1;
            s.Hp -= dmg;
            if (h.SlowPercent > 0 && h.SlowPercent >= s.SlowPercent)
            {
                s.SlowPercent = h.SlowPercent;
                s.SlowTicks = h.SlowTicks;
            }
            m.Emit(new MatchEvent { Type = MatchEventType.SoldierHit, Board = Owner, A = s.Id, B = (int)h.From, Value = dmg, Pos = s.Pos });
            if (s.Hp <= 0)
            {
                s.Alive = false;
                m.OnKill(this, s);
            }
        }

        public void HashInto(ref ulong h)
        {
            for (int i = 0; i < Towers.Count; i++)
            {
                var t = Towers[i];
                Match.Mix(ref h, t.Id); Match.Mix(ref h, (int)t.Type); Match.Mix(ref h, t.Level);
                Match.Mix(ref h, t.X * 64 + t.Y); Match.Mix(ref h, t.Cooldown);
            }
            for (int i = 0; i < Soldiers.Count; i++)
            {
                var s = Soldiers[i];
                Match.Mix(ref h, s.Id); Match.Mix(ref h, s.Hp); Match.Mix(ref h, s.Distance.Raw); Match.Mix(ref h, s.SlowTicks);
            }
            Match.Mix(ref h, Hits.Count);
            Match.Mix(ref h, SpawnQueue.Count);
            Match.Mix(ref h, _spawnTimer);
        }
    }
}
