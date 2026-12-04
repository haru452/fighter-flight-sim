namespace FlightCore.Control
{
    public enum AutopilotMode
    {
        /// <summary>Heading, altitude and speed targets (outer loops).</summary>
        Outer,
        /// <summary>Load factor and bank angle given directly (inner loops), plus a speed target.</summary>
        Inner
    }

    /// <summary>What the autopilot is asked to do. SI units, radians; heading is psi (from north, clockwise).</summary>
    public struct AutopilotCommand
    {
        public AutopilotMode Mode;
        public double HeadingRad;
        public double AltitudeM;
        public double TasMps;
        public double Nz;
        public double BankRad;

        public static AutopilotCommand Hold(double headingRad, double altitudeM, double tasMps)
        {
            return new AutopilotCommand
            {
                Mode = AutopilotMode.Outer, HeadingRad = headingRad, AltitudeM = altitudeM, TasMps = tasMps
            };
        }

        public static AutopilotCommand InnerLoop(double nz, double bankRad, double tasMps)
        {
            return new AutopilotCommand { Mode = AutopilotMode.Inner, Nz = nz, BankRad = bankRad, TasMps = tasMps };
        }
    }

    /// <summary>What the autopilot did on its last update: the commands after the limits, and which limits cut in.</summary>
    public struct AutopilotStatus
    {
        public bool NzLimited, AlphaLimited, BankLimited, ClimbLimited, SpeedLimited;
        public double NzCommand, BankCommandRad, ClimbCommandMps, TasCommandMps;

        /// <summary>Bit mask for the CSV: Nz 1, Alpha 2, Bank 4, Climb 8, Speed 16.</summary>
        public int Mask
        {
            get
            {
                return (NzLimited ? 1 : 0) | (AlphaLimited ? 2 : 0) | (BankLimited ? 4 : 0) | (ClimbLimited ? 8 : 0)
                     | (SpeedLimited ? 16 : 0);
            }
        }
    }
}
