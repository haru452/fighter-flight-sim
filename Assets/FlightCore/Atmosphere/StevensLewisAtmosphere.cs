namespace FlightCore.Atmosphere
{
    /// <summary>
    /// Atmosphere from Stevens and Lewis (ADC routine), used to match the textbook.
    /// TFAC = 1 - 0.703e-5 h(ft); T = 519 TFAC degR (390 degR at h >= 35,000 ft);
    /// rho = 2.377e-3 TFAC^4.14 slug/ft^3; a = sqrt(1.4 * 1716.3 * T) ft/s.
    /// Pressure comes from the ideal gas law in book units. Output is SI.
    /// Negative altitudes are clamped to 0 and flagged; there is no upper limit.
    /// </summary>
    public sealed class StevensLewisAtmosphere : IAtmosphere
    {
        private const double Rgas = 1716.3; // ft lbf/(slug degR)
        private const double FtToM3 = Units.FtToM * Units.FtToM * Units.FtToM;

        public AirData At(double altitudeM)
        {
            bool oor = false;
            double hFt = altitudeM / Units.FtToM;
            if (double.IsNaN(hFt) || hFt < 0.0) { hFt = 0.0; oor = true; }

            double tfac = 1.0 - 0.703e-5 * hFt;
            double tR = hFt >= 35000.0 ? 390.0 : 519.0 * tfac;
            double rho = 2.377e-3 * System.Math.Pow(tfac, 4.14); // slug/ft^3
            double pLbfFt2 = rho * Rgas * tR;
            double aFt = System.Math.Sqrt(1.4 * Rgas * tR);

            AirData d;
            d.Density = rho * Units.SlugToKg / FtToM3;
            d.Temperature = tR * 5.0 / 9.0;
            d.Pressure = pLbfFt2 * Units.LbfToN / (Units.FtToM * Units.FtToM);
            d.SpeedOfSound = aFt * Units.FtToM;
            d.OutOfRange = oor;
            return d;
        }
    }
}
