namespace FlightCore.Pilot
{
    /// <summary>
    /// Numbers of the pilot G model (<see cref="GTolerance"/>). The defaults give the agreed rough timeline for a
    /// trained fighter pilot with a G-suit: 7 G can be held without dimming; at 9 G the strain grows
    /// 0.15 x (9 - 8.33) = 0.1 per second, so grey-out comes at 10 s (1.0), black-out at 18 s (1.8), A-LOC at 20 s
    /// (2.0) and G-LOC at 25 s (2.5); at 10 G it grows 0.25 per second, so grey-out comes at 4 s. Rough public
    /// figures chosen for those behaviours, not a model of a real person.
    /// </summary>
    public sealed class GToleranceConfig
    {
        /// <summary>Load factor above which the strain grows (below it, it recovers).</summary>
        public double StrainStartG { get; set; } = 25.0 / 3.0;
        /// <summary>Strain per second per G above <see cref="StrainStartG"/>.</summary>
        public double StrainPerGSecond { get; set; } = 0.15;
        /// <summary>Extra strain per G of load-factor rise faster than OnsetFreeGPerSecond (rapid onset leaves no time for the reflex).</summary>
        public double OnsetStrainPerG { get; set; } = 0.2;
        public double OnsetFreeGPerSecond { get; set; } = 1.0;
        /// <summary>Onset rate cap (about the fastest centrifuge onset), so a one-step jump in G is not a huge spike.</summary>
        public double OnsetMaxGPerSecond { get; set; } = 6.0;
        /// <summary>The onset term counts only above StrainStartG minus this.</summary>
        public double OnsetBandG { get; set; } = 2.0;
        /// <summary>Strain recovered per second below <see cref="StrainStartG"/>.</summary>
        public double RecoveryPerSecond { get; set; } = 0.5;
        public double GreyOutStrain { get; set; } = 1.0;
        public double BlackOutStrain { get; set; } = 1.8;
        public double AlocStrain { get; set; } = 2.0;
        public double GlocStrain { get; set; } = 2.5;
        /// <summary>A-LOC length: uniform between these (seeded).</summary>
        public double AlocMinS { get; set; } = 1.0;
        public double AlocMaxS { get; set; } = 3.0;
        /// <summary>Time unconscious after a G-LOC (about 12 s absolute plus some relative incapacitation, Whinnery and Whinnery 1990), counted below StrainStartG.</summary>
        public double GlocSeconds { get; set; } = 15.0;
        /// <summary>Half angle of vision at the deepest grey-out (it narrows from all round to this).</summary>
        public double MinVisionHalfAngleRad { get; set; } = 20.0 * System.Math.PI / 180.0;
    }
}
