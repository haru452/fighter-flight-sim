namespace FlightCore.Combat
{
    /// <summary>
    /// Fixed forward gun, rough public figures for the M61A1 20 mm on the F-16 (weapons test design 5.2): about
    /// 6,000 rounds/min, 511 rounds carried, muzzle speed about 1,050 m/s. Dispersion, hit sphere and hits to kill
    /// are design choices (F-16 length 15 m, span 9.5 m for the 5 m sphere). Bullets have no drag (design 6.10).
    /// </summary>
    [System.Serializable]
    public sealed class GunConfig
    {
        public double RoundsPerSecond = 100.0;
        public int Rounds = 511;
        public double MuzzleSpeedMps = 1050.0;
        public double LifetimeS = 3.0;
        /// <summary>Standard deviation of the angle off the nose, per axis.</summary>
        public double DispersionRad = 0.003;
        public double HitRadiusM = 5.0;
        public int HitsToKill = 10;
        /// <summary>One round in this many is drawn as a tracer.</summary>
        public int TracerEvery = 5;
    }
}
