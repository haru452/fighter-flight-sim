using FlightCore.Atmosphere;
using FlightCore.Combat;
using FlightCore.Math;
using Xunit;

namespace FlightCore.UnitTests
{
    public class MissileDynamicsTests
    {
        private const double G0 = 9.80665;
        private const double Dt = 0.01;
        private static readonly IAtmosphere Atm = new Isa1976();

        private static MissileState Launch(double speed, double altitude, MissileConfig c)
        {
            return new MissileState
            {
                PositionNed = new Vec3(0, 0, -altitude), VelocityNed = new Vec3(speed, 0, 0), MassKg = c.LaunchMassKg
            };
        }

        // Flies with a fixed lateral acceleration command (along +east) from t0 to t1; returns the state at t1.
        private static MissileState Fly(MissileState s, MissileConfig c, double seconds, double lateralG = 0.0)
        {
            int n = (int)System.Math.Round(seconds / Dt);
            for (int i = 0; i < n; i++)
            {
                Vec3 v = s.VelocityNed / s.VelocityNed.Length;
                Vec3 east = Vec3.Cross(new Vec3(0, 0, 1), v); // horizontal, perpendicular to the velocity
                s = MissileDynamics.Step(s, east * (lateralG * G0), c, Atm, G0, Dt);
            }
            return s;
        }

        [Fact]
        public void Mass_drops_from_launch_to_burnout_mass()
        {
            var c = new MissileConfig();
            Assert.Equal(86.0, MissileDynamics.Mass(c, 0.0), 9);
            Assert.Equal(59.0, MissileDynamics.Mass(c, 20.0), 9);
            Assert.True(MissileDynamics.Mass(c, 1.0) < 86.0 && MissileDynamics.Mass(c, 1.0) > 59.0);
        }

        [Fact]
        public void Straight_flight_speeds_up_while_burning_then_slows()
        {
            var c = new MissileConfig();
            MissileState s = Launch(250.0, 3000.0, c);
            double burnout = c.ThrustTimeS[c.ThrustTimeS.Length - 1];
            double last = s.VelocityNed.Length;
            int n = (int)System.Math.Round(burnout / Dt);
            for (int i = 0; i < n; i++)
            {
                s = Fly(s, c, Dt);
                Assert.True(s.VelocityNed.Length > last - 1e-9, "slowed while burning at t " + s.TimeS);
                last = s.VelocityNed.Length;
            }
            double mach = last / Atm.At(-s.PositionNed.Z).SpeedOfSound;
            Assert.True(mach > 1.5, "burnout Mach " + mach);
            s = Fly(s, c, Dt); // the step that starts at the burnout time still has the last thrust value
            last = s.VelocityNed.Length;
            for (int i = 0; i < 1000; i++)
            {
                s = Fly(s, c, Dt);
                Assert.True(s.VelocityNed.Length < last, "sped up after burnout at t " + s.TimeS);
                last = s.VelocityNed.Length;
            }
        }

        [Fact]
        public void Drag_rises_near_mach_one()
        {
            var c = new MissileConfig();
            Assert.True(MissileDynamics.ZeroLiftDrag(c, 1.1) > 1.5 * MissileDynamics.ZeroLiftDrag(c, 0.7));
        }

        [Fact]
        public void Turning_loses_more_speed_than_flying_straight()
        {
            var c = new MissileConfig();
            MissileState burnout = Fly(Launch(250.0, 3000.0, c), c, 7.0);
            double straight = Fly(burnout, c, 3.0).VelocityNed.Length;
            double turning = Fly(burnout, c, 3.0, 20.0).VelocityNed.Length;
            Assert.True(turning < straight - 20.0, "turning " + turning + " m/s, straight " + straight + " m/s");
        }

        [Fact]
        public void Max_turn_scales_with_dynamic_pressure()
        {
            var c = new MissileConfig();
            MissileState low = Launch(300.0, 3000.0, c);
            MissileState high = Launch(300.0, 12000.0, c);
            double ratio = MissileDynamics.MaxLateralAccel(high, c, Atm) / MissileDynamics.MaxLateralAccel(low, c, Atm);
            Assert.Equal(Atm.At(12000.0).Density / Atm.At(3000.0).Density, ratio, 6);
            Assert.True(MissileDynamics.MaxLateralAccel(low, c, Atm) < c.MaxG * G0, "test must be below the G cap");
            MissileState slow = Launch(150.0, 3000.0, c);
            Assert.Equal(0.25, MissileDynamics.MaxLateralAccel(slow, c, Atm) / MissileDynamics.MaxLateralAccel(low, c, Atm), 6);
        }

        [Fact]
        public void Command_is_limited_and_lagged()
        {
            var c = new MissileConfig();
            MissileState s = Launch(700.0, 3000.0, c);
            double max = MissileDynamics.MaxLateralAccel(s, c, Atm);
            Assert.Equal(c.MaxG * G0, max, 6); // fast enough to sit on the structural limit
            MissileState after = Fly(s, c, 0.2, 100.0);
            Assert.InRange(after.LateralAccelNed.Length, 0.95 * max * (1 - System.Math.Exp(-1)),
                           1.05 * max * (1 - System.Math.Exp(-1)));
            MissileState later = Fly(after, c, 2.0, 100.0);
            Assert.True(later.LateralAccelNed.Length <= c.MaxG * G0 + 1e-6);
        }
    }
}
