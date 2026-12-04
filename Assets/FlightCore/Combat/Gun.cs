using System.Collections.Generic;
using FlightCore.Dynamics;
using FlightCore.Math;

namespace FlightCore.Combat
{
    public struct Bullet
    {
        public Vec3 PositionNed;
        public Vec3 VelocityNed;
        public double AgeS;
        public bool Tracer;
    }

    /// <summary>
    /// Gun fixed along the body x axis. Rounds leave the shooter's centre of gravity with the shooter's velocity plus
    /// the muzzle speed along the (slightly dispersed) nose direction, then fall under gravity with no drag.
    /// A hit is the bullet's path, seen from the target (both move during the step), passing within the hit radius
    /// of the target's centre, so a fast round cannot slip through between steps.
    /// </summary>
    public sealed class Gun
    {
        private readonly GunConfig _c;
        private readonly SeededRandom _rng;
        private readonly List<Bullet> _bullets = new List<Bullet>();
        private double _due;      // rounds owed by the rate of fire, carried between steps
        private int _fired;

        public Gun(GunConfig config, ulong seed)
        {
            _c = config;
            _rng = new SeededRandom(seed);
            RoundsLeft = config.Rounds;
        }

        public int RoundsLeft { get; private set; }
        public IReadOnlyList<Bullet> Bullets { get { return _bullets; } }

        /// <summary>Fires (while trigger), moves the rounds dt, removes hits and expired rounds. Returns hits this step.</summary>
        public int Step(bool trigger, in AircraftState shooter, Vec3 targetBeforeNed, Vec3 targetAfterNed,
                        bool targetAlive, double gravity, double dt)
        {
            if (trigger && RoundsLeft > 0)
            {
                _due += _c.RoundsPerSecond * dt;
                while (_due >= 1.0 - 1e-9 && RoundsLeft > 0)
                {
                    _due -= 1.0;
                    Fire(shooter);
                }
            }
            else _due = 0.0;

            int hits = 0;
            var g = new Vec3(0.0, 0.0, gravity);
            for (int i = _bullets.Count - 1; i >= 0; i--)
            {
                Bullet b = _bullets[i];
                Vec3 p0 = b.PositionNed;
                b.PositionNed = p0 + b.VelocityNed * dt + g * (0.5 * dt * dt);
                b.VelocityNed = b.VelocityNed + g * dt;
                b.AgeS += dt;
                if (targetAlive
                    && HitTest.ClosestDistance(p0 - targetBeforeNed, b.PositionNed - targetAfterNed) <= _c.HitRadiusM)
                {
                    hits++;
                    _bullets.RemoveAt(i);
                    continue;
                }
                if (b.AgeS >= _c.LifetimeS - 1e-9) _bullets.RemoveAt(i);
                else _bullets[i] = b;
            }
            return hits;
        }

        public void Reset()
        {
            _bullets.Clear();
            RoundsLeft = _c.Rounds;
            _due = 0.0;
            _fired = 0;
        }

        /// <summary>
        /// Back end of a round's tracer streak drawn as streakS of its travel: never further back than the round has
        /// flown, so a round just fired starts at the muzzle instead of streaking out from behind the shooter.
        /// </summary>
        public static Vec3 StreakTailNed(in Bullet b, double streakS)
        {
            double s = b.AgeS < streakS ? b.AgeS : streakS;
            return b.PositionNed - b.VelocityNed * s;
        }

        private void Fire(in AircraftState shooter)
        {
            Vec3 nose = shooter.Attitude.RotateBodyToEarth(new Vec3(1.0, 0.0, 0.0));
            if (_c.DispersionRad > 0.0)
            {
                Vec3 side = shooter.Attitude.RotateBodyToEarth(new Vec3(0.0, 1.0, 0.0));
                Vec3 down = shooter.Attitude.RotateBodyToEarth(new Vec3(0.0, 0.0, 1.0));
                nose = nose + side * (_rng.NextGaussian() * _c.DispersionRad)
                            + down * (_rng.NextGaussian() * _c.DispersionRad);
                nose = nose / nose.Length;
            }
            _bullets.Add(new Bullet
            {
                PositionNed = shooter.PositionNed,
                VelocityNed = shooter.Attitude.RotateBodyToEarth(shooter.VelocityBody) + nose * _c.MuzzleSpeedMps,
                AgeS = 0.0,
                Tracer = _fired % _c.TracerEvery == 0
            });
            _fired++;
            RoundsLeft--;
        }
    }
}
