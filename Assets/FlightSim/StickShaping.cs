namespace FlightSim
{
    /// <summary>
    /// Cockpit-side shaping of one stick axis (-1..1), applied before ControlMapping. Keyboard keys jump straight to
    /// ±1, which commanded full surface deflection in one frame and made the aircraft feel twitchy. This moves the
    /// stick toward the input at a limited rate (faster back to centre), bends the response curve so small inputs give
    /// small deflections (expo: out = (1 - e)·x + e·x³), and scales the full deflection by an authority factor.
    /// It shapes only what the pilot asks for; the flight physics is unchanged (no limiter, no auto-level).
    /// </summary>
    public sealed class StickShaping
    {
        private readonly double _rampPerSecond;
        private readonly double _returnPerSecond;
        private readonly double _expo;
        private readonly double _authority;
        private double _stick;

        public StickShaping(double rampPerSecond, double returnPerSecond, double expo, double authority)
        {
            _rampPerSecond = rampPerSecond;
            _returnPerSecond = returnPerSecond;
            _expo = expo < 0.0 ? 0.0 : (expo > 1.0 ? 1.0 : expo);
            _authority = authority < 0.0 ? 0.0 : (authority > 1.0 ? 1.0 : authority);
        }

        /// <summary>Advances the stick by dt seconds toward <paramref name="input"/> and returns the shaped axis.</summary>
        public double Update(double input, double dt)
        {
            double target = input < -1.0 ? -1.0 : (input > 1.0 ? 1.0 : input);
            // Moving toward centre (or across it) uses the return rate; moving outward uses the ramp rate.
            bool towardCentre = System.Math.Abs(target) < System.Math.Abs(_stick) || target * _stick < 0.0;
            double maxStep = (towardCentre ? _returnPerSecond : _rampPerSecond) * dt;
            double diff = target - _stick;
            _stick += diff > maxStep ? maxStep : (diff < -maxStep ? -maxStep : diff);
            double x = _stick;
            return _authority * ((1.0 - _expo) * x + _expo * x * x * x);
        }

        public void Reset()
        {
            _stick = 0.0;
        }
    }
}
