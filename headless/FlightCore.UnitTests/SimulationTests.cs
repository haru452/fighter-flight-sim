using FlightCore.Aircraft;
using FlightCore.Atmosphere;
using FlightCore.Dynamics;
using FlightCore.Math;
using Xunit;

namespace FlightCore.UnitTests
{
    public class SimulationTests
    {
        private static readonly IAtmosphere Atm = new Isa1976();

        // F-16 inertia without the engine gyro term, so a free body spins torque-free about a principal axis.
        private static MassProperties NoGyro()
        {
            MassProperties m = MassProperties.F16(0.35);
            m.EngineAngularMomentum = 0.0;
            return m;
        }

        private sealed class ConstantForce : IForceModel
        {
            private readonly Vec3 _f;
            public ConstantForce(Vec3 f) { _f = f; }
            public ForceMoment Compute(in AircraftState s, in ControlInputs u, in AirData air, ref FlightFlags flags)
            {
                ForceMoment fm;
                fm.Force = _f;
                fm.Moment = new Vec3(0, 0, 0);
                return fm;
            }
        }

        // Force-free rigid body; earth-frame motion is exactly ballistic, the body-frame motion is not polynomial.
        private static AircraftState Throw(Quat q0, Vec3 omega, Vec3 vEarth)
        {
            var s = new AircraftState();
            s.Attitude = q0;
            s.OmegaBody = omega;
            s.VelocityBody = q0.RotateEarthToBody(vEarth);
            s.PositionNed = new Vec3(0, 0, -1000.0);
            return s;
        }

        private static double BallisticError(double dt, int n)
        {
            var eom = new EquationsOfMotion(NoGyro(), Atm);
            Vec3 ve0 = new Vec3(30.0, 0.0, -60.0);
            AircraftState s = Throw(Quat.FromEuler(0.3, 0.2, 0.1), new Vec3(0, 1.0, 0), ve0);
            Vec3 p0 = s.PositionNed;
            var u = new ControlInputs();
            FlightFlags f;
            for (int i = 0; i < n; i++) s = Rk4.Step(eom, s, u, dt, out f);
            double t = n * dt, g = eom.Gravity;
            Vec3 exact = p0 + ve0 * t + new Vec3(0, 0, 0.5 * g * t * t);
            return (s.PositionNed - exact).Length;
        }

        [Fact]
        public void Rk4_fourth_order_on_ballistic_case()
        {
            double e1 = BallisticError(0.4, 5);   // T = 2 s
            double e2 = BallisticError(0.2, 10);
            double ratio = e1 / e2;
            System.Console.WriteLine("RK4 ratio = " + ratio);
            Assert.True(e1 > 1e-9, "error should be measurable: " + e1);
            Assert.InRange(ratio, 12.0, 20.0);
        }

        [Fact]
        public void Quaternion_norm_stays_unit_for_one_hour()
        {
            var eom = new EquationsOfMotion(NoGyro(), Atm, 0.0);
            var s = new AircraftState();
            s.Attitude = Quat.FromEuler(0.1, 0.2, 0.3);
            s.OmegaBody = new Vec3(0.7, 1.1, -0.5);
            var sim = new Simulation(eom, s);
            var u = new ControlInputs();
            for (int i = 0; i < 360000; i++) sim.Step(u);
            Quat q = sim.State.Attitude;
            double n = System.Math.Sqrt(q.W * q.W + q.X * q.X + q.Y * q.Y + q.Z * q.Z);
            Assert.True(System.Math.Abs(n - 1.0) < 1e-9, "norm error " + (n - 1.0));
            Assert.Equal(3600.0, sim.Time, 6);
            // the attitude actually moved
            Assert.True(System.Math.Abs(q.W - s.Attitude.W) + System.Math.Abs(q.X - s.Attitude.X) > 1e-3);
        }

        [Fact]
        public void Body_rate_about_y_composes_on_the_right_of_the_initial_attitude()
        {
            var eom = new EquationsOfMotion(NoGyro(), Atm, 0.0);
            Quat q0 = Quat.FromEuler(0.4, -0.3, 1.2);
            double w = 0.8, t = 1.0;
            AircraftState s = Throw(q0, new Vec3(0, w, 0), new Vec3(0, 0, 0));
            var u = new ControlInputs();
            FlightFlags f;
            for (int i = 0; i < 100; i++) s = Rk4.Step(eom, s, u, 0.01, out f);
            Quat expected = q0 * new Quat(System.Math.Cos(w * t / 2), 0, System.Math.Sin(w * t / 2), 0);
            Quat q = s.Attitude;
            Assert.Equal(expected.W, q.W, 9);
            Assert.Equal(expected.X, q.X, 9);
            Assert.Equal(expected.Y, q.Y, 9);
            Assert.Equal(expected.Z, q.Z, 9);
        }

        [Fact]
        public void Outputs_load_factor_is_1_in_level_flight()
        {
            MassProperties m = MassProperties.F16(0.35);
            double g = EquationsOfMotion.StandardGravity;
            var eom = new EquationsOfMotion(m, Atm, new ConstantForce(new Vec3(0, 0, -m.MassKg * g)));
            var s = new AircraftState();
            s.Attitude = Quat.Identity;
            s.VelocityBody = new Vec3(150.0, 0, 0);
            s.PositionNed = new Vec3(0, 0, -3000.0);
            var sim = new Simulation(eom, s);
            FlightOutputs o = sim.Outputs();
            Assert.Equal(1.0, o.LoadFactorG, 9);
            Assert.Equal(150.0, o.Tas, 9);
            Assert.Equal(3000.0, o.AltitudeM, 9);
            Assert.Equal(0.0, o.AlphaRad, 9);
            Assert.Equal(0.0, o.BetaRad, 9);
            Assert.Equal(0.0, o.ThrustN, 9);
            Assert.True(o.Cas > 0.0 && o.Cas < o.Tas);
            sim.Step(new ControlInputs());
            Assert.Equal(0.01, sim.Time, 12);
        }

        [Fact]
        public void Outputs_load_factor_uses_last_applied_controls()
        {
            var data = StevensLewisCheckCase.LoadData();
            var s = new AircraftState();
            s.Attitude = Quat.Identity;
            s.VelocityBody = new Vec3(200.0, 0, 10.0);
            s.PositionNed = new Vec3(0, 0, -3000.0);
            s.PowerLevel = 50.0;
            Simulation sim = SimulationFactory.CreateF16(data, Atm, 0.35, s);
            var u = new ControlInputs { Throttle = 0.5, ElevatorRad = -0.3 };
            sim.Step(u);
            double withElevator = sim.Outputs().LoadFactorG;

            MassProperties m = MassProperties.F16(0.35);
            var aero = new F16Aero(data, m);
            AircraftState st = sim.State;
            AirData air = Atm.At(-st.PositionNed.Z);
            var flags = new FlightFlags();
            double fzApplied = aero.Compute(st, u, air, ref flags).Force.Z;
            double fzZero = aero.Compute(st, new ControlInputs { Throttle = 0.5 }, air, ref flags).Force.Z;
            double g = EquationsOfMotion.StandardGravity;
            Assert.Equal(-fzApplied / (m.MassKg * g), withElevator, 9);
            Assert.True(System.Math.Abs(fzApplied - fzZero) > 1.0);
            Assert.True(System.Math.Abs(withElevator - (-fzZero / (m.MassKg * g))) > 1e-6);
        }

        [Fact]
        public void Cas_equals_tas_at_sea_level_low_speed()
        {
            var eom = new EquationsOfMotion(NoGyro(), Atm);
            var s = new AircraftState();
            s.Attitude = Quat.Identity;
            s.VelocityBody = new Vec3(20.0, 0, 0);
            var o = new Simulation(eom, s).Outputs();
            Assert.Equal(20.0, o.Cas, 1);
        }

        [Fact]
        public void Factory_creates_f16_with_engine_thrust_in_outputs()
        {
            var s = new AircraftState();
            s.Attitude = Quat.Identity;
            s.VelocityBody = new Vec3(150.0, 0, 0);
            s.PositionNed = new Vec3(0, 0, -3000.0);
            s.PowerLevel = 50.0;
            Simulation sim = SimulationFactory.CreateF16(StevensLewisCheckCase.LoadData(), Atm, 0.35, s);
            FlightOutputs o = sim.Outputs();
            Assert.True(o.ThrustN > 0.0);
            sim.Step(new ControlInputs { Throttle = 0.5 });
            Assert.False(double.IsNaN(sim.State.VelocityBody.X));
        }
    }
}
