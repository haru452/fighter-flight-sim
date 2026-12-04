namespace FlightCore.Dynamics
{
    /// <summary>
    /// Stability augmentation on the input side of the model (the aerodynamics are untouched): adds surface
    /// deflection in proportion to the angle-of-attack error and the body rates.
    /// <para>
    /// Pitch: elevator += kAlpha (alpha - AlphaRefRad) + kq q. The alpha term is what cures the static instability
    /// at xcg 0.35 (it moves the effective neutral point aft); pitch-rate feedback alone only slows the divergence
    /// (time to double grows from about 5 s to about 20 s at 150 m/s, 3000 m). AlphaRefRad is the trim alpha, so
    /// the SAS adds nothing in the trimmed start state; the pilot's pitch trim then moves the alpha it settles at.
    /// Roll and yaw: aileron += kp p, rudder += kr r, plain dampers (no washout, so the yaw term also resists the
    /// small steady yaw rate of a turn).
    /// </para>
    /// Book signs: a positive elevator pitches the nose down, a positive aileron rolls left and a positive rudder
    /// yaws left, so every term is +gain x error and opposes the motion. Gains are rad per rad (alpha) and rad per
    /// rad/s (rates). When <see cref="Enabled"/> is false the pilot command passes through unchanged. The result is
    /// not clamped here: the core clamps it to the actuator limits and raises its flag.
    /// </summary>
    public sealed class SimpleSas
    {
        // F-16 defaults, chosen with the headless model at 150 m/s, 3000 m: with them xcg 0.35 holds hands-off level
        // flight for 180 s (alpha within 0.2 deg) and a 0.2 rad/s pitch-rate kick halves in about 0.2 s.
        public const double DefaultKAlpha = 0.3;
        public const double DefaultKq = 0.3;
        public const double DefaultKp = 0.1;
        public const double DefaultKr = 0.3;

        private readonly double _kAlpha;
        private readonly double _kq;
        private readonly double _kp;
        private readonly double _kr;

        public SimpleSas(double kAlpha, double kq, double kp, double kr)
        {
            _kAlpha = kAlpha;
            _kq = kq;
            _kp = kp;
            _kr = kr;
            Enabled = true;
        }

        public bool Enabled { get; set; }

        /// <summary>Alpha the pitch channel holds with a neutral stick and no trim change (normally the trim alpha).</summary>
        public double AlphaRefRad { get; set; }

        public ControlInputs Apply(in ControlInputs pilot, in AircraftState s)
        {
            if (!Enabled) return pilot;
            double alpha = System.Math.Atan2(s.VelocityBody.Z, s.VelocityBody.X);
            ControlInputs u = pilot;
            u.ElevatorRad += _kAlpha * (alpha - AlphaRefRad) + _kq * s.OmegaBody.Y;
            u.AileronRad += _kp * s.OmegaBody.X;
            u.RudderRad += _kr * s.OmegaBody.Z;
            return u;
        }
    }
}
