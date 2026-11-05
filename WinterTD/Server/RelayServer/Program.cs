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
    /// <summary>
    /// Winter TD 락스텝 릴레이 서버.
    ///  - 빠른 대전 / 방 코드 매칭, 대기 시간 초과 시 빈자리를 봇으로 채움
    ///  - 100ms마다 명령을 묶어 방 전체에 브로드캐스트 (명령의 Player 값은 서버가 덮어씀 → 위조 방지)
    ///  - 서버도 같은 Match를 돌려 클라이언트 해시와 비교 (디싱크/치트 감지)
    /// 실행: dotnet run --project Server/RelayServer -- [port]
    /// </summary>
    public static class Program
    {
        public static async Task Main(string[] args)
        {
            int port = args.Length > 0 ? int.Parse(args[0]) : 7777;
            var server = new RelayServer(port);
            Console.WriteLine($"[WinterTD] relay listening on :{port}");
            await server.RunAsync(CancellationToken.None);
        }
    }

}
