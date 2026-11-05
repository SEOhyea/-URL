using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using WinterTD.Core;
using WinterTD.Net;

namespace WinterTD.Server
{
    public sealed class RelayServer
    {
        public static int LobbyTimeoutSeconds = 20;
        private readonly TcpListener _listener;
        private readonly object _lock = new object();
        private readonly Dictionary<string, Room> _waiting = new Dictionary<string, Room>();
        private int _nextRoomId = 1;

        public RelayServer(int port) { _listener = new TcpListener(IPAddress.Any, port); }
        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public void Start() => _listener.Start();

        public async Task RunAsync(CancellationToken ct)
        {
            _listener.Start();
            while (!ct.IsCancellationRequested)
            {
                var tcp = await _listener.AcceptTcpClientAsync(ct);
                tcp.NoDelay = true;
                _ = Task.Run(() => HandleClient(tcp, ct));
            }
        }

        private async Task HandleClient(TcpClient tcp, CancellationToken ct)
        {
            var conn = new Connection(tcp);
            try
            {
                var first = await conn.ReadFrameAsync(ct);
                using (var r = new BinaryReader(new MemoryStream(first)))
                {
                    if ((MsgType)r.ReadByte() != MsgType.Hello) throw new IOException("expected hello");
                    var hello = Codec.ReadHello(r);
                    if (hello.Version != Protocol.Version) { conn.Send(Codec.Error("version mismatch")); return; }
                    conn.Name = string.IsNullOrWhiteSpace(hello.Name) ? "Player" : hello.Name.Substring(0, Math.Min(16, hello.Name.Length));
                    Join(conn, hello);
                }
                while (!ct.IsCancellationRequested)
                {
                    var frame = await conn.ReadFrameAsync(ct);
                    using var r = new BinaryReader(new MemoryStream(frame));
                    var type = (MsgType)r.ReadByte();
                    if (type == MsgType.SendCommand) conn.Room?.EnqueueCommand(conn, Command.Read(r));
                    else if (type == MsgType.ReportHash) conn.Room?.OnHash(conn, r.ReadInt32(), r.ReadUInt64());
                    else if (type == MsgType.Leave) break;
                }
            }
            catch (Exception) { /* 연결 끊김 */ }
            finally
            {
                conn.Room?.OnDisconnect(conn);
                conn.Close();
            }
        }

        private void Join(Connection conn, HelloMsg hello)
        {
            int size = Math.Clamp((int)hello.RoomSize, 2, GameRules.MaxPlayers);
            string key = string.IsNullOrEmpty(hello.RoomCode) ? $"quick:{size}" : $"code:{hello.RoomCode}";
            Room room;
            lock (_lock)
            {
                if (!_waiting.TryGetValue(key, out room) || room.Started)
                {
                    room = new Room(_nextRoomId++, size, this, key);
                    _waiting[key] = room;
                    room.StartLobbyTimer();
                }
                room.AddPlayer(conn);
                if (room.Humans.Count >= room.Size) { _waiting.Remove(key); room.Begin(); }
            }
        }

        internal void OnLobbyTimeout(Room room)
        {
            lock (_lock)
            {
                if (room.Started) return;
                if (_waiting.TryGetValue(room.Key, out var r) && r == room) _waiting.Remove(room.Key);
                if (room.Humans.Count > 0) room.Begin();
            }
        }
    }

    internal sealed class Connection
    {
        private readonly TcpClient _tcp;
        private readonly NetworkStream _stream;
        private readonly object _sendLock = new object();
        public string Name;
        public int Index = -1;
        public Room Room;
        public bool Connected = true;

        public Connection(TcpClient tcp) { _tcp = tcp; _stream = tcp.GetStream(); }

        public async Task<byte[]> ReadFrameAsync(CancellationToken ct)
        {
            var header = await ReadExact(4, ct);
            int len = BitConverter.ToInt32(header, 0);
            if (len <= 0 || len > 4096) throw new IOException("bad frame");
            return await ReadExact(len, ct);
        }

        private async Task<byte[]> ReadExact(int len, CancellationToken ct)
        {
            var buf = new byte[len];
            int read = 0;
            while (read < len)
            {
                int n = await _stream.ReadAsync(buf.AsMemory(read, len - read), ct);
                if (n <= 0) throw new IOException("closed");
                read += n;
            }
            return buf;
        }

        public void Send(byte[] frame)
        {
            if (!Connected) return;
            try { lock (_sendLock) _stream.Write(frame, 0, frame.Length); }
            catch { Connected = false; }
        }

        public void Close() { Connected = false; try { _tcp.Close(); } catch { } }
    }

    internal sealed class Room
    {
        public readonly int Id;
        public readonly int Size;
        public readonly string Key;
        private readonly RelayServer _server;
        public readonly List<Connection> Humans = new List<Connection>();
        public bool Started;
        private readonly ConcurrentQueue<Command> _queue = new ConcurrentQueue<Command>();
        private readonly Dictionary<int, ulong> _expectedHash = new Dictionary<int, ulong>();
        private Match _authority;
        private int _turn;
        private DateTime _lobbyDeadline;

        public Room(int id, int size, RelayServer server, string key) { Id = id; Size = size; _server = server; Key = key; }

        public void AddPlayer(Connection c)
        {
            c.Room = this;
            Humans.Add(c);
            BroadcastLobby();
        }

        private void BroadcastLobby()
        {
            int left = Math.Max(0, (int)(_lobbyDeadline - DateTime.UtcNow).TotalSeconds);
            var f = Codec.Lobby(Humans.Count, Size, left);
            foreach (var h in Humans) h.Send(f);
        }

        public void StartLobbyTimer()
        {
            _lobbyDeadline = DateTime.UtcNow.AddSeconds(RelayServer.LobbyTimeoutSeconds);
            _ = Task.Run(async () =>
            {
                while (!Started && DateTime.UtcNow < _lobbyDeadline)
                {
                    await Task.Delay(1000);
                    lock (this) if (!Started) BroadcastLobby();
                }
                _server.OnLobbyTimeout(this);
            });
        }

        public void Begin()
        {
            lock (this)
            {
                if (Started) return;
                Started = true;
                Humans.RemoveAll(h => !h.Connected);
                var seed = (ulong)Random.Shared.NextInt64();
                var slots = new List<PlayerSlot>();
                for (int i = 0; i < Humans.Count; i++) { Humans[i].Index = i; slots.Add(new PlayerSlot { Name = Humans[i].Name }); }
                int bots = Math.Max(0, Size - Humans.Count);
                if (Humans.Count + bots < 2) bots = 1;
                for (int i = 0; i < bots; i++) slots.Add(new PlayerSlot { Name = $"Bot {i + 1}", IsBot = true, Difficulty = BotDifficulty.Normal });

                var cfg = new MatchConfig { Seed = seed, Players = slots };
                _authority = new Match(cfg) { RecordEvents = false };
                foreach (var h in Humans)
                {
                    var msg = new MatchStartMsg { YourIndex = h.Index, Seed = seed, Players = slots };
                    h.Send(Codec.MatchStart(msg));
                }
                Console.WriteLine($"[room {Id}] start: {Humans.Count} humans + {bots} bots, seed {seed}");
            }
            _ = Task.Run(TurnLoop);
        }

        public void EnqueueCommand(Connection from, Command c)
        {
            if (!Started || from.Index < 0) return;
            c.Player = (byte)from.Index; // 위조 방지
            _queue.Enqueue(c);
        }

        public void OnHash(Connection from, int turn, ulong hash)
        {
            bool mismatch;
            lock (_expectedHash) mismatch = _expectedHash.TryGetValue(turn, out var expected) && expected != hash;
            if (mismatch)
            {
                Console.WriteLine($"[room {Id}] DESYNC player {from.Index} turn {turn}");
                from.Send(Codec.Desync(turn));
            }
        }

        public void OnDisconnect(Connection c)
        {
            c.Connected = false;
            if (Started && c.Index >= 0) _queue.Enqueue(Command.Surrender(c.Index));
            lock (this) if (!Started) { Humans.Remove(c); }
        }

        private async Task TurnLoop()
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Protocol.TurnMilliseconds));
            while (await timer.WaitForNextTickAsync())
            {
                var bundle = new TurnBundle { Turn = ++_turn };
                while (_queue.TryDequeue(out var c)) bundle.Commands.Add(c);

                foreach (var c in bundle.Commands) _authority.Apply(c);
                for (int i = 0; i < GameRules.TicksPerTurn; i++) _authority.Step();
                if (bundle.Turn % Protocol.HashEveryTurns == 0)
                    lock (_expectedHash) _expectedHash[bundle.Turn] = _authority.StateHash();

                var frame = Codec.Turn(bundle);
                foreach (var h in Humans) h.Send(frame);

                if (_authority.Phase == MatchPhase.GameOver || Humans.All(h => !h.Connected))
                {
                    Console.WriteLine($"[room {Id}] finished at turn {_turn}, winner {_authority.Winner}");
                    await Task.Delay(2000);
                    foreach (var h in Humans) h.Close();
                    return;
                }
            }
        }
    }
}
