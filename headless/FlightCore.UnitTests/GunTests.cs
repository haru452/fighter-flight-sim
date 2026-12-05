using FlightCore.Combat;
using FlightCore.Dynamics;
using FlightCore.Math;
using Xunit;

namespace FlightCore.UnitTests
{
    public class GunTests
    {
        private const double G = 9.80665;
        private const double Dt = 0.01;

        // Level, nose north, 150 m/s at 3000 m.
        private static AircraftState Shooter()
        {
            return new AircraftState
            {
                PositionNed = new Vec3(0, 0, -3000), Attitude = Quat.Identity, VelocityBody = new Vec3(150, 0, 0)
            };
        }

        private static GunConfig NoSpread()
        {
            return new GunConfig { DispersionRad = 0.0 };
        }

        private static int Fire(Gun gun, double seconds, Vec3 target, bool alive = true, double dt = Dt,
                                bool trigger = true)
        {
            int hits = 0;
            int n = (int)System.Math.Round(seconds / dt);
            for (int i = 0; i < n; i++) hits += gun.Step(trigger, Shooter(), target, target, alive, G, dt);
            return hits;
        }

        [Fact]
        public void Same_seed_gives_same_numbers()
        {
            var a = new SeededRandom(42);
            var b = new SeededRandom(42);
            for (int i = 0; i < 100; i++) Assert.Equal(a.NextDouble(), b.NextDouble());
            Assert.NotEqual(new SeededRandom(1).NextDouble(), new SeededRandom(2).NextDouble());
        }

        [Fact]
        public void First_draws_of_consecutive_seeds_are_uniform()
        {
            // Matches and missiles take seeds 1, 2, 3, ...: the first draw of each must still be uniform.
            const int n = 2000;
            int[] bins = new int[10];
            for (ulong s = 1; s <= n; s++) bins[(int)(new SeededRandom(s).NextDouble() * 10.0)]++;
            foreach (int b in bins) Assert.InRange(b, n / 10 - 60, n / 10 + 60);
        }

        [Fact]
        public void Gaussian_has_unit_spread()
        {
            var r = new SeededRandom(7);
            double sum = 0, sum2 = 0;
            const int n = 100000;
            for (int i = 0; i < n; i++)
            {
                double x = r.NextGaussian();
                sum += x;
                sum2 += x * x;
            }
            double mean = sum / n;
            Assert.InRange(mean, -0.01, 0.01);
            Assert.InRange(System.Math.Sqrt(sum2 / n - mean * mean), 0.99, 1.01);
        }

        [Fact]
        public void Closest_distance_of_segment()
        {
            Assert.Equal(1.0, HitTest.ClosestDistance(new Vec3(-1, 1, 0), new Vec3(1, 1, 0)), 12);
            Assert.Equal(2.0, HitTest.ClosestDistance(new Vec3(2, 0, 0), new Vec3(3, 0, 0)), 12);
            Assert.Equal(5.0, HitTest.ClosestDistance(new Vec3(3, 4, 0), new Vec3(3, 4, 0)), 12);
        }

        [Fact]
        public void Fires_100_rounds_per_second()
        {
            var gun = new Gun(new GunConfig(), 1);
            Fire(gun, 1.0, new Vec3(0, 50000, -3000));
            Assert.Equal(411, gun.RoundsLeft);
            Assert.Equal(100, gun.Bullets.Count);
        }

        [Fact]
        public void Gun_stops_at_zero_rounds()
        {
            var gun = new Gun(new GunConfig(), 1);
            int total = 0;
            for (int i = 0; i < 1000; i++)
            {
                int before = gun.RoundsLeft;
                gun.Step(true, Shooter(), new Vec3(0, 50000, -3000), new Vec3(0, 50000, -3000), true, G, Dt);
                total += before - gun.RoundsLeft;
                Assert.True(gun.RoundsLeft >= 0);
            }
            Assert.Equal(0, gun.RoundsLeft);
            Assert.Equal(511, total);
        }

        [Fact]
        public void Bullet_flies_muzzle_speed_plus_aircraft_speed_and_falls()
        {
            var gun = new Gun(NoSpread(), 1);
            gun.Step(true, Shooter(), new Vec3(0, 50000, -3000), new Vec3(0, 50000, -3000), true, G, Dt);
            for (int i = 0; i < 99; i++)
                gun.Step(false, Shooter(), new Vec3(0, 50000, -3000), new Vec3(0, 50000, -3000), true, G, Dt);
            Bullet b = gun.Bullets[0];
            Assert.Equal(1.0, b.AgeS, 9);
            Assert.Equal((1050.0 + 150.0) * 1.0, b.PositionNed.X, 6);
            Assert.Equal(-3000.0 + 0.5 * G * 1.0 * 1.0, b.PositionNed.Z, 6);
        }

        [Fact]
        public void Tracer_streak_never_reaches_behind_the_firing_point()
        {
            var gun = new Gun(NoSpread(), 1);
            gun.Step(true, Shooter(), new Vec3(0, 50000, -3000), new Vec3(0, 50000, -3000), true, G, Dt);
            Bullet young = gun.Bullets[0]; // one step old: 0.01 s, shorter than the 0.03 s streak
            Vec3 tail = Gun.StreakTailNed(young, 0.03);
            Assert.Equal(Shooter().PositionNed.X, tail.X, 6); // starts at the muzzle, not 25 m behind it
            for (int i = 0; i < 9; i++)
                gun.Step(false, Shooter(), new Vec3(0, 50000, -3000), new Vec3(0, 50000, -3000), true, G, Dt);
            Bullet old = gun.Bullets[0]; // 0.1 s: the full 0.03 s streak
            Vec3 streak = old.PositionNed - Gun.StreakTailNed(old, 0.03);
            Assert.Equal(old.VelocityNed.Length * 0.03, streak.Length, 6);
        }

        [Fact]
        public void Hits_a_target_straight_ahead()
        {
            var gun = new Gun(NoSpread(), 1);
            int hits = Fire(gun, 1.0, new Vec3(300, 0, -3000)) + Fire(gun, 1.0, new Vec3(300, 0, -3000), trigger: false);
            Assert.Equal(100, hits);
        }

        [Fact]
        public void Fast_bullet_does_not_tunnel()
        {
            var gun = new Gun(NoSpread(), 1);
            int hits = Fire(gun, 1.0, new Vec3(300, 0, -3000), dt: 0.05)
                       + Fire(gun, 1.0, new Vec3(300, 0, -3000), dt: 0.05, trigger: false);
            Assert.Equal(100, hits);
        }

        [Fact]
        public void Dead_target_is_not_hit()
        {
            var gun = new Gun(NoSpread(), 1);
            Assert.Equal(0, Fire(gun, 2.0, new Vec3(300, 0, -3000), alive: false));
        }

        [Fact]
        public void Bullets_expire_after_3_s()
        {
            var gun = new Gun(new GunConfig(), 1);
            Fire(gun, 0.5, new Vec3(0, 50000, -3000));
            Fire(gun, 3.0, new Vec3(0, 50000, -3000), trigger: false);
            Assert.Empty(gun.Bullets);
        }

        [Fact]
        public void Every_fifth_round_is_a_tracer()
        {
            var gun = new Gun(new GunConfig(), 1);
            Fire(gun, 1.0, new Vec3(0, 50000, -3000));
            int tracers = 0;
            foreach (Bullet b in gun.Bullets) if (b.Tracer) tracers++;
            Assert.Equal(20, tracers);
        }

        [Fact]
        public void Reset_refills_and_clears()
        {
            var gun = new Gun(new GunConfig(), 1);
            Fire(gun, 1.0, new Vec3(0, 50000, -3000));
            gun.Reset();
            Assert.Equal(511, gun.RoundsLeft);
            Assert.Empty(gun.Bullets);
        }
    
        // Fires for seconds at fixed targets; returns the hits on each.
        private static int[] FireAt(Gun gun, double seconds, params GunTarget[] targets)
        {
            var total = new int[targets.Length];
            var hits = new int[targets.Length];
            int n = (int)System.Math.Round(seconds / Dt);
            for (int i = 0; i < n; i++)
            {
                gun.Step(true, Shooter(), targets, hits, G, Dt);
                for (int k = 0; k < targets.Length; k++) total[k] += hits[k];
            }
            return total;
        }

        private static GunTarget At(double x, double y, bool alive = true)
        {
            var p = new Vec3(x, y, -3000);
            return new GunTarget { BeforeNed = p, AfterNed = p, Alive = alive };
        }

        [Fact]
        public void Rounds_hit_whichever_aircraft_is_in_the_line_of_fire()
        {
            int[] h = FireAt(new Gun(NoSpread(), 1), 1.0, At(300, 0), At(800, 0));
            Assert.True(h[0] > 0);
            Assert.Equal(0, h[1]);
        }

        [Fact]
        public void Rounds_pass_a_dead_aircraft_and_hit_the_one_behind()
        {
            int[] h = FireAt(new Gun(NoSpread(), 1), 1.0, At(300, 0, false), At(800, 0));
            Assert.Equal(0, h[0]);
            Assert.True(h[1] > 0);
        }

        [Fact]
        public void A_round_hits_the_nearer_of_two_close_aircraft()
        {
            int[] h = FireAt(new Gun(NoSpread(), 1), 1.0, At(300, 4), At(300, 1));
            Assert.Equal(0, h[0]);
            Assert.True(h[1] > 0);
        }
}
}
