using FlightCore.Atmosphere;
using FlightCore.Combat;
using FlightCore.Dynamics;
using FlightCore.Math;
using FlightCore.Session;
using NUnit.Framework;

namespace FlightSim.Tests
{
    public class WeaponsRangeTests
    {
        private const double Deg = System.Math.PI / 180.0;

        private static FlightSession NewSession()
        {
            return new FlightSession(FlightDataLoader.LoadF16(), new Isa1976(), 0.30, 150.0, 3000.0);
        }

        private static (FlightSession player, WeaponsRange range) NewRange()
        {
            FlightSession player = NewSession();
            var range = new WeaponsRange(player, NewSession(), new GunConfig(), new MissileConfig(), 1);
            return (player, range);
        }

        private static void Run(FlightSession player, double seconds)
        {
            int n = (int)System.Math.Round(seconds / 0.1);
            for (int i = 0; i < n; i++) player.Advance(0.1);
        }

        private static Vec3 Nose(FlightSession s)
        {
            return s.Sim.State.Attitude.RotateBodyToEarth(new Vec3(1.0, 0.0, 0.0));
        }

        // Puts the target on the gun line (the nose is above the flight path by the angle of attack).
        private static void PlaceOnBoresight(FlightSession player, WeaponsRange range, double distanceM)
        {
            range.PlaceTarget(player.Sim.State.PositionNed + Nose(player) * distanceM, player.Sim.Outputs().Psi);
        }

        private static double HorizontalDistance(Vec3 a, Vec3 b)
        {
            double dx = a.X - b.X, dy = a.Y - b.Y;
            return System.Math.Sqrt(dx * dx + dy * dy);
        }

        [Test]
        public void Target_starts_1500_m_ahead_at_the_same_altitude_and_heading()
        {
            (FlightSession player, WeaponsRange range) = NewRange();
            Vec3 p = player.Sim.State.PositionNed, t = range.Target.Sim.State.PositionNed;
            Assert.That(t.X - p.X, Is.EqualTo(1500.0).Within(1e-6)); // the player starts heading north
            Assert.That(t.Y - p.Y, Is.EqualTo(0.0).Within(1e-6));
            Assert.That(t.Z, Is.EqualTo(p.Z).Within(1e-6));
            Assert.That(range.Target.Sim.Outputs().Psi, Is.EqualTo(player.Sim.Outputs().Psi).Within(1e-9));
            Assert.That(range.Target.Sim.Outputs().Tas, Is.EqualTo(150.0).Within(1e-6));
            Assert.That(range.TargetAlive, Is.True);
            Assert.That(range.Maneuver, Is.EqualTo(TargetManeuver.Straight));
        }

        [Test]
        public void Target_placed_on_another_heading_points_that_way()
        {
            (FlightSession player, WeaponsRange range) = NewRange();
            range.PlaceTarget(new Vec3(0.0, 0.0, -3000.0), 90.0 * Deg);
            Vec3 v = range.Target.Sim.State.Attitude.RotateBodyToEarth(range.Target.Sim.State.VelocityBody);
            Assert.That(v.Y, Is.EqualTo(150.0).Within(1.0)); // flying east
            Assert.That(System.Math.Abs(v.X), Is.LessThan(1.0));
            Assert.That(range.Target.Sim.Outputs().Psi, Is.EqualTo(90.0 * Deg).Within(1e-9));
        }

        [Test]
        public void Gun_hits_destroy_the_target_and_it_comes_back_after_3_s()
        {
            (FlightSession player, WeaponsRange range) = NewRange();
            PlaceOnBoresight(player, range, 300.0);
            range.Trigger = true;
            int steps = 0;
            while (range.TargetAlive && steps < 200)
            {
                player.Advance(0.01);
                steps++;
            }
            Assert.That(range.TargetAlive, Is.False, "not destroyed in 2 s of firing");
            Assert.That(range.TargetHits, Is.EqualTo(10));
            range.Trigger = false;
            Run(player, 2.9);
            Assert.That(range.TargetAlive, Is.False);
            Run(player, 0.2);
            Assert.That(range.TargetAlive, Is.True);
            Vec3 p = player.Sim.State.PositionNed, t = range.Target.Sim.State.PositionNed;
            Assert.That(HorizontalDistance(p, t), Is.EqualTo(1500.0).Within(5.0));
            Assert.That(t.Z, Is.EqualTo(p.Z).Within(1e-6));
        }

        [Test]
        public void Locked_missile_hits_a_straight_target()
        {
            (FlightSession player, WeaponsRange range) = NewRange();
            Assert.That(range.Locked, Is.True);
            range.FireMissile();
            Missile m = range.Missiles[0];
            Assert.That(m.Guided, Is.True);
            for (int i = 0; i < 150 && m.Status == MissileStatus.Flying; i++) player.Advance(0.1);
            Assert.That(m.Status, Is.EqualTo(MissileStatus.Hit).Or.EqualTo(MissileStatus.Missed));
            Assert.That(m.ClosestM, Is.LessThan(10.0));
        }

        [Test]
        public void Missile_without_lock_flies_straight_and_expires()
        {
            (FlightSession player, WeaponsRange range) = NewRange();
            range.PlaceTargetAhead(-1500.0);
            Assert.That(range.Locked, Is.False);
            range.FireMissile();
            Missile m = range.Missiles[0];
            Assert.That(m.Guided, Is.False);
            int steps = 0;
            while (m.Status == MissileStatus.Flying && steps < 3100)
            {
                player.Advance(0.01);
                steps++;
                Vec3 p = m.State.PositionNed, v = m.State.VelocityNed;
                Assert.That(double.IsNaN(p.X + p.Y + p.Z + v.X + v.Y + v.Z), Is.False);
                Assert.That(m.Guided, Is.False);
            }
            Assert.That(m.Status, Is.EqualTo(MissileStatus.Expired));
        }

        [Test]
        public void Target_destroyed_while_missile_in_flight_missile_goes_unguided()
        {
            (FlightSession player, WeaponsRange range) = NewRange();
            range.FireMissile();
            Missile m = range.Missiles[0];
            Assert.That(m.Guided, Is.True);
            player.Advance(0.1);
            PlaceOnBoresight(player, range, 300.0); // moving the target also drops the missile's track
            Assert.That(m.Guided, Is.False);

            (FlightSession player2, WeaponsRange range2) = NewRange();
            PlaceOnBoresight(player2, range2, 2000.0);
            range2.FireMissile();
            Missile m2 = range2.Missiles[0];
            Assert.That(m2.Guided, Is.True);
            PlaceOnBoresight(player2, range2, 250.0);
            range2.FireMissile(); // second missile tracks the near target; the gun kills it first
            Missile m3 = range2.Missiles[1];
            range2.Trigger = true;
            int steps = 0;
            while (range2.TargetAlive && steps < 100)
            {
                player2.Advance(0.01);
                steps++;
            }
            Assert.That(range2.TargetAlive, Is.False);
            Assert.That(m3.Guided, Is.False);
            Assert.That(m3.Status, Is.EqualTo(MissileStatus.Flying));
            range2.Trigger = false;
            Run(player2, 4.0); // target back 1.5 km ahead: the missile does not turn after it
            Assert.That(range2.TargetAlive, Is.True);
            Assert.That(m3.Guided, Is.False);
            Assert.That(m3.State.LateralAccelNed.Length, Is.LessThan(1e-6));
        }

        [Test]
        public void Bullets_do_not_hit_a_destroyed_target()
        {
            (FlightSession player, WeaponsRange range) = NewRange();
            PlaceOnBoresight(player, range, 300.0);
            range.Trigger = true;
            Run(player, 1.0);
            Assert.That(range.TargetAlive, Is.False);
            Assert.That(range.TargetHits, Is.EqualTo(10));
        }

        [Test]
        public void Break_turn_pulls_as_hard_as_the_alpha_limit_allows()
        {
            (FlightSession player, WeaponsRange range) = NewRange();
            range.ToggleManeuver();
            Assert.That(range.Maneuver, Is.EqualTo(TargetManeuver.BreakRight));
            // 7 G is asked for, but at 150 m/s the angle-of-attack limit allows only about 4 G (headless: peak 4.0 G
            // after 1 s, 3.4 G at 3 s, alpha held near 21 deg).
            double peak = 0.0;
            for (int i = 0; i < 30; i++)
            {
                player.Advance(0.1);
                peak = System.Math.Max(peak, range.Target.Sim.Outputs().LoadFactorG);
            }
            FlightOutputs o = range.Target.Sim.Outputs();
            Assert.That(peak, Is.GreaterThanOrEqualTo(3.5));
            Assert.That(range.Target.Autopilot.Status.AlphaLimited, Is.True);
            Assert.That(o.Phi, Is.GreaterThanOrEqualTo(60.0 * Deg));
            range.ToggleManeuver();
            Assert.That(range.Maneuver, Is.EqualTo(TargetManeuver.Straight));
            range.ToggleManeuver();
            Assert.That(range.Maneuver, Is.EqualTo(TargetManeuver.BreakLeft));
            Run(player, 4.0);
            Assert.That(range.Target.Sim.Outputs().Phi, Is.LessThanOrEqualTo(-60.0 * Deg));
        }

        [Test]
        public void Holding_G_drops_target_flares()
        {
            (FlightSession player, WeaponsRange range) = NewRange();
            Assert.That(range.TargetFlares.Left, Is.EqualTo(new IrConfig().Flares));
            range.DropFlares = true;
            for (int i = 0; i <= 100; i++) player.Advance(0.01); // 0 .. 1.0 s: the press's pairs at 0 and 0.3 s, then held at 0.8 s
            Assert.That(range.TargetFlares.Flares.Count, Is.EqualTo(6));
            Assert.That(range.TargetFlares.Left, Is.EqualTo(new IrConfig().Flares - 6));
        }

        [Test]
        public void Reset_clears_flares_and_refills()
        {
            (FlightSession player, WeaponsRange range) = NewRange();
            range.DropFlares = true;
            Run(player, 0.6);
            player.Reset();
            range.Reset();
            Assert.That(range.TargetFlares.Flares.Count, Is.EqualTo(0));
            Assert.That(range.TargetFlares.Left, Is.EqualTo(new IrConfig().Flares));
            Assert.That(range.DropFlares, Is.False);
        }

        [Test]
        public void Flares_can_decoy_a_missile()
        {
            int decoyed = 0;
            for (ulong seed = 1; seed <= 20; seed++)
            {
                FlightSession player = NewSession();
                var range = new WeaponsRange(player, NewSession(), new GunConfig(), new MissileConfig(), seed);
                Assert.That(range.Locked, Is.True);
                range.FireMissile();
                Missile m = range.Missiles[0];
                bool evading = false;
                for (int i = 0; i < 1500 && m.Status == MissileStatus.Flying; i++)
                {
                    Vec3 rel = range.Target.Sim.State.PositionNed - m.State.PositionNed;
                    double closing = Vec3.Dot(rel, m.State.VelocityNed) / rel.Length;
                    if (!evading && closing > 1.0 && rel.Length / closing <= 1.5)
                    {
                        evading = true;
                        range.ToggleManeuver();
                        range.DropFlares = true;
                    }
                    player.Advance(0.01);
                }
                if (m.WasDecoyed) decoyed++;
            }
            Assert.That(decoyed, Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public void Only_six_missiles()
        {
            (FlightSession player, WeaponsRange range) = NewRange();
            Assert.That(range.MissilesLeft, Is.EqualTo(6));
            for (int i = 0; i < 7; i++) range.FireMissile();
            Assert.That(range.Missiles.Count, Is.EqualTo(6));
            Assert.That(range.MissilesLeft, Is.EqualTo(0));
        }

        [Test]
        public void Reset_clears_shots_and_refills()
        {
            (FlightSession player, WeaponsRange range) = NewRange();
            PlaceOnBoresight(player, range, 300.0);
            range.FireMissile();
            range.Trigger = true;
            Run(player, 0.3); // rounds reach 300 m after 0.25 s
            Assert.That(range.Gun.Bullets.Count, Is.GreaterThan(0));
            Assert.That(range.TargetHits, Is.GreaterThan(0));
            range.ToggleManeuver();

            player.Reset();
            range.Reset();
            Assert.That(range.Gun.Bullets.Count, Is.EqualTo(0));
            Assert.That(range.Gun.RoundsLeft, Is.EqualTo(511));
            Assert.That(range.Missiles.Count, Is.EqualTo(0));
            Assert.That(range.MissilesLeft, Is.EqualTo(6));
            Assert.That(range.TargetHits, Is.EqualTo(0));
            Assert.That(range.Trigger, Is.False);
            Assert.That(range.TargetAlive, Is.True);
            Assert.That(range.Maneuver, Is.EqualTo(TargetManeuver.Straight));
            Vec3 p = player.Sim.State.PositionNed, t = range.Target.Sim.State.PositionNed;
            Assert.That(t.X - p.X, Is.EqualTo(1500.0).Within(1e-6));
        }
    }
}
