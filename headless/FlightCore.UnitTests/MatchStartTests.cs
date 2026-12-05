using FlightCore.Atmosphere;
using FlightCore.Combat.Matches;
using FlightCore.Dynamics;
using FlightCore.Math;
using Xunit;

namespace FlightCore.UnitTests
{
    public class MatchStartTests
    {
        private const double Deg = System.Math.PI / 180.0;

        private static MatchConfig NoJitter()
        {
            return new MatchConfig
            {
                AltitudeJitterM = 0.0, SpeedJitterMps = 0.0, HeadingJitterRad = 0.0, PositionJitterM = 0.0
            };
        }

        [Fact]
        public void Leads_start_20_km_apart_facing_each_other()
        {
            StartPose[] p = MatchStart.Poses(NoJitter());
            Assert.Equal(6, p.Length);
            Vec3 d = p[3].PositionNed - p[0].PositionNed;
            Assert.Equal(20000.0, System.Math.Sqrt(d.X * d.X + d.Y * d.Y), 6);
            Assert.Equal(0.0, p[0].HeadingRad, 9);
            Assert.Equal(System.Math.PI, p[3].HeadingRad, 9);
            Assert.Equal(-3000.0, p[0].PositionNed.Z, 9);
            Assert.Equal(230.0, p[0].SpeedMps, 9);
        }

        [Fact]
        public void Wingmen_fly_in_a_v_behind_the_lead()
        {
            StartPose[] p = MatchStart.Poses(NoJitter());
            Vec3 d1 = p[1].PositionNed - p[0].PositionNed, d2 = p[2].PositionNed - p[0].PositionNed;
            Assert.Equal(-300.0, d1.X, 6);
            Assert.Equal(-300.0, d1.Y, 6);
            Assert.Equal(-300.0, d2.X, 6);
            Assert.Equal(300.0, d2.Y, 6);
            // Red faces south: behind is north, left is east.
            Vec3 r1 = p[4].PositionNed - p[3].PositionNed;
            Assert.Equal(300.0, r1.X, 6);
            Assert.Equal(300.0, r1.Y, 6);
        }

        [Fact]
        public void Jitter_stays_within_the_spec()
        {
            for (ulong seed = 1; seed <= 50; seed++)
            {
                StartPose[] p = MatchStart.Poses(new MatchConfig { Seed = seed });
                foreach (int lead in new[] { 0, 3 })
                {
                    double nominalX = lead == 0 ? -10000.0 : 10000.0;
                    Assert.InRange(p[lead].PositionNed.X - nominalX, -500.0, 500.0);
                    Assert.InRange(p[lead].PositionNed.Y, -500.0, 500.0);
                    Assert.InRange(-p[lead].PositionNed.Z, 2700.0, 3300.0);
                    Assert.InRange(p[lead].SpeedMps, 225.0, 235.0);
                    double nominalPsi = lead == 0 ? 0.0 : System.Math.PI;
                    Assert.InRange(p[lead].HeadingRad - nominalPsi, -5.0 * Deg, 5.0 * Deg);
                }
            }
        }

        [Fact]
        public void Different_seeds_jitter_the_start()
        {
            StartPose a = MatchStart.Poses(new MatchConfig { Seed = 1 })[0];
            StartPose b = MatchStart.Poses(new MatchConfig { Seed = 2 })[0];
            Assert.NotEqual(a.PositionNed.X, b.PositionNed.X);
        }

        [Fact]
        public void Combatant_starts_trimmed_at_its_pose()
        {
            var c = new MatchConfig { Seed = 4 };
            StartPose[] p = MatchStart.Poses(c);
            Combatant k = Combatant.Create(TestData.F16(), new Isa1976(), c, 4, p[4]);
            FlightOutputs o = k.Session.Sim.Outputs();
            Assert.Equal(p[4].SpeedMps, o.Tas, 1);
            Assert.Equal(-p[4].PositionNed.Z, o.AltitudeM, 0);
            Assert.Equal(Team.Red, k.Team);
            Assert.Equal(1, k.Slot);
            Assert.True(k.Alive);
            Assert.Equal(6, k.MissilesLeft);
            Assert.Equal(511, k.Gun.RoundsLeft);
            Assert.Equal(32, k.Flares.Left);
            Assert.NotNull(k.Pilot);
            Assert.True(k.Session.Sas.Enabled);
            Assert.Equal(9.0, k.Session.Autopilot.Limits.MaxNz);
        }
    
        [Fact]
        public void Consecutive_seeds_give_unrelated_starts()
        {
            // The lead's north jitter for seed s and s + 1 must not follow each other (correlation near 0).
            int n = 400;
            var a = new double[n];
            var b = new double[n];
            for (int k = 0; k < n; k++)
            {
                a[k] = MatchStart.Poses(new MatchConfig { Seed = (ulong)(k + 1) })[0].PositionNed.X;
                b[k] = MatchStart.Poses(new MatchConfig { Seed = (ulong)(k + 2) })[0].PositionNed.X;
            }
            double ma = 0, mb = 0;
            for (int k = 0; k < n; k++) { ma += a[k] / n; mb += b[k] / n; }
            double sab = 0, saa = 0, sbb = 0;
            for (int k = 0; k < n; k++)
            {
                sab += (a[k] - ma) * (b[k] - mb);
                saa += (a[k] - ma) * (a[k] - ma);
                sbb += (b[k] - mb) * (b[k] - mb);
            }
            double r = sab / System.Math.Sqrt(saa * sbb);
            Assert.True(System.Math.Abs(r) < 0.15, "correlation " + r);
            // The first draws of seeds 1, 2, 3 must not step evenly.
            double x1 = MatchStart.Poses(new MatchConfig { Seed = 1 })[0].PositionNed.X;
            double x2 = MatchStart.Poses(new MatchConfig { Seed = 2 })[0].PositionNed.X;
            double x3 = MatchStart.Poses(new MatchConfig { Seed = 3 })[0].PositionNed.X;
            Assert.True(System.Math.Abs((x2 - x1) - (x3 - x2)) > 10.0, "even steps " + (x2 - x1) + " " + (x3 - x2));
        }
}
}
