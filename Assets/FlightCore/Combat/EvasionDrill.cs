using System.Collections.Generic;
using FlightCore.Atmosphere;
using FlightCore.Dynamics;
using FlightCore.Math;

namespace FlightCore.Combat
{
    public struct EvasionResult
    {
        public double ClosestM;
        public bool Decoyed;
        public MissileStatus Status;
    }

    /// <summary>
    /// A fixed engagement for checking evasion (flare design, tests and the flare timing report). No F-16: the
    /// target is a point at 3000 m flying north at 150 m/s, level, that can break into a steady 4 G level turn to the
    /// right (horizontal acceleration sqrt(4^2 - 1) g, banked accordingly) and press its flare button once (two
    /// pairs, 0.3 s apart). The missile
    /// (standard MissileConfig unless given) is launched at 250 m/s straight at the target from 4 km behind it
    /// (rear) or 4 km ahead of it (head-on); 4 km leaves time for flares dropped early to burn out first. The break and the flares start when the time to go (range over
    /// closing speed) first falls to the given value; a negative value means never.
    /// </summary>
    public static class EvasionDrill
    {
        public const double G0 = MissileDynamics.G0;
        public const double MissM = 3.0;
        private const double Dt = 0.01;
        private const double TargetSpeedMps = 150.0;
        private const double BreakG = 4.0;
        public const double FlareHoldS = 0.01; // one press: two pairs 0.3 s apart
        public const double LaunchRangeM = 4000.0;
        private static readonly IAtmosphere Atm = new Isa1976();

        public static EvasionResult Run(bool headOn, double breakTgoS, double flareTgoS, ulong seed,
                                        MissileConfig config = null)
        {
            MissileConfig c = config ?? new MissileConfig();
            Vec3 tp = new Vec3(0.0, 0.0, -3000.0), tv = new Vec3(TargetSpeedMps, 0.0, 0.0);
            Vec3 mp = new Vec3(headOn ? LaunchRangeM : -LaunchRangeM, 0.0, -3000.0);
            Vec3 mv = (tp - mp) / (tp - mp).Length * 250.0;
            var m = new Missile(c, new MissileState { PositionNed = mp, VelocityNed = mv, MassKg = c.LaunchMassKg },
                                true, seed);
            var flares = new FlareDispenser(c.Ir, seed);
            var decoys = new List<IrSource>();
            bool breaking = false;
            double flareStart = -1.0, t = 0.0;
            double bank = System.Math.Acos(1.0 / BreakG);
            for (int i = 0; i < 4000 && m.Status == MissileStatus.Flying; i++)
            {
                Vec3 rel = tp - m.State.PositionNed, relVel = tv - m.State.VelocityNed;
                double r = rel.Length, closing = -Vec3.Dot(rel, relVel) / r;
                double tgo = closing > 1.0 ? r / closing : double.MaxValue;
                if (breakTgoS >= 0.0 && tgo <= breakTgoS) breaking = true;
                if (flareTgoS >= 0.0 && tgo <= flareTgoS && flareStart < 0.0) flareStart = t;
                bool flaring = flareStart >= 0.0 && t - flareStart < FlareHoldS - 1e-9;
                t += Dt;

                Vec3 before = tp;
                if (breaking)
                {
                    Vec3 right = new Vec3(-tv.Y, tv.X, 0.0) / tv.Length;
                    tv = tv + right * (System.Math.Sqrt(BreakG * BreakG - 1.0) * G0 * Dt);
                    tv = tv / tv.Length * TargetSpeedMps;
                }
                tp = tp + tv * Dt;

                var aircraft = new AircraftState
                {
                    PositionNed = tp, VelocityBody = new Vec3(TargetSpeedMps, 0.0, 0.0),
                    Attitude = Quat.FromEuler(breaking ? bank : 0.0, 0.0, System.Math.Atan2(tv.Y, tv.X))
                };
                flares.Step(flaring, aircraft, G0, Dt);
                decoys.Clear();
                foreach (Flare f in flares.Flares)
                    decoys.Add(new IrSource
                    {
                        PositionNed = f.PositionNed, VelocityNed = f.VelocityNed,
                        Intensity = Infrared.FlareIntensity(c.Ir, f), Id = f.Id
                    });
                m.Step(before, tp, tv, -tv, true, decoys, Atm, G0, Dt);
            }
            return new EvasionResult { ClosestM = m.ClosestM, Decoyed = m.WasDecoyed, Status = m.Status };
        }

        /// <summary>Fraction of seeds 1..seeds in which the target survives (the missile does not end in Hit).</summary>
        public static double SurvivalFraction(bool headOn, double breakTgoS, double flareTgoS, int seeds,
                                              MissileConfig config = null)
        {
            int survived = 0;
            for (int s = 1; s <= seeds; s++)
                if (Run(headOn, breakTgoS, flareTgoS, (ulong)s, config).Status != MissileStatus.Hit) survived++;
            return survived / (double)seeds;
        }

        /// <summary>Fraction of seeds 1..seeds whose closest approach is beyond MissM.</summary>
        public static double MissFraction(bool headOn, double breakTgoS, double flareTgoS, int seeds,
                                          MissileConfig config = null)
        {
            int misses = 0;
            for (int s = 1; s <= seeds; s++)
                if (Run(headOn, breakTgoS, flareTgoS, (ulong)s, config).ClosestM > MissM) misses++;
            return misses / (double)seeds;
        }
    }
}
