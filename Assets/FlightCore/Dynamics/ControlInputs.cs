namespace FlightCore.Dynamics
{
    /// <summary>Pilot or controller commands. Surface angles in rad (sign as in the book), throttle 0..1.</summary>
    public struct ControlInputs
    {
        public const double MaxElevatorRad = 25.0 * Units.DegToRad;
        public const double MaxAileronRad = 21.5 * Units.DegToRad;
        public const double MaxRudderRad = 30.0 * Units.DegToRad;

        public double Throttle;
        public double ElevatorRad;
        public double AileronRad;
        public double RudderRad;

        public ControlInputs Clamped()
        {
            ControlInputs c = this;
            c.Throttle = Clamp(Throttle, 0.0, 1.0);
            c.ElevatorRad = Clamp(ElevatorRad, -MaxElevatorRad, MaxElevatorRad);
            c.AileronRad = Clamp(AileronRad, -MaxAileronRad, MaxAileronRad);
            c.RudderRad = Clamp(RudderRad, -MaxRudderRad, MaxRudderRad);
            return c;
        }

        // NaN maps to the lower bound so it never propagates.
        private static double Clamp(double v, double lo, double hi)
        {
            if (!(v > lo)) return lo;
            if (v > hi) return hi;
            return v;
        }
    }
}
