using System.Collections.Generic;
using System.IO;
using WinterTD.Core;

namespace WinterTD.Net
{
    public enum MsgType : byte
    {
        // Client → Server
        Hello = 1, SendCommand = 2, ReportHash = 3, Leave = 4,
        // Server → Client
        Lobby = 20, MatchStart = 21, Turn = 22, Desync = 23, Error = 24,
    }

    public static class Protocol
    {
        public const int Version = 1;
        public const int TurnMilliseconds = 1000 * GameRules.TicksPerTurn / GameRules.TicksPerSecond; // 100ms
        public const int HashEveryTurns = 10;
    }

    public sealed class TurnBundle
    {
        public int Turn;
        public readonly List<Command> Commands = new List<Command>();
    }

    public sealed class HelloMsg
    {
        public int Version = Protocol.Version;
        public string Name = "Player";
        public string RoomCode = "";   // 비우면 빠른 대전
        public byte RoomSize = 4;      // 2~8
    }

    public sealed class MatchStartMsg
    {
        public int YourIndex;
        public ulong Seed;
        public List<PlayerSlot> Players = new List<PlayerSlot>();

        public MatchConfig ToConfig()
        {
            var c = new MatchConfig { Seed = Seed };
            c.Players.AddRange(Players);
            return c;
        }
    }

    /// <summary>[int32 길이][byte 타입][payload] 프레이밍.</summary>
    public static class Codec
    {
        public static byte[] Frame(MsgType type, System.Action<BinaryWriter> body)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(0); w.Write((byte)type);
                body?.Invoke(w);
                w.Flush();
                var bytes = ms.ToArray();
                int len = bytes.Length - 4;
                bytes[0] = (byte)len; bytes[1] = (byte)(len >> 8); bytes[2] = (byte)(len >> 16); bytes[3] = (byte)(len >> 24);
                return bytes;
            }
        }

        public static byte[] Hello(HelloMsg m) => Frame(MsgType.Hello, w => { w.Write(m.Version); w.Write(m.Name ?? ""); w.Write(m.RoomCode ?? ""); w.Write(m.RoomSize); });
        public static HelloMsg ReadHello(BinaryReader r) => new HelloMsg { Version = r.ReadInt32(), Name = r.ReadString(), RoomCode = r.ReadString(), RoomSize = r.ReadByte() };

        public static byte[] SendCommand(Command c) => Frame(MsgType.SendCommand, c.Write);
        public static byte[] ReportHash(int turn, ulong hash) => Frame(MsgType.ReportHash, w => { w.Write(turn); w.Write(hash); });
        public static byte[] Leave() => Frame(MsgType.Leave, null);

        public static byte[] Lobby(int waiting, int needed, int secondsLeft) => Frame(MsgType.Lobby, w => { w.Write(waiting); w.Write(needed); w.Write(secondsLeft); });
        public static byte[] Error(string msg) => Frame(MsgType.Error, w => w.Write(msg));
        public static byte[] Desync(int turn) => Frame(MsgType.Desync, w => w.Write(turn));

        public static byte[] MatchStart(MatchStartMsg m) => Frame(MsgType.MatchStart, w =>
        {
            w.Write(m.YourIndex); w.Write(m.Seed); w.Write((byte)m.Players.Count);
            foreach (var p in m.Players) { w.Write(p.Name ?? ""); w.Write(p.IsBot); w.Write((byte)p.Difficulty); }
        });

        public static MatchStartMsg ReadMatchStart(BinaryReader r)
        {
            var m = new MatchStartMsg { YourIndex = r.ReadInt32(), Seed = r.ReadUInt64() };
            int n = r.ReadByte();
            for (int i = 0; i < n; i++) m.Players.Add(new PlayerSlot { Name = r.ReadString(), IsBot = r.ReadBoolean(), Difficulty = (BotDifficulty)r.ReadByte() });
            return m;
        }

        public static byte[] Turn(TurnBundle t) => Frame(MsgType.Turn, w =>
        {
            w.Write(t.Turn); w.Write((ushort)t.Commands.Count);
            foreach (var c in t.Commands) c.Write(w);
        });

        public static TurnBundle ReadTurn(BinaryReader r)
        {
            var t = new TurnBundle { Turn = r.ReadInt32() };
            int n = r.ReadUInt16();
            for (int i = 0; i < n; i++) t.Commands.Add(Command.Read(r));
            return t;
        }
    }
}
