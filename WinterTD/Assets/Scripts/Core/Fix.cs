using System;

namespace WinterTD.Core
{
    /// <summary>
    /// 16.16 고정소수점. 멀티플레이 락스텝은 모든 기기(ARM/x86)에서 비트 단위로
    /// 같은 결과가 나와야 하므로 시뮬레이션에는 float를 절대 쓰지 않는다.
    /// </summary>
    [Serializable]
    public readonly struct Fix : IEquatable<Fix>, IComparable<Fix>
    {
        public const int FracBits = 16;
        public const long OneRaw = 1L << FracBits;

        public readonly long Raw;
        private Fix(long raw) { Raw = raw; }

        public static Fix FromRaw(long raw) => new Fix(raw);
        public static Fix FromInt(int v) => new Fix((long)v << FracBits);
        /// <summary>num/den 을 정확히 표현 (예: FromRatio(3,2) = 1.5)</summary>
        public static Fix FromRatio(int num, int den) => new Fix(((long)num << FracBits) / den);

        public static readonly Fix Zero = new Fix(0);
        public static readonly Fix One = new Fix(OneRaw);
        public static readonly Fix Half = new Fix(OneRaw / 2);

        public int ToIntFloor() => (int)(Raw >> FracBits);
        public int ToIntRound() => (int)((Raw + OneRaw / 2) >> FracBits);
        /// <summary>렌더링 전용. 시뮬레이션 로직에서 호출 금지.</summary>
        public float ToFloat() => Raw / (float)OneRaw;

        public static Fix operator +(Fix a, Fix b) => new Fix(a.Raw + b.Raw);
        public static Fix operator -(Fix a, Fix b) => new Fix(a.Raw - b.Raw);
        public static Fix operator -(Fix a) => new Fix(-a.Raw);
        public static Fix operator *(Fix a, Fix b) => new Fix((a.Raw * b.Raw) >> FracBits);
        public static Fix operator *(Fix a, int b) => new Fix(a.Raw * b);
        public static Fix operator /(Fix a, Fix b) => new Fix((a.Raw << FracBits) / b.Raw);
        public static Fix operator /(Fix a, int b) => new Fix(a.Raw / b);

        public static bool operator <(Fix a, Fix b) => a.Raw < b.Raw;
        public static bool operator >(Fix a, Fix b) => a.Raw > b.Raw;
        public static bool operator <=(Fix a, Fix b) => a.Raw <= b.Raw;
        public static bool operator >=(Fix a, Fix b) => a.Raw >= b.Raw;
        public static bool operator ==(Fix a, Fix b) => a.Raw == b.Raw;
        public static bool operator !=(Fix a, Fix b) => a.Raw != b.Raw;

        public static Fix Min(Fix a, Fix b) => a.Raw < b.Raw ? a : b;
        public static Fix Max(Fix a, Fix b) => a.Raw > b.Raw ? a : b;
        public static Fix Abs(Fix a) => a.Raw < 0 ? new Fix(-a.Raw) : a;
        public static Fix Clamp(Fix v, Fix lo, Fix hi) => v < lo ? lo : (v > hi ? hi : v);

        /// <summary>정수 연산만 사용하는 제곱근(결정론적).</summary>
        public static Fix Sqrt(Fix a)
        {
            if (a.Raw <= 0) return Zero;
            ulong n = (ulong)a.Raw << FracBits;
            ulong x = n, y = (x + 1) >> 1;
            while (y < x) { x = y; y = (x + n / x) >> 1; }
            return new Fix((long)x);
        }

        public bool Equals(Fix other) => Raw == other.Raw;
        public override bool Equals(object obj) => obj is Fix f && f.Raw == Raw;
        public override int GetHashCode() => Raw.GetHashCode();
        public int CompareTo(Fix other) => Raw.CompareTo(other.Raw);
        public override string ToString() => ToFloat().ToString("0.###");
    }

    [Serializable]
    public readonly struct FixVec2 : IEquatable<FixVec2>
    {
        public readonly Fix X, Y;
        public FixVec2(Fix x, Fix y) { X = x; Y = y; }
        public static FixVec2 FromInt(int x, int y) => new FixVec2(Fix.FromInt(x), Fix.FromInt(y));

        public static FixVec2 operator +(FixVec2 a, FixVec2 b) => new FixVec2(a.X + b.X, a.Y + b.Y);
        public static FixVec2 operator -(FixVec2 a, FixVec2 b) => new FixVec2(a.X - b.X, a.Y - b.Y);
        public static FixVec2 operator *(FixVec2 a, Fix s) => new FixVec2(a.X * s, a.Y * s);

        public Fix SqrMagnitude => X * X + Y * Y;
        public static Fix SqrDistance(FixVec2 a, FixVec2 b) => (a - b).SqrMagnitude;

        public static FixVec2 Lerp(FixVec2 a, FixVec2 b, Fix t) => a + (b - a) * t;

        public bool Equals(FixVec2 o) => X == o.X && Y == o.Y;
        public override bool Equals(object obj) => obj is FixVec2 v && Equals(v);
        public override int GetHashCode() => X.GetHashCode() * 397 ^ Y.GetHashCode();
        public override string ToString() => $"({X}, {Y})";
    }
}
