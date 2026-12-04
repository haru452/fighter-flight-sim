namespace FlightCore.Control
{
    /// <summary>
    /// Safety limits of the autopilot. These are part of the autopilot's specification, not a correction of the
    /// flight physics: the aircraft model itself can still exceed them (e.g. in the manual scene). SI units, radians.
    /// Defaults (stage 2 design 5.3): load factor +7 / -2 G (inside the F-16's +9 / -3 G), alpha 25 deg (well short of
    /// the 37 deg stall angle and the 45 deg table edge), bank 60 deg, climb rate +-50 m/s, speed CAS 180 kt or more
    /// and Mach 0.6 or less (the table range used in validation). The speed floor was 150 kt at first; there the gains
    /// (tuned at 248 kt CAS) kept alpha swinging to 27-30 deg in a slow climb, so it was raised to 180 kt.
    /// </summary>
    [System.Serializable]
    public sealed class AutopilotLimits
    {
        public double MaxNz = 7.0;
        public double MinNz = -2.0;
        public double MaxAlphaRad = 25.0 * Units.DegToRad;
        public double MaxBankRad = 60.0 * Units.DegToRad;
        public double MaxClimbMps = 50.0;
        public double MinCasMps = 180.0 * 0.514444;
        public double MaxMach = 0.6;
    }
}
