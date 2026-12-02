namespace FlightCore.Atmosphere
{
    /// <summary>Air properties at a point, in SI units.</summary>
    public struct AirData
    {
        public double Density;      // kg/m^3
        public double Temperature;  // K
        public double Pressure;     // Pa
        public double SpeedOfSound; // m/s
        public bool OutOfRange;     // true if the input altitude was clamped
    }

    public interface IAtmosphere
    {
        AirData At(double altitudeM);
    }
}
