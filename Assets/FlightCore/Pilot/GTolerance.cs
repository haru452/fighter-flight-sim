using FlightCore.Combat;
using FlightCore.Math;

namespace FlightCore.Pilot
{
    /// <summary>Pilot state under G, lightest first (compare with &gt;=).</summary>
    public enum GStage
    {
        Normal,
        /// <summary>Vision narrows and loses colour (screen edges darken).</summary>
        GreyOut,
        /// <summary>Vision lost while still conscious (screen nearly black).</summary>
        BlackOut,
        /// <summary>Almost loss of consciousness: a few seconds unable to control, then black-out again.</summary>
        ALoc,
        /// <summary>G-induced loss of consciousness: no control input until recovery.</summary>
        GLoc
    }

    /// <summary>
    /// Pilot G tolerance (a human in the cockpit, or an AI pilot held to the same limits). Not part of the flight
    /// physics. One "G strain" number rises while the load factor is above <see cref="GToleranceConfig.StrainStartG"/>,
    /// faster when the load factor rises quickly, and falls below it. Stages by strain: grey-out, black-out, G-LOC.
    /// When the strain first reaches the A-LOC level the pilot loses control for a seeded 1 to 3 s (A-LOC), then the
    /// stage follows the strain again; the next A-LOC needs the strain to fall below black-out first, so a pilot who
    /// holds the G does not chain A-LOCs. After a G-LOC the pilot stays unconscious for GlocSeconds, then wakes just
    /// above black-out. See <see cref="GToleranceConfig"/> for the timeline the numbers give.
    /// </summary>
    public sealed class GTolerance
    {
        private readonly GToleranceConfig _c;
        private readonly ulong _seed;
        private SeededRandom _random;
        private double _lastNz;
        private double _glocTime;
        private double _alocLeft;
        private bool _alocArmed;

        public GTolerance(GToleranceConfig config = null, ulong seed = 1)
        {
            _c = config ?? new GToleranceConfig();
            _seed = seed;
            Reset();
        }

        public GStage Stage { get; private set; }
        public double Strain { get; private set; }

        /// <summary>Screen darkening: 0 = normal, 1 = black.</summary>
        public double Dimming
        {
            get
            {
                if (Stage == GStage.GLoc) return 1.0;
                if (Stage == GStage.ALoc) return 0.95;
                double d = Strain / _c.GlocStrain;
                return d < 0.0 ? 0.0 : (d > 0.95 ? 0.95 : d);
            }
        }

        /// <summary>True during an A-LOC or a G-LOC: the pilot's controls do nothing.</summary>
        public bool ControlLost { get { return Stage == GStage.ALoc || Stage == GStage.GLoc; } }

        /// <summary>
        /// Half angle of the field of view about the nose: pi (all round) when normal, narrowing in proportion to the
        /// strain through the grey-out down to MinVisionHalfAngleRad, and 0 from black-out on.
        /// </summary>
        public double VisionHalfAngleRad
        {
            get
            {
                if (Stage == GStage.Normal) return System.Math.PI;
                if (Stage != GStage.GreyOut) return 0.0;
                double f = (Strain - _c.GreyOutStrain) / (_c.BlackOutStrain - _c.GreyOutStrain);
                if (f < 0.0) f = 0.0;
                if (f > 1.0) f = 1.0;
                return System.Math.PI - (System.Math.PI - _c.MinVisionHalfAngleRad) * f;
            }
        }

        /// <summary>Whether something at relativeNed (from the pilot) is inside the field of view about noseNed.</summary>
        public bool Sees(Vec3 noseNed, Vec3 relativeNed)
        {
            double half = VisionHalfAngleRad;
            if (half <= 0.0) return false;
            if (half >= System.Math.PI) return true;
            double rn = relativeNed.Length * noseNed.Length;
            if (rn < 1e-12) return true; // same place: nothing to turn the head to
            double cos = Vec3.Dot(noseNed, relativeNed) / rn;
            if (cos > 1.0) cos = 1.0;
            if (cos < -1.0) cos = -1.0;
            return System.Math.Acos(cos) <= half;
        }

        public void Update(double nz, double dt)
        {
            if (dt <= 0.0) return;
            double rate = (nz - _lastNz) / dt;
            if (rate > _c.OnsetMaxGPerSecond) rate = _c.OnsetMaxGPerSecond;
            _lastNz = nz;

            if (Stage == GStage.GLoc)
            {
                if (nz < _c.StrainStartG) _glocTime += dt;
                if (_glocTime <= _c.GlocSeconds + 1e-9) return;
                Strain = _c.BlackOutStrain + 1e-9; // wakes up still unable to see, then recovers
                Stage = GStage.BlackOut;
            }

            if (nz > _c.StrainStartG) Strain += _c.StrainPerGSecond * (nz - _c.StrainStartG) * dt;
            else if (nz < _c.StrainStartG) Strain -= _c.RecoveryPerSecond * dt;
            if (nz > _c.StrainStartG - _c.OnsetBandG && rate > _c.OnsetFreeGPerSecond)
                Strain += _c.OnsetStrainPerG * (rate - _c.OnsetFreeGPerSecond) * dt;
            if (Strain < 0.0) Strain = 0.0;

            if (Strain >= _c.GlocStrain)
            {
                Stage = GStage.GLoc;
                _glocTime = 0.0;
                _alocLeft = 0.0;
                _alocArmed = false;
                return;
            }
            if (Strain < _c.BlackOutStrain) _alocArmed = true;
            if (Stage == GStage.ALoc)
            {
                _alocLeft -= dt;
                if (_alocLeft > 1e-9) return;
                _alocLeft = 0.0;
            }
            else if (_alocArmed && Strain >= _c.AlocStrain)
            {
                Stage = GStage.ALoc;
                _alocArmed = false;
                _alocLeft = _c.AlocMinS + (_c.AlocMaxS - _c.AlocMinS) * _random.NextDouble();
                return;
            }
            Stage = StageFor(Strain);
        }

        public void Reset()
        {
            Strain = 0.0;
            _lastNz = 1.0;
            _glocTime = 0.0;
            _alocLeft = 0.0;
            _alocArmed = true;
            _random = new SeededRandom(_seed);
            Stage = GStage.Normal;
        }

        // Stage from the strain alone (A-LOC is an event, not a strain band).
        private GStage StageFor(double strain)
        {
            if (strain >= _c.BlackOutStrain) return GStage.BlackOut;
            if (strain >= _c.GreyOutStrain) return GStage.GreyOut;
            return GStage.Normal;
        }
    }
}
