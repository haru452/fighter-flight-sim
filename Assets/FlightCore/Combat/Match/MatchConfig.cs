using FlightCore.Pilot;

namespace FlightCore.Combat.Matches
{
    public enum Team { Blue, Red }

    /// <summary>
    /// Settings of a 3 v 3 match (stage 3 design 6.3). SI units, radians. Aircraft 0-2 are blue (0 leads), 3-5 red.
    /// </summary>
    public sealed class MatchConfig
    {
        public ulong Seed = 1;
        public int TeamSize = 3;
        /// <summary>Distance between the two leads at the start (they face each other).</summary>
        public double SeparationM = 20000.0;
        public double AltitudeM = 3000.0;
        public double AltitudeJitterM = 300.0;
        /// <summary>Start speed: Mach 0.70 at 3000 m, where the F-16 can turn hard (approved 2026-12-05).</summary>
        public double SpeedMps = 230.0;
        public double SpeedJitterMps = 5.0;
        public double HeadingJitterRad = 5.0 * Units.DegToRad;
        public double PositionJitterM = 500.0;
        /// <summary>V formation: wingmen this far behind the lead, and this far to its left (2nd) and right (3rd).</summary>
        public double FormationBackM = 300.0;
        public double FormationSideM = 300.0;
        public double MaxTimeS = 180.0;
        /// <summary>Aircraft further than this horizontally from the centre, or above the ceiling, are out.</summary>
        public double ArenaRadiusM = 40000.0;
        public double CeilingM = 15000.0;
        /// <summary>The pilots give their orders this often.</summary>
        public double DecisionIntervalS = 0.5;
        public double Xcg = 0.30;
        public int MissilesPerAircraft = 6;
        /// <summary>
        /// Whether missiles can hit (and be drawn to) friends. On, as with real IR missiles, which cannot tell friend
        /// from foe (the user's decision, 2026-12-05); off makes missiles ignore friends. Gun rounds always hit friends.
        /// </summary>
        public bool MissilesHitFriends = true;
        /// <summary>Whether a person sits in each aircraft (G model on). Stage 6's support aircraft are unmanned.</summary>
        public bool[] Manned = { true, true, true, true, true, true };
        public GunConfig Gun = new GunConfig();
        public MissileConfig Missile = new MissileConfig();
        public GToleranceConfig Pilot = new GToleranceConfig();
    }
}
