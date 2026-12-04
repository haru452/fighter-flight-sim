namespace FlightCore.Control
{
    /// <summary>
    /// PID with an output range and anti-windup: while the output sits on a limit and the error pushes further into
    /// it, the integrator does not grow. Gains can be changed between updates (they take effect on the next one).
    /// The derivative term takes the error rate from the caller (usually a measured rate such as a body rate), so
    /// there is no differentiation of a noisy or stepping error here.
    /// </summary>
    public sealed class Pid
    {
        private readonly double _outMin;
        private readonly double _outMax;
        private double _integral;

        public Pid(double kp, double ki, double kd, double outMin, double outMax)
        {
            Kp = kp;
            Ki = ki;
            Kd = kd;
            _outMin = outMin;
            _outMax = outMax;
        }

        public double Kp { get; set; }
        public double Ki { get; set; }
        public double Kd { get; set; }

        /// <summary>True when the last output was limited to the range.</summary>
        public bool Saturated { get; private set; }

        public double Update(double error, double dt)
        {
            return Update(error, 0.0, dt);
        }

        public double Update(double error, double errorRate, double dt)
        {
            double candidate = _integral + Ki * error * dt;
            double raw = Kp * error + candidate + Kd * errorRate;
            bool high = raw > _outMax;
            bool low = raw < _outMin;
            // Integrate only when that does not push further into the limit.
            if (!(high && Ki * error > 0.0) && !(low && Ki * error < 0.0)) _integral = candidate;
            double output = Kp * error + _integral + Kd * errorRate;
            Saturated = output >= _outMax || output <= _outMin;
            if (output > _outMax) output = _outMax;
            else if (output < _outMin) output = _outMin;
            return output;
        }

        public void Reset()
        {
            _integral = 0.0;
            Saturated = false;
        }
    }
}
