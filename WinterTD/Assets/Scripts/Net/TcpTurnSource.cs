using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using WinterTD.Core;

namespace WinterTD.Net
{
    /// <summary>
    /// 멀티 모드 클라이언트. 릴레이 서버(Server/RelayServer)에 TCP로 붙어
    /// 내 명령만 보내고, 서버가 100ms마다 묶어 보내는 턴을 받는다.
    /// System.Net.Sockets 만 사용 → Unity Android/iOS에서 추가 패키지 없이 동작.
    /// </summary>
    public sealed class TcpTurnSource : ITurnSource, IDisposable
    {
        public enum State { Connecting, InLobby, InMatch, Closed }

        private TcpClient _client;
        private NetworkStream _stream;
        private Thread _reader;
        private readonly object _sendLock = new object();
        private readonly ConcurrentQueue<TurnBundle> _turns = new ConcurrentQueue<TurnBundle>();

        public volatile State Status = State.Connecting;
        public MatchStartMsg Start { get; private set; }
        public event Action<MatchStartMsg> OnMatchStart;
        public int LobbyWaiting, LobbyNeeded, LobbySecondsLeft;
        public string LastError;
        public int DesyncTurn = -1;

        public int BufferedTurns => _turns.Count;

        public void Connect(string host, int port, HelloMsg hello)
        {
            _client = new TcpClient { NoDelay = true };
            _client.Connect(host, port);
            _stream = _client.GetStream();
            Status = State.InLobby;
            Send(Codec.Hello(hello));
            _reader = new Thread(ReadLoop) { IsBackground = true, Name = "WinterTD-Net" };
            _reader.Start();
        }

        private void Send(byte[] frame)
        {
            if (Status == State.Closed) return;
            try { lock (_sendLock) _stream.Write(frame, 0, frame.Length); }
            catch (Exception e) { LastError = e.Message; Status = State.Closed; }
        }

        public void Submit(Command c) => Send(Codec.SendCommand(c));
        public void ReportHash(int turn, ulong hash) => Send(Codec.ReportHash(turn, hash));
        public void Update(double deltaSeconds) { }

        public bool TryDequeueTurn(out TurnBundle turn) => _turns.TryDequeue(out turn);

        private void ReadLoop()
        {
            var header = new byte[4];
            try
            {
                while (Status != State.Closed)
                {
                    ReadExact(header, 4);
                    int len = header[0] | header[1] << 8 | header[2] << 16 | header[3] << 24;
                    if (len <= 0 || len > 1 << 20) throw new IOException("bad frame");
                    var body = new byte[len];
                    ReadExact(body, len);
                    using (var r = new BinaryReader(new MemoryStream(body)))
                    {
                        var type = (MsgType)r.ReadByte();
                        switch (type)
                        {
                            case MsgType.Lobby:
                                LobbyWaiting = r.ReadInt32(); LobbyNeeded = r.ReadInt32(); LobbySecondsLeft = r.ReadInt32();
                                break;
                            case MsgType.MatchStart:
                                Start = Codec.ReadMatchStart(r);
                                Status = State.InMatch;
                                OnMatchStart?.Invoke(Start); // 주의: 네트워크 스레드에서 호출됨
                                break;
                            case MsgType.Turn:
                                _turns.Enqueue(Codec.ReadTurn(r));
                                break;
                            case MsgType.Desync:
                                DesyncTurn = r.ReadInt32();
                                break;
                            case MsgType.Error:
                                LastError = r.ReadString();
                                break;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                if (Status != State.Closed) LastError = e.Message;
            }
            Status = State.Closed;
        }

        private void ReadExact(byte[] buf, int len)
        {
            int read = 0;
            while (read < len)
            {
                int n = _stream.Read(buf, read, len - read);
                if (n <= 0) throw new IOException("disconnected");
                read += n;
            }
        }

        public void Dispose()
        {
            if (Status != State.Closed) Send(Codec.Leave());
            Status = State.Closed;
            try { _client?.Close(); } catch { }
        }
    }
}
