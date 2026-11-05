using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using WinterTD.Core;
using WinterTD.Net;
using WinterTD.Server;

// Winter TD 헤드리스 테스트: dotnet run --project Tests/SimTests
public static class Tests
{
    static int _failures;

    static void Check(bool cond, string name)
    {
        Console.WriteLine((cond ? "  PASS  " : "  FAIL  ") + name);
        if (!cond) _failures++;
    }

    public static int Main()
    {
        FixedPointTests();
        LayoutTests();
        CommandTests();
        var r1 = RunBotMatch(12345, 8, out var h1);
        var r2 = RunBotMatch(12345, 8, out var h2);
        Check(h1.Count == h2.Count && h1.TrueForAll(x => h2[h1.IndexOf(x)] == x), "같은 시드 → 매 턴 해시 완전 일치 (결정론)");
        var r3 = RunBotMatch(999, 8, out var h3);
        Check(h3[h3.Count - 1] != h1[h1.Count - 1], "다른 시드 → 다른 결과");
        BalanceSweep();
        NetworkTest().GetAwaiter().GetResult();
        Console.WriteLine(_failures == 0 ? "\nALL TESTS PASSED" : $"\n{_failures} FAILURE(S)");
        return _failures == 0 ? 0 : 1;
    }

    static void FixedPointTests()
    {
        Console.WriteLine("[고정소수점]");
        Check(Fix.FromRatio(3, 2) * Fix.FromInt(2) == Fix.FromInt(3), "1.5 * 2 = 3");
        Check(Fix.Sqrt(Fix.FromInt(16)) == Fix.FromInt(4), "sqrt(16) = 4");
        Check(Math.Abs(Fix.Sqrt(Fix.FromInt(2)).ToFloat() - 1.41421f) < 0.001f, "sqrt(2) ≈ 1.414");
        Check(Fix.FromInt(7) / Fix.FromInt(2) == Fix.FromRatio(7, 2), "7 / 2 = 3.5");
    }

    static void LayoutTests()
    {
        Console.WriteLine("[맵]");
        var l = BoardLayout.Default;
        Check(l.PathLength == Fix.FromInt(20), $"경로 길이 20칸 (실제 {l.PathLength})");
        Check(l.PositionAt(Fix.Zero).Equals(FixVec2.FromInt(1, 10)), "시작점 = 관문(1,10)");
        Check(l.PositionAt(Fix.FromInt(20)).Equals(FixVec2.FromInt(3, 0)), "끝점 = 코어(3,0)");
        Check(l.PositionAt(Fix.FromInt(4)).Equals(FixVec2.FromInt(3, 8)), "거리4 = (3,8)");
        int buildable = 0; foreach (var _ in l.BuildableCells()) buildable++;
        Check(buildable == 77 - 21, $"건설 가능 칸 56개 (실제 {buildable})");
    }

    static Match NewMatch(ulong seed, int humans, int bots)
    {
        var cfg = new MatchConfig { Seed = seed };
        for (int i = 0; i < humans; i++) cfg.Players.Add(new PlayerSlot { Name = "P" + i });
        for (int i = 0; i < bots; i++) cfg.Players.Add(new PlayerSlot { Name = "Bot" + i, IsBot = true, Difficulty = (BotDifficulty)(i % 3) });
        return new Match(cfg);
    }

    static void CommandTests()
    {
        Console.WriteLine("[명령]");
        var m = NewMatch(1, 2, 0);
        var p = m.Players[0];
        Check(!m.Apply(Command.Build(0, 1, 9, TowerType.IcicleTower)), "길 위에는 건설 불가");
        Check(m.Apply(Command.Build(0, 0, 9, TowerType.IcicleTower)), "길 옆 건설 가능");
        Check(p.Gold == GameRules.StartGold - 10, "건설 비용 차감");
        Check(!m.Apply(Command.Build(0, 0, 9, TowerType.Barracks)), "같은 칸 중복 건설 불가");
        Check(m.Apply(Command.Upgrade(0, 0, 9)) && m.Players[0].Board.TowerAt(0, 9).Level == 2, "업그레이드 → Lv2");
        int before = p.Gold;
        Check(m.Apply(Command.Sell(0, 0, 9)) && p.Gold == before + (10 + 15) * 70 / 100, "판매 70% 환급");
        // 병영 → 상대 보드로 병사 파견
        m.Apply(Command.Build(0, 0, 0, TowerType.Barracks));
        m.Apply(Command.Ready(0)); m.Apply(Command.Ready(1));
        int guard = 0;
        while (m.Phase == MatchPhase.Prep && guard++ < 1000) m.Step();
        Check(m.Phase == MatchPhase.Battle, "모두 준비 → 1초 후 전투 시작");
        int queued = m.Players[1].Board.SpawnQueue.Count;
        Check(queued == GameRules.NeutralCount(1) + 2, $"상대 보드에 중립 {GameRules.NeutralCount(1)} + 내 보병 2 (실제 {queued})");
    }

    static Match RunBotMatch(ulong seed, int players, out List<ulong> hashes)
    {
        var m = NewMatch(seed, 0, players);
        m.RecordEvents = false;
        var src = new LocalTurnSource();
        var runner = new LockstepRunner(m, 0, src);
        hashes = new List<ulong>();
        var sw = Stopwatch.StartNew();
        int turns = 0;
        while (m.Phase != MatchPhase.GameOver && turns < 200000)
        {
            src.Update(Protocol.TurnMilliseconds / 1000.0);
            runner.Update(0);
            turns++;
            if (turns % 10 == 0) hashes.Add(m.StateHash());
        }
        hashes.Add(m.StateHash());
        if (seed == 12345 && hashes.Count > 0 && _printed++ == 0)
        {
            Console.WriteLine("[봇 8인전]");
            Console.WriteLine($"  라운드 {m.Round}, 게임시간 {m.Tick / GameRules.TicksPerSecond / 60}분 {m.Tick / GameRules.TicksPerSecond % 60}초, 연산 {sw.ElapsedMilliseconds}ms");
            foreach (var p in m.Players)
                Console.WriteLine($"  #{p.Placement} {p.Name,-6} {p.Bot.Personality,-10} {p.Difficulty,-6} 타워 {p.Board.Towers.Count,2} 처치 {p.Kills,4} 누수 {p.Leaks,3}");
            Check(m.Phase == MatchPhase.GameOver && m.Winner >= 0, "게임이 끝나고 우승자가 정해짐");
            Check(m.Round >= 8 && m.Round <= 40, $"적정 게임 길이 8~40라운드 (실제 {m.Round})");
        }
        return m;
    }
    static int _printed;

    static void BalanceSweep()
    {
        Console.WriteLine("[밸런스 스윕: 시드 30개]");
        var rounds = new List<int>();
        var winsByDiff = new int[3];
        var winsByPers = new int[4];
        for (ulong s = 1; s <= 30; s++)
        {
            var m = RunBotMatch(s * 7919, 8, out _);
            rounds.Add(m.Round);
            var w = m.Players[m.Winner];
            winsByDiff[(int)w.Difficulty]++;
            winsByPers[(int)w.Bot.Personality]++;
        }
        rounds.Sort();
        Console.WriteLine($"  라운드 min {rounds[0]} / 중앙값 {rounds[rounds.Count / 2]} / max {rounds[rounds.Count - 1]}");
        Console.WriteLine($"  난이도별 우승  Easy {winsByDiff[0]}  Normal {winsByDiff[1]}  Hard {winsByDiff[2]}");
        Console.WriteLine($"  성향별 우승    Balanced {winsByPers[0]}  Aggressive {winsByPers[1]}  Greedy {winsByPers[2]}  Turtle {winsByPers[3]}");
        Check(winsByDiff[2] >= winsByDiff[0], "Hard 봇이 Easy 봇 이상으로 우승");
    }

    static async Task NetworkTest()
    {
        Console.WriteLine("[멀티: 릴레이 서버 + 클라이언트 2명 + 봇 2]");
        RelayServer.LobbyTimeoutSeconds = 2;
        var server = new RelayServer(0);
        var cts = new CancellationTokenSource();
        server.Start();
        _ = server.RunAsync(cts.Token);
        int port = server.Port;

        var a = new TcpTurnSource();
        var b = new TcpTurnSource();
        a.Connect("127.0.0.1", port, new HelloMsg { Name = "Alice", RoomSize = 4, RoomCode = "TEST" });
        b.Connect("127.0.0.1", port, new HelloMsg { Name = "Bob", RoomSize = 4, RoomCode = "TEST" });

        var deadline = DateTime.UtcNow.AddSeconds(10);
        while ((a.Start == null || b.Start == null) && DateTime.UtcNow < deadline) await Task.Delay(50);
        Check(a.Start != null && b.Start != null, "로비 타임아웃 후 매치 시작 (빈자리 봇)");
        if (a.Start == null || b.Start == null) return;
        Check(a.Start.Players.Count == 4 && a.Start.Seed == b.Start.Seed, "같은 시드, 4인(사람2+봇2)");

        var ra = new LockstepRunner(new Match(a.Start.ToConfig()), a.Start.YourIndex, a);
        var rb = new LockstepRunner(new Match(b.Start.ToConfig()), b.Start.YourIndex, b);
        ra.Submit(Command.Build(0, 0, 9, TowerType.IcicleTower));
        ra.Submit(Command.Build(0, 0, 0, TowerType.Barracks));
        rb.Submit(Command.Build(0, 2, 9, TowerType.SnowMortar)); // Player 값은 서버가 Bob의 인덱스로 덮어쓴다
        var spoof = Command.Build(0, 6, 6, TowerType.IcicleTower);
        b.Submit(spoof); // Bob이 Alice 보드에 지으려는 위조 명령

        var until = DateTime.UtcNow.AddSeconds(4);
        while (DateTime.UtcNow < until) { ra.Update(0); rb.Update(0); await Task.Delay(10); }
        ra.Update(0); rb.Update(0);
        int t = Math.Min(ra.TurnsProcessed, rb.TurnsProcessed);
        Check(t >= 30, $"턴 수신 중 (A {ra.TurnsProcessed}, B {rb.TurnsProcessed})");
        while (ra.TurnsProcessed > rb.TurnsProcessed) { await Task.Delay(20); rb.Update(0); }
        while (rb.TurnsProcessed > ra.TurnsProcessed) { await Task.Delay(20); ra.Update(0); }
        Check(ra.Match.StateHash() == rb.Match.StateHash(), $"두 클라이언트 상태 해시 일치 (turn {ra.TurnsProcessed})");
        Check(ra.Match.Players[ra.LocalPlayer].Board.TowerAt(0, 9)?.Type == TowerType.IcicleTower, "Alice 타워 반영");
        Check(ra.Match.Players[rb.LocalPlayer].Board.TowerAt(2, 9)?.Type == TowerType.SnowMortar, "Bob 타워가 Alice 화면에도 보임 (상대 화면 보기)");
        Check(ra.Match.Players[ra.LocalPlayer].Board.TowerAt(6, 6) == null, "위조 명령 차단");
        Check(a.DesyncTurn < 0 && b.DesyncTurn < 0, "서버 검증 해시와 디싱크 없음");

        b.Dispose();
        until = DateTime.UtcNow.AddSeconds(1.5);
        while (DateTime.UtcNow < until) { ra.Update(0); await Task.Delay(10); }
        Check(!ra.Match.Players[rb.LocalPlayer].Alive, "접속 끊긴 플레이어는 항복 처리");
        a.Dispose();
        cts.Cancel();
    }
}
