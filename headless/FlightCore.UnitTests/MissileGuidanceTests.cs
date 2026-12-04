using FlightCore.Atmosphere;
using FlightCore.Combat;
using FlightCore.Math;
using Xunit;

namespace FlightCore.UnitTests
{
    public class MissileGuidanceTests
    {
        private const double G0 = 9.80665;
        private static readonly IAtmosphere Atm = new Isa1976();

        // Textbook missile: no drag, no thrust (constant speed), no lag, no turn limit, seeker never loses the target.
        private static MissileConfig Ideal(double lag = 0.0)
        {
            return new MissileConfig
            {
                LaunchMassKg = 60.0, BurnoutMassKg = 60.0, ThrustTimeS = new[] { 0.0, 1.0 }, ThrustN = new[] { 0.0, 0.0 },
                DragMach = new[] { 0.0, 10.0 }, DragCd0 = new[] { 0.0, 0.0 }, InducedDragK = 0.0,
                MaxLiftCoeff = 1e9, MaxG = 1e6, LagTauS = lag,
                SeekerGimbalRad = System.Math.PI, SeekerRateRadPerS = 1e6, MinSpeedMps = 0.0, SeekerNoiseRad = 0.0
            };
        }

        private static MissileState At(Vec3 pos, Vec3 vel, MissileConfig c)
        {
            return new MissileState { PositionNed = pos, VelocityNed = vel, MassKg = c.LaunchMassKg };
        }

        /// <summary>
        /// Zarchan's maneuvering-target case: missile 900 m/s, target 300 m/s head-on 6 km away turning at 3 G
        /// (horizontal). Returns the miss distance and the commanded-and-achieved lateral acceleration 1 s before
        /// the closest approach.
        /// </summary>
        private static (double miss, double accelOneSecondBefore) Engage(MissileConfig c, double dt = 0.001)
        {
            var m = new Missile(c, At(new Vec3(0, 0, -3000), new Vec3(900, 0, 0), c), true, 1);
            Vec3 tp = new Vec3(6000, 0, -3000), tv = new Vec3(-300, 0, 0);
            var accelLog = new System.Collections.Generic.List<(double t, double a)>();
            double t = 0.0;
            while (m.Status == MissileStatus.Flying && t < 10.0)
            {
                Vec3 before = tp;
                Vec3 turn = Vec3.Cross(new Vec3(0, 0, 1), tv / tv.Length) * (3.0 * G0); // constant 3 G, level
                tv = tv + turn * dt;
                tp = tp + tv * dt;
                m.Step(before, tp, tv, true, Atm, 0.0, dt);
                t += dt;
                accelLog.Add((t, m.State.LateralAccelNed.Length));
                if (m.ClosestM < 50.0 && (tp - m.State.PositionNed).Length > m.ClosestM + 5.0) break;
            }
            double tClosest = t;
            double a1 = 0.0;
            foreach (var e in accelLog) if (e.t <= tClosest - 1.0) a1 = e.a;
            return (m.ClosestM, a1);
        }

        [Fact]
        public void Pn_against_maneuvering_target_needs_n_over_n_minus_2()
        {
            (double miss, double a1) = Engage(Ideal());
            Assert.True(miss < 1.0, "miss " + miss + " m");
            // Zero-lag PN, N = 4: n_c = N/(N-2) nT (1 - (tgo/tF)^(N-2)); with tF about 5 s and tgo 1 s that is 0.96 x 6 G.
            Assert.InRange(a1 / G0, 6.0 * 0.96 * 0.85, 6.0 * 0.96 * 1.15);
        }

        [Fact]
        public void Lag_increases_miss_distance()
        {
            // The maneuver starts at launch and the flight is about 10 lag time constants long, so (Zarchan, adjoint
            // analysis) the miss stays small for a short lag and grows quickly as the lag nears the flight time.
            double none = Engage(Ideal()).miss, half = Engage(Ideal(0.5)).miss, one = Engage(Ideal(1.0)).miss;
            Assert.True(none < half && half < one, "miss " + none + ", " + half + ", " + one);
            Assert.True(one > 0.5, "1 s lag miss " + one);
        }

        [Fact]
        public void Pn_command_is_perpendicular_to_the_line_of_sight_and_toward_target_motion()
        {
            Vec3 a = Guidance.ProportionalNavigation(new Vec3(1000, 0, 0), new Vec3(-500, 50, 0), 4.0);
            Assert.Equal(0.0, a.X, 9);
            Assert.True(a.Y > 0.0);
            // N Vc (omega x r^) = 4 * 500 * (50 / 1000) = 100 m/s^2 along +y
            Assert.Equal(100.0, a.Y, 6);
        }

        [Fact]
        public void Loses_target_outside_the_seeker_cone()
        {
            var c = new MissileConfig();
            var m = new Missile(c, At(new Vec3(0, 0, -3000), new Vec3(600, 0, 0), c), true, 1);
            Vec3 side = new Vec3(0, 2000, -3000); // 90 deg off the nose
            m.Step(side, side, new Vec3(0, 0, 0), true, Atm, G0, 0.01);
            Assert.False(m.Guided);
            for (int i = 0; i < 100; i++) m.Step(side, side, new Vec3(0, 0, 0), true, Atm, G0, 0.01);
            Vec3 v = m.State.VelocityNed;
            Assert.True(System.Math.Abs(v.Y) < 1e-6, "turned toward a target it cannot see: vy " + v.Y);
        }

        [Fact]
        public void Fuze_finds_closest_approach_between_steps()
        {
            var c = Ideal();
            c.ArmTimeS = 0.0;
            var m = new Missile(c, At(new Vec3(0, 2, -3000), new Vec3(1000, 0, 0), c), false, 1);
            Vec3 target = new Vec3(30, 0, -3000); // passed within one 0.05 s step (50 m)
            m.Step(target, target, new Vec3(0, 0, 0), true, Atm, 0.0, 0.05);
            Assert.Equal(2.0, m.ClosestM, 2);
            Assert.NotEqual(MissileStatus.Flying, m.Status);
        }

        [Fact]
        public void Fuze_is_not_armed_for_half_a_second()
        {
            var c = Ideal();
            var m = new Missile(c, At(new Vec3(0, 2, -3000), new Vec3(1000, 0, 0), c), false, 1);
            for (int i = 0; i < 25; i++) m.Step(new Vec3(5000, 0, -3000), new Vec3(5000, 0, -3000), new Vec3(0, 0, 0),
                                                 true, Atm, 0.0, 0.01);
            Vec3 target = new Vec3(m.State.PositionNed.X + 30, 0, -3000);
            m.Step(target, target, new Vec3(0, 0, 0), true, Atm, 0.0, 0.05); // t = 0.30 s
            Assert.Equal(MissileStatus.Flying, m.Status);
        }

        [Fact]
        public void Kill_probability_matches_the_table()
        {
            var c = new MissileConfig();
            Assert.Equal(0.9, Guidance.KillProbability(c, 2.0), 12);
            Assert.Equal(0.45, Guidance.KillProbability(c, 6.5), 12);
            Assert.Equal(0.0, Guidance.KillProbability(c, 11.0), 12);
        }

        [Fact]
        public void Same_seed_same_fuze_result()
        {
            MissileStatus Run(ulong seed)
            {
                var c = Ideal();
                c.ArmTimeS = 0.0;
                var m = new Missile(c, At(new Vec3(0, 6, -3000), new Vec3(1000, 0, 0), c), false, seed);
                Vec3 target = new Vec3(30, 0, -3000);
                m.Step(target, target, new Vec3(0, 0, 0), true, Atm, 0.0, 0.05);
                return m.Status;
            }
            for (ulong s = 1; s < 20; s++) Assert.Equal(Run(s), Run(s));
            int hits = 0;
            for (ulong s = 1; s <= 2000; s++) if (Run(s) == MissileStatus.Hit) hits++;
            Assert.InRange(hits / 2000.0, 0.514 - 0.04, 0.514 + 0.04); // miss 6 m: 0.9 * (10 - 6) / 7
        }

        [Fact]
        public void Expires_after_30_s_or_below_150_mps()
        {
            var c = new MissileConfig();
            var m = new Missile(c, At(new Vec3(0, 0, -3000), new Vec3(250, 0, 0), c), false, 1);
            Vec3 far = new Vec3(0, 0, -50000);
            int steps = 0;
            while (m.Status == MissileStatus.Flying && steps < 4000)
            {
                m.Step(far, far, new Vec3(0, 0, 0), false, Atm, G0, 0.01);
                steps++;
            }
            Assert.Equal(MissileStatus.Expired, m.Status);
            Assert.True(steps * 0.01 <= 30.0 + 1e-6 || m.State.VelocityNed.Length < 150.0);
        }
    }
}
