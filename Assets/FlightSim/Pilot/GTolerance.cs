namespace FlightSim
{
    public enum GStage
    {
        Normal,
        /// <summary>Vision narrows and loses colour (screen edges darken).</summary>
        GreyOut,
        /// <summary>Vision lost while still conscious (screen nearly black).</summary>
        BlackOut,
        /// <summary>G-induced loss of consciousness: no control input until recovery.</summary>
        GLoc
    }

    /// <summary>
    /// Simple pilot G tolerance for the manual scene (a human in the cockpit). Not part of the flight physics and not
    /// used for AI aircraft, which are treated as unmanned (stage 2 design, chapter 7).
    /// <para>
    /// One "G strain" number S rises while the load factor is above the tolerance (G-suit and straining manoeuvre:
    /// about 9 G for a trained fighter pilot), faster when the load factor rises quickly (rapid onset leaves no time
    /// for the cardiovascular reflex), and falls when below it. Stages by S: grey-out 1, black-out 2, G-LOC 3.
    /// After a G-LOC the pilot stays unconscious for <see cref="GlocSeconds"/> (about 12 s of absolute plus some
    /// relative incapacitation in centrifuge studies, Whinnery and Whinnery 1990), then recovers through black-out.
    /// </para>
    /// The numbers are rough public figures chosen to give those behaviours, not a model of a real person.
    /// </summary>
    public sealed class GTolerance
    {
        /// <summary>Strain per second per G above the tolerance (10 G with a 9 G tolerance: grey-out in 4 s, G-LOC in 12 s).</summary>
        public const double StrainPerGSecond = 0.25;
        /// <summary>Extra strain per G of load-factor rise faster than OnsetFreeGPerSecond, while within 2 G of the tolerance.</summary>
        public const double OnsetStrainPerG = 0.2;
        public const double OnsetFreeGPerSecond = 1.0;
        /// <summary>Onset rate cap (about the fastest centrifuge onset), so a one-step jump in G is not a huge spike.</summary>
        public const double OnsetMaxGPerSecond = 6.0;
        /// <summary>Strain recovered per second below the tolerance.</summary>
        public const double RecoveryPerSecond = 0.5;
        /// <summary>Time unconscious after a G-LOC, counted while below the tolerance.</summary>
        public const double GlocSeconds = 15.0;

        private readonly double _toleranceG;
        private double _strain;
        private double _lastNz = 1.0;
        private double _glocTime;

        public GTolerance(double toleranceG)
        {
            _toleranceG = toleranceG;
        }

        public GStage Stage { get; private set; }

        /// <summary>Screen darkening: 0 = normal, 1 = black.</summary>
        public double Dimming
        {
            get
            {
                if (Stage == GStage.GLoc) return 1.0;
                double d = _strain / 2.5;
                return d < 0.0 ? 0.0 : (d > 0.95 ? 0.95 : d);
            }
        }

        public void Update(double nz, double dt)
        {
            if (dt <= 0.0) return;
            double rate = (nz - _lastNz) / dt;
            if (rate > OnsetMaxGPerSecond) rate = OnsetMaxGPerSecond;
            _lastNz = nz;
            if (Stage == GStage.GLoc)
            {
                if (nz < _toleranceG) _glocTime += dt;
                if (_glocTime <= GlocSeconds + 1e-9) return;
                _strain = 2.0 - 1e-9; // wakes up still unable to see, then recovers
                Stage = GStage.BlackOut;
            }
            if (nz > _toleranceG) _strain += StrainPerGSecond * (nz - _toleranceG) * dt;
            else _strain -= RecoveryPerSecond * dt;
            if (nz > _toleranceG - 2.0 && rate > OnsetFreeGPerSecond)
                _strain += OnsetStrainPerG * (rate - OnsetFreeGPerSecond) * dt;
            if (_strain < 0.0) _strain = 0.0;

            if (_strain >= 3.0)
            {
                Stage = GStage.GLoc;
                _glocTime = 0.0;
            }
            else if (_strain >= 2.0) Stage = GStage.BlackOut;
            else if (_strain >= 1.0) Stage = GStage.GreyOut;
            else Stage = GStage.Normal;
        }

        public void Reset()
        {
            _strain = 0.0;
            _lastNz = 1.0;
            _glocTime = 0.0;
            Stage = GStage.Normal;
        }
    }
}
