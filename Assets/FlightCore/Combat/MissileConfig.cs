namespace FlightCore.Combat
{
    /// <summary>
    /// A fictional short-range air-to-air missile (weapons test design 5.3). It does not copy any real missile;
    /// the numbers are representative textbook values chosen so the realistic behaviour comes out of the physics:
    /// <list type="bullet">
    /// <item>Size and mass: a 127 mm (5 in) class airframe, 86 kg at launch, 59 kg burnt out (27 kg propellant), the
    /// size class used in the worked examples of E. L. Fleeman, Tactical Missile Design, 2nd ed., AIAA 2006.</item>
    /// <item>Motor: boost 22 kN for 2 s, then sustain 4.9 kN for 4 s; total impulse 63.6 kN s, i.e. a specific impulse
    /// of about 240 s for 27 kg of propellant (Fleeman: solid rockets roughly 220-260 s).</item>
    /// <item>Zero-lift drag coefficient (on the body cross-section) against Mach with the transonic rise (Fleeman's
    /// typical body-tail drag curves, about 0.35 subsonic, peak near Mach 1.1-1.2, falling supersonic).</item>
    /// <item>Lift: normal-force coefficient up to 12 (on the cross-section, fins included, at the trim alpha limit) and
    /// induced drag K CL^2 with K 0.02, so a hard turn costs much speed; structural limit 35 G.</item>
    /// <item>Guidance (P. Zarchan, Tactical and Strategic Missile Guidance, 6th ed., AIAA 2012): proportional navigation,
    /// navigation constant 4, first-order flight-control lag 0.2 s; seeker gimbal +-40 deg, track rate 30 deg/s.</item>
    /// <item>Proximity fuze 10 m: kill probability 0.9 within 3 m, falling linearly to 0 at 10 m; armed after 0.5 s.</item>
    /// </list>
    /// All fields can be changed per instance (the tests switch the lag or the limits off for textbook cases).
    /// </summary>
    [System.Serializable]
    public sealed class MissileConfig
    {
        public double LaunchMassKg = 86.0;
        public double BurnoutMassKg = 59.0;
        public double ReferenceAreaM2 = System.Math.PI * 0.0635 * 0.0635;

        /// <summary>Thrust against time, piecewise linear (repeated times make steps); zero after the last point.</summary>
        public double[] ThrustTimeS = { 0.0, 2.0, 2.0, 6.0, 6.0 };
        public double[] ThrustN = { 22000.0, 22000.0, 4900.0, 4900.0, 0.0 };

        /// <summary>Zero-lift drag coefficient against Mach, linear in between, end values outside.</summary>
        public double[] DragMach = { 0.0, 0.8, 1.0, 1.2, 1.5, 2.0, 3.0, 4.0 };
        public double[] DragCd0 = { 0.35, 0.37, 0.60, 0.70, 0.62, 0.52, 0.42, 0.36 };
        public double InducedDragK = 0.02;
        public double MaxLiftCoeff = 12.0;
        public double MaxG = 35.0;
        /// <summary>Flight-control lag time constant; 0 = no lag.</summary>
        public double LagTauS = 0.2;

        public double SeekerGimbalRad = 40.0 * System.Math.PI / 180.0;
        public double SeekerRateRadPerS = 30.0 * System.Math.PI / 180.0;
        public double LockRangeM = 8000.0;
        public double NavConstant = 4.0;

        /// <summary>
        /// Infrared seeker (flare design): it tracks the intensity-weighted centre of what is inside its narrow field
        /// of view (half angle), and its line-of-sight measurement carries angle noise (standard deviation per step,
        /// on two axes) smoothed by a first-order lag. Fictional values; 0 noise gives the noiseless seeker.
        /// </summary>
        public double SeekerFovRad = 2.5 * System.Math.PI / 180.0;
        public double SeekerNoiseRad = 0.002;
        public double SeekerNoiseTauS = 0.1;
        /// <summary>
        /// Flare rejection: the seeker remembers the speed of what it tracks (smoothed, SeekerSpeedTauS) and stops
        /// counting, for good, a source that stays slower than that by more than SeekerRejectDeltaMps for
        /// SeekerRejectDelayS. A flare slows down after it is dropped; the aircraft does not. Fictional values.
        /// </summary>
        public double SeekerSpeedTauS = 1.0;
        public double SeekerRejectDeltaMps = 25.0;
        public double SeekerRejectDelayS = 0.05;
        /// <summary>Target brightness by aspect and the flares (see IrConfig).</summary>
        public IrConfig Ir = new IrConfig();

        public double FuzeRadiusM = 10.0;
        public double FuzeInnerM = 3.0;
        public double FuzeInnerPk = 0.9;
        public double ArmTimeS = 0.5;

        public double MaxFlightS = 30.0;
        public double MinSpeedMps = 150.0;
        /// <summary>Launch point ahead of the shooter's centre of gravity, along the nose.</summary>
        public double LaunchAheadM = 10.0;
    }
}
