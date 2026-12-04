using System.Collections.Generic;
using FlightCore.Atmosphere;
using FlightCore.Combat;
using FlightCore.Math;
using Xunit;

namespace FlightCore.UnitTests
{
    public class SeekerTests
    {
        private static readonly IAtmosphere Atm = new Isa1976();
        private static readonly Vec3 Tail = new Vec3(-1, 0, 0); // target flying north: tail points south
        private static readonly Vec3 Zero = new Vec3(0, 0, 0);
        private static readonly IReadOnlyList<IrSource> None = new IrSource[0];

        private static Missile NewMissile(MissileConfig c, ulong seed = 1)
        {
            return new Missile(c, new MissileState
            {
                PositionNed = new Vec3(0, 0, -3000), VelocityNed = new Vec3(600, 0, 0), MassKg = c.LaunchMassKg
            }, true, seed);
        }

        private static IrSource Decoy(Vec3 p, double intensity)
        {
            return new IrSource { PositionNed = p, VelocityNed = Zero, Intensity = intensity };
        }

        private static bool Finite(Vec3 v)
        {
            return !double.IsNaN(v.X + v.Y + v.Z) && !double.IsInfinity(v.X + v.Y + v.Z);
        }

        [Fact]
        public void Without_noise_or_flares_command_matches_pn()
        {
            var c = new MissileConfig { SeekerNoiseRad = 0.0 };
            Missile a = NewMissile(c), b = NewMissile(c);
            Vec3 tp = new Vec3(3000, 50, -3000), tv = new Vec3(0, 100, 0);
            for (int i = 0; i < 10; i++)
            {
                Vec3 next = tp + tv * 0.01;
                a.Step(tp, next, tv, true, Atm, 9.80665, 0.01);
                b.Step(tp, next, tv, new Vec3(0, -1, 0), true, None, Atm, 9.80665, 0.01);
                tp = next;
                Vec3 d = a.State.LateralAccelNed - b.State.LateralAccelNed;
                Assert.True(d.Length < 1e-9, "step " + i + ": " + d.Length);
            }
        }

        [Fact]
        public void Centroid_is_intensity_weighted()
        {
            var c = new MissileConfig { SeekerNoiseRad = 0.0 };
            Missile m = NewMissile(c);
            Vec3 t = new Vec3(3000, 0, -3000);
            m.Step(t, t, Zero, Tail, true, new[] { Decoy(new Vec3(3000, 20, -3000), 2.0) }, Atm, 0.0, 0.01);
            Assert.Equal(3000.0, m.AimPointNed.X, 6);
            Assert.InRange(m.AimPointNed.Y, 13.333 - 0.01, 13.333 + 0.01);
            Assert.True(m.Decoyed); // the target is a third of what the seeker sees
        }

        [Fact]
        public void Source_outside_fov_is_ignored()
        {
            var c = new MissileConfig { SeekerNoiseRad = 0.0 };
            Missile m = NewMissile(c);
            Vec3 t = new Vec3(3000, 0, -3000);
            double off = 3000.0 * System.Math.Tan(5.0 * System.Math.PI / 180.0);
            m.Step(t, t, Zero, Tail, true, new[] { Decoy(new Vec3(3000, off, -3000), 5.0) }, Atm, 0.0, 0.01);
            Assert.Equal(0.0, m.AimPointNed.Y, 9);
            Assert.False(m.Decoyed);
        }

        [Fact]
        public void Dimmer_decoy_does_not_mark_decoyed()
        {
            var c = new MissileConfig { SeekerNoiseRad = 0.0 };
            Missile m = NewMissile(c);
            Vec3 t = new Vec3(3000, 0, -3000);
            m.Step(t, t, Zero, Tail, true, new[] { Decoy(new Vec3(3000, 20, -3000), 0.5) }, Atm, 0.0, 0.01);
            Assert.False(m.Decoyed);
            Assert.True(m.Guided);
        }

        [Fact]
        public void Empty_field_of_view_reacquires_the_target_within_the_gimbal()
        {
            var c = new MissileConfig { SeekerNoiseRad = 0.0 };
            Missile m = NewMissile(c);
            Vec3 t = new Vec3(3000, 0, -3000);
            m.Step(t, t, Zero, Tail, true, None, Atm, 9.80665, 0.01);
            Vec3 away = new Vec3(3000, 400, -3000); // 7.6 deg off: outside the field of view, inside the gimbal
            m.Step(away, away, Zero, Tail, true, None, Atm, 9.80665, 0.01);
            Assert.True(m.Guided);
            Assert.Equal(400.0, m.AimPointNed.Y, 9);
        }

        [Fact]
        public void Empty_field_of_view_loses_track_without_nan()
        {
            var c = new MissileConfig();
            Missile m = NewMissile(c);
            Vec3 t = new Vec3(3000, 0, -3000);
            m.Step(t, t, Zero, Tail, true, None, Atm, 9.80665, 0.01);
            Assert.True(m.Guided);
            Vec3 away = new Vec3(0, 3000, -3000); // 90 deg off: outside the gimbal too, nothing to find
            m.Step(away, away, Zero, Tail, true, None, Atm, 9.80665, 0.01);
            Assert.False(m.Guided);
            int steps = 0;
            while (m.Status == MissileStatus.Flying && steps < 3100)
            {
                m.Step(away, away, Zero, Tail, true, None, Atm, 9.80665, 0.01);
                steps++;
                Assert.True(Finite(m.State.PositionNed) && Finite(m.State.VelocityNed));
            }
            Assert.NotEqual(MissileStatus.Flying, m.Status);
            Assert.False(m.Guided);
        }

        [Fact]
        public void Decoyed_clears_after_reacquisition_but_was_decoyed_stays()
        {
            var c = new MissileConfig { SeekerNoiseRad = 0.0 };
            Missile m = NewMissile(c);
            Vec3 t = new Vec3(3000, 0, -3000);
            m.Step(t, t, Zero, Tail, true, new[] { Decoy(new Vec3(3000, 20, -3000), 2.0) }, Atm, 0.0, 0.01);
            Assert.True(m.Decoyed);
            m.Step(t, t, Zero, Tail, true, None, Atm, 0.0, 0.01); // the flare is gone
            Assert.False(m.Decoyed);
            Assert.True(m.WasDecoyed);
            Assert.True(m.Guided);
        }

        [Fact]
        public void Slow_source_is_rejected_after_the_delay()
        {
            var c = new MissileConfig { SeekerNoiseRad = 0.0 };
            Missile m = NewMissile(c);
            Vec3 tp = new Vec3(3000, 0, -3000), tv = new Vec3(150, 0, 0);
            Vec3 fp = new Vec3(3000, 20, -3000), fv = new Vec3(50, 0, 0); // 100 m/s slower than the target
            for (int i = 0; i < 25; i++)
            {
                Vec3 next = tp + tv * 0.01;
                var flare = new IrSource { PositionNed = fp, VelocityNed = fv, Intensity = 2.0, Id = 7 };
                m.Step(tp, next, tv, Tail, true, new[] { flare }, Atm, 0.0, 0.01);
                tp = next;
                fp = fp + fv * 0.01;
                if (i == 0) Assert.InRange(m.AimPointNed.Y, 13.3, 13.4); // counted at first
            }
            Assert.Equal(0.0, m.AimPointNed.Y, 9); // 0.25 s later: rejected, only the target is left
        }

        [Fact]
        public void Target_is_never_rejected_while_decoyed()
        {
            // A bright, slow source without an id (never rejected) drags the remembered speed down; the target,
            // faster than that, must keep its share of the centroid.
            var c = new MissileConfig { SeekerNoiseRad = 0.0 };
            Missile m = NewMissile(c);
            Vec3 tp = new Vec3(3000, 0, -3000), tv = new Vec3(150, 0, 0);
            Vec3 fp = new Vec3(3000, 20, -3000), fv = new Vec3(50, 0, 0);
            for (int i = 0; i < 50; i++)
            {
                Vec3 next = tp + tv * 0.01;
                var slow = new IrSource { PositionNed = fp, VelocityNed = fv, Intensity = 2.0 };
                m.Step(tp, next, tv, Tail, true, new[] { slow }, Atm, 0.0, 0.01);
                tp = next;
                fp = fp + fv * 0.01;
                Assert.InRange(m.AimPointNed.Y, 13.3, 13.4);
            }
        }

        [Fact]
        public void Noise_near_zero_range_is_finite()
        {
            var c = new MissileConfig { ArmTimeS = 100.0 };
            Missile m = NewMissile(c);
            Vec3 t = new Vec3(0.5, 0, -3000);
            m.Step(t, t, Zero, Tail, true, None, Atm, 9.80665, 0.01);
            Assert.True(Finite(m.State.LateralAccelNed) && Finite(m.State.VelocityNed));
        }

        [Fact]
        public void Noise_spreads_the_command_around_zero()
        {
            var c = new MissileConfig { MaxFlightS = 100.0 };
            Missile m = NewMissile(c);
            Vec3 t = new Vec3(30000, 0, -3000);
            double sum = 0.0, sum2 = 0.0;
            const int n = 1000;
            for (int i = 0; i < n; i++)
            {
                m.Step(t, t, Zero, Tail, true, None, Atm, 0.0, 0.01);
                double y = m.State.LateralAccelNed.Y;
                sum += y;
                sum2 += y * y;
            }
            double mean = sum / n, sd = System.Math.Sqrt(sum2 / n - mean * mean);
            Assert.True(sd > 0.1, "sd " + sd);
            Assert.True(System.Math.Abs(mean) < 0.5 * sd, "mean " + mean + " sd " + sd);
        }
    }
}
