using FlightCore.Atmosphere;
using FlightCore.Math;

namespace FlightCore.Combat
{
    public enum MissileStatus { Flying, Hit, Missed, Expired }

    /// <summary>
    /// One missile in flight: 3-DOF physics (MissileDynamics), seeker, proportional navigation and proximity fuze.
    /// <para>
    /// Seeker: guidance stops for good (Guided false, zero lateral command, flies straight) once the target leaves the
    /// gimbal cone or the line of sight turns faster than the track rate, or the target is dropped or dead.
    /// Fuze: after the arming time, the closest approach is found on the path seen from the target during each step
    /// (both move), so a fast pass cannot slip between steps. When the missile has passed its closest point within the
    /// fuze radius, a seeded draw against the kill probability decides Hit or Missed. Expired after MaxFlightS or
    /// below MinSpeedMps.
    /// </para>
    /// </summary>
    public sealed class Missile
    {
        private readonly MissileConfig _c;
        private readonly SeededRandom _rng;
        private MissileState _s;

        public Missile(MissileConfig config, MissileState launch, bool guided, ulong seed)
        {
            _c = config;
            _s = launch;
            Guided = guided;
            _rng = new SeededRandom(seed);
            ClosestM = double.MaxValue;
        }

        public MissileState State { get { return _s; } }
        public MissileStatus Status { get; private set; }
        public bool Guided { get; private set; }
        /// <summary>Closest distance to the target so far (m).</summary>
        public double ClosestM { get; private set; }

        public void DropTarget()
        {
            Guided = false;
        }

        public void Step(Vec3 targetBeforeNed, Vec3 targetAfterNed, Vec3 targetVelNed, bool targetAlive,
                         IAtmosphere atm, double gravity, double dt)
        {
            if (Status != MissileStatus.Flying) return;
            if (!targetAlive) Guided = false;

            Vec3 cmd = new Vec3(0.0, 0.0, 0.0);
            if (Guided)
            {
                Vec3 relPos = targetBeforeNed - _s.PositionNed;
                Vec3 relVel = targetVelNed - _s.VelocityNed;
                if (!Guidance.InSeekerCone(_s.VelocityNed, relPos, _c.SeekerGimbalRad)
                    || Guidance.LineOfSightRate(relPos, relVel) > _c.SeekerRateRadPerS)
                    Guided = false;
                else
                    cmd = Guidance.ProportionalNavigation(relPos, relVel, _c.NavConstant)
                          - new Vec3(0.0, 0.0, gravity); // also hold up against gravity
            }

            Vec3 before = _s.PositionNed;
            _s = MissileDynamics.Step(_s, cmd, _c, atm, gravity, dt);

            if (targetAlive)
            {
                Vec3 a = before - targetBeforeNed, b = _s.PositionNed - targetAfterNed;
                double closest = HitTest.ClosestDistance(a, b);
                if (closest < ClosestM) ClosestM = closest;
                bool passed = b.Length > closest + 1e-9;
                if (_s.TimeS >= _c.ArmTimeS && passed && closest <= _c.FuzeRadiusM)
                {
                    Status = _rng.NextDouble() < Guidance.KillProbability(_c, closest)
                        ? MissileStatus.Hit : MissileStatus.Missed;
                    return;
                }
            }
            if (_s.TimeS >= _c.MaxFlightS - 1e-9 || _s.VelocityNed.Length < _c.MinSpeedMps)
                Status = MissileStatus.Expired;
        }
    }
}
