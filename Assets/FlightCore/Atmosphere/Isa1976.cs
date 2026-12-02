namespace FlightCore.Atmosphere
{
    /// <summary>
    /// ISA 1976, 0-20 km: troposphere (0-11 km) and isothermal layer (11-20 km).
    /// The input altitude is treated as geopotential altitude (no geometric conversion).
    /// Altitudes outside [0, 20000] m are clamped and flagged via OutOfRange.
    /// </summary>
    public sealed class Isa1976 : IAtmosphere
    {
        private const double T0 = 288.15;
        private const double P0 = 101325.0;
        private const double R = 287.05287;
        private const double G0 = 9.80665;
        private const double Gamma = 1.4;
        private const double Lapse = -0.0065;
        private const double H11 = 11000.0;
        private const double HMax = 20000.0;

        public AirData At(double altitudeM)
        {
            bool oor = false;
            double h = altitudeM;
            if (double.IsNaN(h) || h < 0.0) { h = 0.0; oor = true; }
            else if (h > HMax) { h = HMax; oor = true; }

            double t, p;
            double expo = -G0 / (Lapse * R);
            if (h <= H11)
            {
                t = T0 + Lapse * h;
                p = P0 * System.Math.Pow(t / T0, expo);
            }
            else
            {
                double t11 = T0 + Lapse * H11;
                double p11 = P0 * System.Math.Pow(t11 / T0, expo);
                t = t11;
                p = p11 * System.Math.Exp(-G0 * (h - H11) / (R * t11));
            }

            AirData d;
            d.Temperature = t;
            d.Pressure = p;
            d.Density = p / (R * t);
            d.SpeedOfSound = System.Math.Sqrt(Gamma * R * t);
            d.OutOfRange = oor;
            return d;
        }
    }
}
