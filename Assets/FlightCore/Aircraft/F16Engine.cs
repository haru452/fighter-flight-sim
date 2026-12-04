using FlightCore.Atmosphere;
using FlightCore.Dynamics;
using FlightCore.Math;

namespace FlightCore.Aircraft
{
    /// <summary>
    /// F-16 F100 engine (Stevens and Lewis, Appendix A: TGEAR, PDOT, RTAU, THRUST).
    /// Thrust acts along body +x through the cg, so the moment is zero. The power-level lag
    /// (AircraftState.PowerLevel, 0..100) is integrated by EquationsOfMotion via PowerLevelRate.
    /// Thrust tables: x = altitude [ft] 0..50,000, y = Mach 0..1. Outside the tables the edge value is
    /// used (the book extrapolates) and FlightFlags.EngineOutOfRange is set; a power level outside 0..100
    /// is clamped for the thrust blend and flagged the same way. Altitude below 0 is outside the thrust tables
    /// too, so it sets EngineOutOfRange here (the atmosphere also clamps it and sets AtmosphereOutOfRange).
    /// Thrust table clamping is not reported as AeroOutOfRange.
    /// </summary>
    public class F16Engine : IForceModel
    {
        private readonly F16Data _d;

        public F16Engine(F16Data data)
        {
            _d = data;
        }

        /// <summary>TGEAR: throttle 0..1 (clamped, NaN -> 0) to commanded power 0..100; afterburner above 0.77.</summary>
        public static double CommandedPower(double throttle)
        {
            double t = Clamp01(throttle);
            return t <= 0.77 ? 64.94 * t : 217.38 * t - 117.38;
        }

        /// <summary>PDOT: d(power level)/dt [1/s] for the current power level and throttle (0..1).</summary>
        public static double PowerLevelRate(double powerLevel, double throttle)
        {
            double cmd = CommandedPower(throttle);
            double target, invTau;
            if (cmd >= 50.0)
            {
                if (powerLevel >= 50.0) { target = cmd; invTau = 5.0; }
                else { target = 60.0; invTau = Rtau(target - powerLevel); }
            }
            else
            {
                if (powerLevel >= 50.0) { target = 40.0; invTau = 5.0; }
                else { target = cmd; invTau = Rtau(target - powerLevel); }
            }
            return invTau * (target - powerLevel);
        }

        /// <summary>RTAU: reciprocal time constant [1/s] for a power difference dp.</summary>
        public static double Rtau(double dp)
        {
            if (dp <= 25.0) return 1.0;
            if (dp >= 50.0) return 0.1;
            return 1.9 - 0.036 * dp;
        }

        /// <summary>THRUST [lbf] for power level 0..100, altitude [ft] and Mach; clamped is true on any clamp.</summary>
        public double ThrustLbf(double powerLevel, double altitudeFt, double mach, out bool clamped)
        {
            bool c1, c2;
            double pow = powerLevel;
            bool pc = false;
            if (!(pow >= 0.0)) { pow = 0.0; pc = true; }   // also catches NaN
            else if (pow > 100.0) { pow = 100.0; pc = true; }

            double tmil = _d.ThrustMil.Eval(altitudeFt, mach, out c1);
            double thrust;
            if (pow < 50.0)
            {
                double tidl = _d.ThrustIdle.Eval(altitudeFt, mach, out c2);
                thrust = tidl + (tmil - tidl) * pow * 0.02;
            }
            else
            {
                double tmax = _d.ThrustMax.Eval(altitudeFt, mach, out c2);
                thrust = tmil + (tmax - tmil) * (pow - 50.0) * 0.02;
            }
            clamped = c1 || c2 || pc;
            return thrust;
        }

        public ForceMoment Compute(in AircraftState s, in ControlInputs u, in AirData air, ref FlightFlags flags)
        {
            double altFt = -s.PositionNed.Z / Units.FtToM;
            double vt = s.VelocityBody.Length;
            double mach = air.SpeedOfSound > 0.0 ? vt / air.SpeedOfSound : 0.0;
            bool clamped;
            double t = ThrustLbf(s.PowerLevel, altFt, mach, out clamped);
            if (clamped) flags.EngineOutOfRange = true;

            ForceMoment fm;
            fm.Force = new Vec3(t * Units.LbfToN, 0.0, 0.0);
            fm.Moment = new Vec3(0.0, 0.0, 0.0);
            return fm;
        }

        private static double Clamp01(double v)
        {
            if (!(v > 0.0)) return 0.0;
            return v > 1.0 ? 1.0 : v;
        }
    }
}
