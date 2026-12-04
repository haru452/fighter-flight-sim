namespace FlightCore.Combat
{
    /// <summary>
    /// Seeded random numbers (xorshift64*), so weapon dispersion and fuze draws repeat exactly for a seed on .NET and
    /// on Unity's Mono alike (System.Random does not promise the same sequence on both).
    /// </summary>
    public sealed class SeededRandom
    {
        private ulong _state;
        private double _spare;
        private bool _hasSpare;

        public SeededRandom(ulong seed)
        {
            _state = seed == 0 ? 0x9E3779B97F4A7C15UL : seed;
        }

        /// <summary>Uniform in [0, 1).</summary>
        public double NextDouble()
        {
            _state ^= _state >> 12;
            _state ^= _state << 25;
            _state ^= _state >> 27;
            ulong x = _state * 0x2545F4914F6CDD1DUL;
            return (x >> 11) * (1.0 / 9007199254740992.0);
        }

        /// <summary>Standard normal (Box-Muller).</summary>
        public double NextGaussian()
        {
            if (_hasSpare)
            {
                _hasSpare = false;
                return _spare;
            }
            double u1 = 1.0 - NextDouble(); // (0, 1]
            double u2 = NextDouble();
            double r = System.Math.Sqrt(-2.0 * System.Math.Log(u1));
            _spare = r * System.Math.Sin(2.0 * System.Math.PI * u2);
            _hasSpare = true;
            return r * System.Math.Cos(2.0 * System.Math.PI * u2);
        }
    }
}
