namespace FlightCore.Aircraft
{
    /// <summary>
    /// Mass, inertia and reference geometry, all SI (kg, kg m^2, m, m^2).
    /// XcgFraction and XcgRefFraction are fractions of the mean aerodynamic chord.
    /// </summary>
    public class MassProperties
    {
        public double MassKg;
        public double Ixx, Iyy, Izz, Ixz;
        public double XcgFraction;
        public double EngineAngularMomentum; // kg m^2/s
        public double WingAreaM2;
        public double SpanM;
        public double ChordM;
        public double XcgRefFraction;        // cg position the aero tables were measured at

        /// <summary>Stevens and Lewis F-16 (book values, converted to SI once here).</summary>
        public static MassProperties F16(double xcgFraction)
        {
            return new MassProperties
            {
                MassKg = 637.16 * Units.SlugToKg,           // 20,500 lbf
                Ixx = 9496.0 * Units.SlugFt2ToKgM2,
                Iyy = 55814.0 * Units.SlugFt2ToKgM2,
                Izz = 63100.0 * Units.SlugFt2ToKgM2,
                Ixz = 982.0 * Units.SlugFt2ToKgM2,
                XcgFraction = xcgFraction,
                EngineAngularMomentum = 160.0 * Units.SlugFt2ToKgM2, // slug ft^2/s -> kg m^2/s
                WingAreaM2 = 300.0 * Units.FtToM * Units.FtToM,
                SpanM = 30.0 * Units.FtToM,
                ChordM = 11.32 * Units.FtToM,
                XcgRefFraction = 0.35,
            };
        }
    }
}
