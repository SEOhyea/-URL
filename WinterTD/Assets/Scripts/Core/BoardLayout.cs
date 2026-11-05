using System.Collections.Generic;

namespace WinterTD.Core
{
    /// <summary>
    /// 세로(포트레이트) 7x11 격자. (0,0)=좌하단, 셀 중심 = 정수 좌표.
    /// 위쪽 관문(Gate)에서 들어온 병사가 S자 길을 따라 아래 코어(Core)로 내려온다.
    /// 길은 고정(미로 만들기 없음) → 규칙 단순, 화면 가독성 ↑.
    /// </summary>
    public sealed class BoardLayout
    {
        public const int Width = 7;
        public const int Height = 11;

        public readonly FixVec2[] Waypoints;
        public readonly Fix[] SegmentStart; // 각 웨이포인트까지의 누적 거리
        public readonly Fix PathLength;
        private readonly bool[] _path = new bool[Width * Height];
        public readonly (int x, int y) Core;
        public readonly (int x, int y) Gate;

        public static readonly BoardLayout Default = new BoardLayout(new[]
        {
            (1, 10), (1, 8), (5, 8), (5, 5), (1, 5), (1, 2), (3, 2), (3, 0),
        });

        public BoardLayout((int x, int y)[] points)
        {
            Waypoints = new FixVec2[points.Length];
            SegmentStart = new Fix[points.Length];
            Fix acc = Fix.Zero;
            for (int i = 0; i < points.Length; i++)
            {
                Waypoints[i] = FixVec2.FromInt(points[i].x, points[i].y);
                if (i > 0)
                {
                    var a = points[i - 1];
                    var b = points[i];
                    // 축 정렬 구간만 허용 → 길이가 정수, sqrt 불필요
                    int len = System.Math.Abs(b.x - a.x) + System.Math.Abs(b.y - a.y);
                    acc += Fix.FromInt(len);
                    int dx = System.Math.Sign(b.x - a.x), dy = System.Math.Sign(b.y - a.y);
                    for (int s = 0; s <= len; s++) MarkPath(a.x + dx * s, a.y + dy * s);
                }
                else MarkPath(points[0].x, points[0].y);
                SegmentStart[i] = acc;
            }
            PathLength = acc;
            Gate = points[0];
            Core = points[points.Length - 1];
        }

        private void MarkPath(int x, int y) { if (InBounds(x, y)) _path[y * Width + x] = true; }

        public static bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;
        public bool IsPath(int x, int y) => InBounds(x, y) && _path[y * Width + x];
        public bool IsBuildable(int x, int y) => InBounds(x, y) && !_path[y * Width + x];

        /// <summary>경로상 거리 → 월드 좌표</summary>
        public FixVec2 PositionAt(Fix distance)
        {
            if (distance <= Fix.Zero) return Waypoints[0];
            for (int i = 1; i < Waypoints.Length; i++)
            {
                if (distance <= SegmentStart[i])
                {
                    Fix segLen = SegmentStart[i] - SegmentStart[i - 1];
                    Fix t = (distance - SegmentStart[i - 1]) / segLen;
                    return FixVec2.Lerp(Waypoints[i - 1], Waypoints[i], t);
                }
            }
            return Waypoints[Waypoints.Length - 1];
        }

        /// <summary>해당 칸에서 사거리 안에 들어오는 길 칸 수 (AI 배치 평가용)</summary>
        public int PathCoverage(int x, int y, Fix range)
        {
            int count = 0;
            Fix r2 = range * range;
            var c = FixVec2.FromInt(x, y);
            for (int py = 0; py < Height; py++)
                for (int px = 0; px < Width; px++)
                    if (_path[py * Width + px] && FixVec2.SqrDistance(c, FixVec2.FromInt(px, py)) <= r2) count++;
            return count;
        }

        public IEnumerable<(int x, int y)> BuildableCells()
        {
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                    if (IsBuildable(x, y)) yield return (x, y);
        }
    }
}
