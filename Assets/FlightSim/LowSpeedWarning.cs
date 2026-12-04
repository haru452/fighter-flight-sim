namespace FlightSim
{
    /// <summary>
    /// Low-speed caution for the HUD, judged on calibrated airspeed so one threshold works at every altitude.
    /// The 1 G stall speed of the Stevens &amp; Lewis F-16 (9,300 kg, 27.9 m^2, CLmax 1.83) is about 105 kt CAS;
    /// the default 140 kt is about 1.3 times that, the usual margin. On below <c>lowCasKt</c>, off again only above
    /// <c>clearCasKt</c>, so it does not flicker at the edge. Display only.
    /// </summary>
    public sealed class LowSpeedWarning
    {
        private const double MpsPerKt = 0.514444;

        private readonly double _lowMs;
        private readonly double _clearMs;

        public LowSpeedWarning(double lowCasKt, double clearCasKt)
        {
            _lowMs = lowCasKt * MpsPerKt;
            _clearMs = clearCasKt * MpsPerKt;
        }

        public bool IsLow { get; private set; }

        public void Update(double casMs)
        {
            if (casMs < _lowMs) IsLow = true;
            else if (casMs > _clearMs) IsLow = false;
        }
    }
}
