using FlightCore.Aircraft;
using FlightCore.Atmosphere;
using FlightCore.Dynamics;
using FlightCore.Math;
using Xunit;

namespace FlightCore.UnitTests
{
    public class EquationsOfMotionTests
    {
        private static AircraftState State(Vec3 vBody, Vec3 omega, Quat att, double altM)
        {
            var s = new AircraftState();
            s.VelocityBody = vBody;
            s.OmegaBody = omega;
            s.Attitude = att;
            s.PositionNed = new Vec3(10.0, -20.0, -altM);
            s.PowerLevel = 30.0;
            return s;
        }

        private static Vec3 Inertia(MassProperties m, Vec3 w)
        {
            return new Vec3(m.Ixx * w.X - m.Ixz * w.Z, m.Iyy * w.Y, -m.Ixz * w.X + m.Izz * w.Z);
        }

        private static void AssertFinite(Vec3 v)
        {
            Assert.True(double.IsFinite(v.X) && double.IsFinite(v.Y) && double.IsFinite(v.Z), v.ToString());
        }

        [Fact]
        public void Free_fall_without_aero()
        {
            var m = MassProperties.F16(0.35);
            var eom = new EquationsOfMotion(m, new Isa1976());
            var att = Quat.FromEuler(0.3, -0.7, 2.0);
            var v = new Vec3(120.0, -5.0, 8.0);
            var w = new Vec3(0.2, -0.1, 0.3);
            var s = State(v, w, att, 3000.0);
            FlightFlags f;
            StateDerivative d = eom.Evaluate(s, new ControlInputs(), out f);
            // Earth-frame acceleration = R (vdot_body + omega x v_body).
            Vec3 aEarth = att.RotateBodyToEarth(d.VelocityBodyDot + Vec3.Cross(w, v));
            Assert.Equal(0.0, aEarth.X, 10);
            Assert.Equal(0.0, aEarth.Y, 10);
            Assert.Equal(EquationsOfMotion.StandardGravity, aEarth.Z, 10);
            Assert.Equal(9.80665, EquationsOfMotion.StandardGravity);
            Assert.False(f.AtmosphereOutOfRange);
        }

        [Fact]
        public void Gravity_parameter_is_used()
        {
            var eom = new EquationsOfMotion(MassProperties.F16(0.35), new Isa1976(), 1.62);
            var s = State(new Vec3(0, 0, 0), new Vec3(0, 0, 0), Quat.Identity, 100.0);
            FlightFlags f;
            Assert.Equal(1.62, eom.Evaluate(s, new ControlInputs(), out f).VelocityBodyDot.Z, 12);
            Assert.Equal(1.62, eom.Gravity);
        }

        [Fact]
        public void Kinematics_position_and_attitude_rates()
        {
            var eom = new EquationsOfMotion(MassProperties.F16(0.35), new Isa1976());
            var att = Quat.FromEuler(-0.4, 0.2, 1.1);
            var v = new Vec3(150.0, 3.0, -4.0);
            var w = new Vec3(0.5, 0.1, -0.2);
            FlightFlags f;
            StateDerivative d = eom.Evaluate(State(v, w, att, 1000.0), new ControlInputs(), out f);
            Vec3 pe = att.RotateBodyToEarth(v);
            Assert.Equal(pe.X, d.PositionNedDot.X, 12);
            Assert.Equal(pe.Y, d.PositionNedDot.Y, 12);
            Assert.Equal(pe.Z, d.PositionNedDot.Z, 12);
            Quat qd = Quat.Derivative(att, w);
            Assert.Equal(qd.W, d.AttitudeDot.W, 14);
            Assert.Equal(qd.X, d.AttitudeDot.X, 14);
            Assert.Equal(qd.Y, d.AttitudeDot.Y, 14);
            Assert.Equal(qd.Z, d.AttitudeDot.Z, 14);
            Assert.Equal(0.0, d.PowerLevelDot); // no engine model: power level is not driven
        }

        [Fact]
        public void Torque_free_rotation_conserves_angular_momentum()
        {
            var m = MassProperties.F16(0.35);
            var eom = new EquationsOfMotion(m, new Isa1976());
            var w = new Vec3(0.7, -0.8, 0.9);
            FlightFlags f;
            StateDerivative d = eom.Evaluate(State(new Vec3(100, 0, 0), w, Quat.Identity, 1000.0), new ControlInputs(), out f);
            // Body-frame d/dt of H = I w + h (h engine, along body x) plus w x H must vanish (Euler with rotor).
            var h = new Vec3(m.EngineAngularMomentum, 0.0, 0.0);
            Vec3 hTot = Inertia(m, w) + h;
            Vec3 gyro = Vec3.Cross(w, hTot);
            Vec3 residual = Inertia(m, d.OmegaBodyDot) + gyro;
            Assert.True(residual.Length <= 1e-12 * gyro.Length, "residual " + residual + " vs " + gyro);
            // Rotational kinetic energy 1/2 w.I.w is also conserved: w . I wdot = 0.
            double eDot = Vec3.Dot(w, Inertia(m, d.OmegaBodyDot));
            Assert.True(System.Math.Abs(eDot) <= 1e-12 * gyro.Length * w.Length, "eDot " + eDot);
        }

        [Fact]
        public void Engine_gyroscopic_term_matches_book_form()
        {
            // With aero off, P' = c4 he Q + ..., Q' = -c7 he R + ..., R' = c9 he Q + ...; isolate he by differencing.
            var m = MassProperties.F16(0.35);
            var m0 = MassProperties.F16(0.35);
            m0.EngineAngularMomentum = 0.0;
            var w = new Vec3(0.3, -0.5, 0.4);
            var s = State(new Vec3(100, 0, 0), w, Quat.Identity, 1000.0);
            FlightFlags f;
            Vec3 a = new EquationsOfMotion(m, new Isa1976()).Evaluate(s, new ControlInputs(), out f).OmegaBodyDot;
            Vec3 b = new EquationsOfMotion(m0, new Isa1976()).Evaluate(s, new ControlInputs(), out f).OmegaBodyDot;
            double gamma = m.Ixx * m.Izz - m.Ixz * m.Ixz;
            double he = m.EngineAngularMomentum;
            Assert.Equal(m.Ixz / gamma * he * w.Y, a.X - b.X, 12);
            Assert.Equal(-he * w.Z / m.Iyy, a.Y - b.Y, 12);
            Assert.Equal(m.Ixx / gamma * he * w.Y, a.Z - b.Z, 12);
        }

        [Fact]
        public void Zero_airspeed_does_not_produce_NaN()
        {
            F16Data data = StevensLewisCheckCase.LoadData();
            var m = MassProperties.F16(0.35);
            var eom = new EquationsOfMotion(m, new Isa1976(), new F16Aero(data, m), new F16Engine(data));
            var s = State(new Vec3(0, 0, 0), new Vec3(0.1, 0.2, -0.3), Quat.FromEuler(0.1, 0.2, 0.3), 500.0);
            var u = new ControlInputs { Throttle = 0.5, ElevatorRad = 0.1, AileronRad = 0.05, RudderRad = -0.05 };
            FlightFlags f;
            StateDerivative d = eom.Evaluate(s, u, out f);
            AssertFinite(d.PositionNedDot);
            AssertFinite(d.VelocityBodyDot);
            AssertFinite(d.OmegaBodyDot);
            Quat q = d.AttitudeDot;
            Assert.True(double.IsFinite(q.W) && double.IsFinite(q.X) && double.IsFinite(q.Y) && double.IsFinite(q.Z));
            Assert.True(double.IsFinite(d.PowerLevelDot));
            Assert.True(d.VelocityBodyDot.X > 0.0); // static thrust pushes forward
        }

        [Fact]
        public void Atmosphere_out_of_range_is_flagged()
        {
            var eom = new EquationsOfMotion(MassProperties.F16(0.35), new Isa1976());
            FlightFlags f;
            eom.Evaluate(State(new Vec3(100, 0, 0), new Vec3(0, 0, 0), Quat.Identity, 25000.0), new ControlInputs(), out f);
            Assert.True(f.AtmosphereOutOfRange);
            eom.Evaluate(State(new Vec3(100, 0, 0), new Vec3(0, 0, 0), Quat.Identity, 5000.0), new ControlInputs(), out f);
            Assert.False(f.AtmosphereOutOfRange);
        }

        [Fact]
        public void Forces_from_models_are_summed_and_divided_by_mass()
        {
            var m = MassProperties.F16(0.35);
            var eom = new EquationsOfMotion(m, new Isa1976(), 0.0, new ConstantForce(new Vec3(1000, 2000, -3000)),
                                            new ConstantForce(new Vec3(1000, 0, 0)));
            FlightFlags f;
            StateDerivative d = eom.Evaluate(State(new Vec3(0, 0, 0), new Vec3(0, 0, 0), Quat.Identity, 100.0), new ControlInputs(), out f);
            Assert.Equal(2000.0 / m.MassKg, d.VelocityBodyDot.X, 12);
            Assert.Equal(2000.0 / m.MassKg, d.VelocityBodyDot.Y, 12);
            Assert.Equal(-3000.0 / m.MassKg, d.VelocityBodyDot.Z, 12);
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
    }
}
