using FlightCore.Aircraft;
using FlightCore.Atmosphere;
using FlightCore.Math;

namespace FlightCore.Dynamics
{
    /// <summary>Derived quantities for display and CSV. Angles in rad, speeds in m/s, SI.</summary>
    public struct FlightOutputs
    {
        /// <summary>True airspeed = |VelocityBody| (no wind).</summary>
        public double Tas;
        /// <summary>
        /// Calibrated airspeed from impact pressure, subsonic compressible formula only (valid for Mach below 1):
        /// qc = p ((1 + 0.2 M^2)^3.5 - 1); CAS = a0 sqrt(5 ((qc/p0 + 1)^(2/7) - 1)), sea-level ISA a0 and p0.
        /// </summary>
        public double Cas;
        /// <summary>Mach = Tas / local speed of sound.</summary>
        public double Mach;
        /// <summary>Altitude above the reference level = -PositionNed.Z.</summary>
        public double AltitudeM;
        /// <summary>Angle of attack = atan2(w, u).</summary>
        public double AlphaRad;
        /// <summary>Sideslip = asin(clamp(v / Tas, -1, 1)); 0 when Tas is about 0.</summary>
        public double BetaRad;
        /// <summary>
        /// Load factor = -(sum of aero and engine force along body Z) / (m g) at the CG; 1 in trimmed level flight.
        /// Gravity is not included.
        /// </summary>
        public double LoadFactorG;
        /// <summary>Engine thrust at the current state (sum of F16Engine forces along body X), N.</summary>
        public double ThrustN;
        /// <summary>Euler roll (from Quat.ToEuler).</summary>
        public double Phi;
        /// <summary>Euler pitch (from Quat.ToEuler).</summary>
        public double Theta;
        /// <summary>Euler yaw (from Quat.ToEuler).</summary>
        public double Psi;
    }

    /// <summary>Fixed-step (0.01 s) RK4 simulation of one aircraft.</summary>
    public class Simulation
    {
        public const double Dt = 0.01;

        private const double SeaLevelSoundSpeed = 340.294; // m/s, ISA
        private const double SeaLevelPressure = 101325.0;  // Pa, ISA

        private readonly EquationsOfMotion _eom;
        private long _steps;
        private ControlInputs _lastControls; // default (all zero) before the first Step

        public AircraftState State { get; private set; }
        public double Time { get; private set; }
        public FlightFlags Flags { get; private set; }

        public Simulation(EquationsOfMotion eom, AircraftState initial)
        {
            _eom = eom;
            State = initial;
        }

        public void Step(in ControlInputs u)
        {
            FlightFlags flags;
            _lastControls = u;
            State = Rk4.Step(_eom, State, u, Dt, out flags);
            Flags = flags;
            _steps++;
            Time = _steps * Dt;
        }

        /// <summary>Re-evaluates the force models at the current state with the last applied controls (display path, not the hot path).</summary>
        public FlightOutputs Outputs()
        {
            return Outputs(_lastControls);
        }

        /// <summary>Same as Outputs() but evaluates the force models with the given controls (e.g. the t = 0 row, before any Step).</summary>
        public FlightOutputs Outputs(in ControlInputs controls)
        {
            AircraftState s = State;
            FlightOutputs o = new FlightOutputs();
            o.AltitudeM = -s.PositionNed.Z;
            AirData air = _eom.Atmosphere.At(o.AltitudeM);
            Vec3 v = s.VelocityBody;
            o.Tas = v.Length;
            o.Mach = air.SpeedOfSound > 0.0 ? o.Tas / air.SpeedOfSound : 0.0;
            o.AlphaRad = System.Math.Atan2(v.Z, v.X);
            if (o.Tas > 1e-9)
            {
                double sb = v.Y / o.Tas;
                if (sb > 1.0) sb = 1.0; else if (sb < -1.0) sb = -1.0;
                o.BetaRad = System.Math.Asin(sb);
            }
            o.Cas = CalibratedAirspeed(o.Mach, air.Pressure);

            var flags = new FlightFlags();
            double fz = 0.0, thrust = 0.0;
            foreach (IForceModel model in _eom.Models)
            {
                ForceMoment fm = model.Compute(s, controls, air, ref flags);
                fz += fm.Force.Z;
                if (model is F16Engine) thrust += fm.Force.X;
            }
            o.ThrustN = thrust;
            o.LoadFactorG = -fz / (_eom.Mass.MassKg * _eom.Gravity);

            var e = s.Attitude.ToEuler();
            o.Phi = e.phi;
            o.Theta = e.theta;
            o.Psi = e.psi;
            return o;
        }

        private static double CalibratedAirspeed(double mach, double pressure)
        {
            double qc = pressure * (System.Math.Pow(1.0 + 0.2 * mach * mach, 3.5) - 1.0);
            double r = System.Math.Pow(qc / SeaLevelPressure + 1.0, 2.0 / 7.0) - 1.0;
            return r > 0.0 ? SeaLevelSoundSpeed * System.Math.Sqrt(5.0 * r) : 0.0;
        }
    }

    /// <summary>
    /// The one place that assembles the F-16 model, so the model used for trim and the model that is flown are
    /// built the same way everywhere (headless runner, Unity session, tests).
    /// </summary>
    public static class SimulationFactory
    {
        /// <summary>F-16 equations of motion: book mass properties at xcg, F16Aero and F16Engine, standard g.</summary>
        public static EquationsOfMotion CreateF16Model(F16Data data, IAtmosphere atm, double xcg)
        {
            MassProperties m = MassProperties.F16(xcg);
            return new EquationsOfMotion(m, atm, new F16Aero(data, m), new F16Engine(data));
        }

        /// <summary>A Simulation of a freshly built CreateF16Model, starting from initial.</summary>
        public static Simulation CreateF16(F16Data data, IAtmosphere atm, double xcg, AircraftState initial)
        {
            return new Simulation(CreateF16Model(data, atm, xcg), initial);
        }
    }
}
