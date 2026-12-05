using FlightCore.Atmosphere;
using FlightCore.Combat;
using FlightCore.Math;
using Xunit;

namespace FlightCore.UnitTests
{
    /// <summary>Missiles in a match: the seeker sees every aircraft, and the fuze works on any of them.</summary>
    public class MissileMultiBodyTests
    {
        private const double Dt = 0.01;
        private static readonly IAtmosphere Atm = new Isa1976();

        // Constant-speed missile (no thrust, no drag) so the geometry is easy to set.
        private static MissileConfig Plain()
        {
            return new MissileConfig
            {
                LaunchMassKg = 60.0, BurnoutMassKg = 60.0, ThrustTimeS = new[] { 0.0, 1.0 }, ThrustN = new[] { 0.0, 0.0 },
                DragMach = new[] { 0.0, 10.0 }, DragCd0 = new[] { 0.0, 0.0 }, InducedDragK = 0.0, MinSpeedMps = 0.0,
                SeekerNoiseRad = 0.0
            };
        }

        private static Missile Launch(MissileConfig c, bool guided)
        {
            var s = new MissileState
            {
                PositionNed = new Vec3(0, 0, -3000), VelocityNed = new Vec3(900, 0, 0), MassKg = c.LaunchMassKg
            };
            return new Missile(c, s, guided, 1);
        }

        private static AirBody Body(Vec3 pos, Vec3 vel, bool alive = true)
        {
            return new AirBody
            {
                BeforeNed = pos, AfterNed = pos, VelocityNed = vel, TailDirNed = new Vec3(-1, 0, 0), Alive = alive
            };
        }

        // Moves every body dt along its velocity (BeforeNed = old AfterNed).
        private static void Move(AirBody[] bodies)
        {
            for (int i = 0; i < bodies.Length; i++)
            {
                bodies[i].BeforeNed = bodies[i].AfterNed;
                bodies[i].AfterNed = bodies[i].AfterNed + bodies[i].VelocityNed * Dt;
            }
        }

        private static void Fly(Missile m, AirBody[] bodies, int target, int launcher, double seconds)
        {
            int n = (int)System.Math.Round(seconds / Dt);
            for (int i = 0; i < n && m.Status == MissileStatus.Flying; i++)
            {
                Move(bodies);
                m.Step(bodies, target, launcher, null, Atm, 0.0, Dt);
            }
        }

        [Fact]
        public void Missile_fuzes_on_a_friendly_that_crosses_its_path()
        {
            Missile m = Launch(Plain(), false);
            var bodies = new[]
            {
                Body(new Vec3(-50, 0, -3000), new Vec3(200, 0, 0)),          // launcher, behind
                Body(new Vec3(20000, 5000, -3000), new Vec3(0, 0, 0)),       // the target, far off the path
                Body(new Vec3(900, -100, -3000), new Vec3(0, 100, 0))        // a friendly crossing at 1 s
            };
            Fly(m, bodies, 1, 0, 2.0);
            Assert.NotEqual(MissileStatus.Flying, m.Status);
            Assert.Equal(2, m.FuzedIndex);
        }

        [Fact]
        public void Another_aircraft_in_view_pulls_the_aim_point()
        {
            Missile m = Launch(Plain(), true);
            var bodies = new[]
            {
                Body(new Vec3(2000, -5, -3000), new Vec3(0, 0, 0)),
                Body(new Vec3(2000, 5, -3000), new Vec3(0, 0, 0))
            };
            m.Step(bodies, 0, -1, null, Atm, 0.0, Dt);
            Assert.True(m.AimPointNed.Y > -4.0 && m.AimPointNed.Y < 4.0, "aim y " + m.AimPointNed.Y);
        }

        [Fact]
        public void Launcher_never_fuzes_its_own_missile()
        {
            Missile m = Launch(Plain(), false);
            var bodies = new[]
            {
                Body(new Vec3(900, -100, -3000), new Vec3(0, 100, 0)),       // the launcher crossing the path at 1 s
                Body(new Vec3(20000, 5000, -3000), new Vec3(0, 0, 0))
            };
            Fly(m, bodies, 1, 0, 2.0);
            Assert.Equal(-1, m.FuzedIndex);
            Assert.Equal(MissileStatus.Flying, m.Status);
        }

        [Fact]
        public void Target_lost_missile_flies_on_unguided()
        {
            Missile m = Launch(Plain(), true);
            var bodies = new[] { Body(new Vec3(5000, 0, -3000), new Vec3(-200, 0, 0)) };
            Fly(m, bodies, 0, -1, 0.5);
            Assert.True(m.Guided);
            bodies[0].Alive = false;
            Fly(m, bodies, 0, -1, 0.1);
            Assert.False(m.Guided);
            Assert.Equal(MissileStatus.Flying, m.Status);
        }
    
        [Fact]
        public void A_side_can_be_ignored_by_seeker_and_fuze()
        {
            // The crossing aircraft is on the launcher's side (1): with that side ignored the fuze stays quiet.
            Missile m = Launch(Plain(), false);
            var bodies = new[]
            {
                Body(new Vec3(-50, 0, -3000), new Vec3(200, 0, 0)),
                Body(new Vec3(20000, 5000, -3000), new Vec3(0, 0, 0)),
                Body(new Vec3(900, -100, -3000), new Vec3(0, 100, 0))
            };
            bodies[0].Side = 1;
            bodies[1].Side = 2;
            bodies[2].Side = 1;
            int n = (int)System.Math.Round(2.0 / Dt);
            for (int i = 0; i < n && m.Status == MissileStatus.Flying; i++)
            {
                Move(bodies);
                m.Step(bodies, 1, 0, null, Atm, 0.0, Dt, 1);
            }
            Assert.Equal(-1, m.FuzedIndex);

            // And the seeker no longer sees it: the aim point stays on the target.
            Missile g = Launch(Plain(), true);
            var pair = new[] { Body(new Vec3(2000, -5, -3000), new Vec3(0, 0, 0)), Body(new Vec3(2000, 5, -3000), new Vec3(0, 0, 0)) };
            pair[0].Side = 2;
            pair[1].Side = 1;
            g.Step(pair, 0, -1, null, Atm, 0.0, Dt, 1);
            Assert.True(System.Math.Abs(g.AimPointNed.Y + 5.0) < 0.5, "aim y " + g.AimPointNed.Y);
        }
}
}
