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

        /// <summary>
        /// Limits for air combat (stage 3 design 6.3): the defaults with the F-16's full +9 G, 85 deg of bank and
        /// Mach 0.8. Within Mach 0.6 the tables give only about 8 G at alpha 25 deg (1000 m), so 9 G needs more speed.
        /// The tables have no Mach axis: from 0.6 to 0.8 they are used as they are (JSBSim's F-16 also keeps its
        /// low-speed lift and drag up to Mach 0.81), which is an approximation. Alpha stays capped at 25 deg, so
        /// higher up or slower the turn ends at the alpha limit below 9 G.
        /// </summary>
        public static AutopilotLimits Combat()
        {
            return new AutopilotLimits { MaxNz = 9.0, MaxBankRad = 85.0 * Units.DegToRad, MaxMach = 0.8 };
        }
    }
}
