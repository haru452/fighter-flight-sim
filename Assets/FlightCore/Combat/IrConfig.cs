namespace FlightCore.Combat
{
    /// <summary>
    /// Infrared numbers for the seeker and the target's flares (flare design, 2026-12-04). Fictional values chosen so
    /// the behaviour comes out of the geometry; they do not copy any real aircraft, flare or seeker:
    /// <list type="bullet">
    /// <item>Aircraft brightness against the aspect seen from the missile (0 deg = from behind, the hot exhaust in
    /// view): 1.0 behind, 0.4 abeam, 0.15 head-on, linear in between. Relative units.</item>
    /// <item>Flare: rises to 1.5 times the aircraft's rear brightness in 0.1 s, holds to 3 s, falls to nothing at 4 s.
    /// Thrown 15 m/s down and 10 m/s to the side (the two of a pair to opposite sides), then slowed by drag so it
    /// loses half its speed in about 1 s (exponential, time constant 1 / ln 2 s) and falls under gravity.</item>
    /// <item>32 flares (an F-16 carries a few tens, sharing its dispensers with chaff; 32 is eight presses, so against
    /// six missiles the target can miss the window only twice: a little in the shooter's favour); a press drops two pairs 0.3 s apart (four in a row), holding then drops a pair every 0.5 s.
    /// </item>
    /// <item>Flare-to-flare variation (pyrotechnic burn, ejection, airflow), drawn per flare from the dispenser's
    /// seed: brightness sd 15 % (kept to 0.5-1.5 x), burn time sd 10 % (0.7-1.3 x), ejection speed sd 30 % (0-2 x)
    /// and a little direction (sd 0.2 rad). That flares vary is real; how much is a game choice, not data.</item>
    /// </list>
    /// All fields can be changed per instance.
    /// </summary>
    [System.Serializable]
    public sealed class IrConfig
    {
        public double[] AspectDeg = { 0.0, 90.0, 180.0 };
        public double[] AspectIntensity = { 1.0, 0.4, 0.15 };

        public double FlarePeak = 1.5;
        public double FlareRiseS = 0.1;
        public double FlareHoldEndS = 3.0;
        public double FlareBurnOutS = 4.0;
        public double FlareDragTauS = 1.0 / System.Math.Log(2.0);
        public double FlareEjectDownMps = 15.0;
        public double FlareEjectSideMps = 10.0;

        public double FlareIntensitySd = 0.15;
        public double FlareBurnSd = 0.10;
        public double FlareEjectSd = 0.30;
        public double FlareEjectDirSdRad = 0.2;

        public int Flares = 32;
        public int FlaresPerSalvo = 2;
        public int PairsPerPress = 2;
        public double PressPairIntervalS = 0.3;
        public double SalvoIntervalS = 0.5;
    }
}
