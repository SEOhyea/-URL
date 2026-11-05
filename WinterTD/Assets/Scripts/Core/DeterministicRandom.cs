namespace WinterTD.Core
{
    /// <summary>xorshift64* — 플랫폼 무관하게 동일한 난수열.</summary>
    public sealed class DeterministicRandom
    {
        private ulong _state;

        public DeterministicRandom(ulong seed) { _state = seed == 0 ? 0x9E3779B97F4A7C15UL : seed; }

        public ulong State => _state;

        public ulong NextULong()
        {
            _state ^= _state >> 12;
            _state ^= _state << 25;
            _state ^= _state >> 27;
            return _state * 2685821657736338717UL;
        }

        /// <summary>[0, maxExclusive)</summary>
        public int Range(int maxExclusive) => maxExclusive <= 0 ? 0 : (int)(NextULong() % (ulong)maxExclusive);
        /// <summary>[min, maxExclusive)</summary>
        public int Range(int min, int maxExclusive) => min + Range(maxExclusive - min);
        /// <summary>percent% 확률로 true</summary>
        public bool Chance(int percent) => Range(100) < percent;
    }
}
