using System.Collections.Generic;
using FlightCore.Atmosphere;
using FlightCore.Math;

namespace FlightCore.Combat
{
    public enum MissileStatus { Flying, Hit, Missed, Expired }

    /// <summary>
    /// One missile in flight: 3-DOF physics (MissileDynamics), infrared seeker, proportional navigation and proximity
    /// fuze.
    /// <para>
    /// Seeker: it looks along a track direction (at first, toward the target) and sees, within its field of view
    /// (SeekerFovRad), the target (when alive; brightness by aspect, Infrared.AircraftIntensity) and any decoys
    /// (flares). It steers by proportional navigation on the intensity-weighted centre of those (position and
    /// velocity) and turns its track direction to that centre, so a flare drifting away from the target pulls the
    /// aim point after it and, once the target is outside the field of view, takes the missile with it. When the
    /// field of view goes empty (the flare burnt out or fell away), the seeker searches its whole gimbal cone and
    /// locks the target again if it is there (reacquisition), so a flare dropped too early only costs some time.
    /// Angle noise
    /// (SeekerNoiseRad, smoothed with SeekerNoiseTauS) is added to the measured line-of-sight rate. Guidance stops
    /// for good (Guided false, zero lateral command) when the search finds nothing, or when the target itself
    /// leaves the gimbal cone or its line of sight turns faster than the track rate (an aim point pulled there by a
    /// flare instead sends the seeker searching), or the target is dropped or dead.
    /// Decoyed is true while the target makes up less than half of what the seeker sees; WasDecoyed latches it.
    /// Flare rejection: the seeker remembers the tracked point's speed (smoothed) and drops for good any source that
    /// stays slower than that by more than SeekerRejectDeltaMps for SeekerRejectDelayS, so a flare only has the
    /// short time before it slows down to pull the seeker off.
    /// </para>
    /// <para>
    /// Fuze: after the arming time, the closest approach to the target (never to a flare) is found on the path
    /// seen from the target during each step; when the missile has passed its closest point within the fuze
    /// radius, a seeded draw against the kill probability decides Hit or Missed. Expired after MaxFlightS or below
    /// MinSpeedMps.
    /// </para>
    /// </summary>
    /// <summary>An aircraft as a missile sees it in one step (positions before and after, velocity, tail direction).</summary>
    public struct AirBody
    {
        public Vec3 BeforeNed;
        public Vec3 AfterNed;
        public Vec3 VelocityNed;
        public Vec3 TailDirNed;
        public bool Alive;
        /// <summary>Side (team) of the aircraft; a missile can be told to ignore one side (its own).</summary>
        public int Side;
    }

    public sealed class Missile
    {
        private static readonly IReadOnlyList<IrSource> NoDecoys = new IrSource[0];

        private readonly MissileConfig _c;
        private readonly SeededRandom _rng;
        private MissileState _s;
        private Vec3 _track;      // unit vector the seeker looks along (valid once _hasTrack)
        private bool _hasTrack;
        private Vec3 _noise;      // smoothed angle noise, perpendicular to the line of sight (rad)
        private double _speedEst; // remembered speed of the tracked point (m/s)
        private readonly Dictionary<int, double> _slowS = new Dictionary<int, double>();
        private readonly HashSet<int> _rejected = new HashSet<int>();
        private const int TargetId = -1;
        private const int OtherAircraftId = -100; // other aircraft are seen as sources -100 - index
        private readonly AirBody[] _one = new AirBody[1];
        private readonly List<IrSource> _sources = new List<IrSource>();

        public Missile(MissileConfig config, MissileState launch, bool guided, ulong seed)
        {
            _c = config;
            _s = launch;
            Guided = guided;
            _rng = new SeededRandom(seed);
            ClosestM = double.MaxValue;
            FuzedIndex = -1;
        }

        public MissileState State { get { return _s; } }
        public MissileStatus Status { get; private set; }
        public bool Guided { get; private set; }
        /// <summary>Closest distance to the target so far (m).</summary>
        public double ClosestM { get; private set; }
        /// <summary>True while the target is less than half of what the seeker sees (a flare has taken over).</summary>
        public bool Decoyed { get; private set; }
        /// <summary>True once Decoyed has been true (stays true after a reacquisition).</summary>
        public bool WasDecoyed { get; private set; }
        /// <summary>Index (in the bodies given to Step) of the aircraft the fuze went off at, or -1.</summary>
        public int FuzedIndex { get; private set; }
        /// <summary>The point the seeker steered at on its last guided step.</summary>
        public Vec3 AimPointNed { get; private set; }

        public void DropTarget()
        {
            Guided = false;
        }

        /// <summary>No decoys; the target's tail is taken to point against its velocity.</summary>
        public void Step(Vec3 targetBeforeNed, Vec3 targetAfterNed, Vec3 targetVelNed, bool targetAlive,
                         IAtmosphere atm, double gravity, double dt)
        {
            Step(targetBeforeNed, targetAfterNed, targetVelNed, -targetVelNed, targetAlive, NoDecoys, atm, gravity,
                 dt);
        }

        public void Step(Vec3 targetBeforeNed, Vec3 targetAfterNed, Vec3 targetVelNed, Vec3 targetTailDirNed,
                         bool targetAlive, IReadOnlyList<IrSource> decoys, IAtmosphere atm, double gravity, double dt)
        {
            _one[0] = new AirBody
            {
                BeforeNed = targetBeforeNed, AfterNed = targetAfterNed, VelocityNed = targetVelNed,
                TailDirNed = targetTailDirNed, Alive = targetAlive
            };
            Step(_one, 0, -1, decoys, atm, gravity, dt);
        }

        /// <summary>
        /// One step among several aircraft (a match): bodies[targetIndex] is the aircraft the missile was fired at;
        /// every other living aircraft except the launcher is seen by the seeker as an infrared source (with the
        /// decoys), and the fuze works on any living aircraft except the launcher, the first in the list that meets
        /// the fuze condition (<see cref="FuzedIndex"/>). When the target is gone the missile flies on unguided.
        /// </summary>
        /// <param name="ignoreSide">Aircraft of this side are neither seen nor fuzed on (-1: none). A match passes
        /// the launcher's team when missiles must not hit friends.</param>
        public void Step(IReadOnlyList<AirBody> bodies, int targetIndex, int launcherIndex,
                         IReadOnlyList<IrSource> decoys, IAtmosphere atm, double gravity, double dt,
                         int ignoreSide = -1)
        {
            if (Status != MissileStatus.Flying) return;
            AirBody target = bodies[targetIndex];
            if (!target.Alive) Guided = false;

            Vec3 cmd = new Vec3(0.0, 0.0, 0.0);
            if (Guided)
            {
                _sources.Clear();
                if (decoys != null) _sources.AddRange(decoys);
                for (int k = 0; k < bodies.Count; k++)
                {
                    AirBody o = bodies[k];
                    if (k == targetIndex || k == launcherIndex || !o.Alive || o.Side == ignoreSide) continue;
                    _sources.Add(new IrSource
                    {
                        PositionNed = o.BeforeNed, VelocityNed = o.VelocityNed,
                        Intensity = Infrared.AircraftIntensity(_c.Ir, o.TailDirNed, _s.PositionNed - o.BeforeNed),
                        Id = OtherAircraftId - k
                    });
                }
                cmd = Seek(target.BeforeNed, target.VelocityNed, target.TailDirNed, _sources, gravity, dt);
            }

            Vec3 before = _s.PositionNed;
            _s = MissileDynamics.Step(_s, cmd, _c, atm, gravity, dt);

            if (target.Alive)
            {
                double closest = HitTest.ClosestDistance(before - target.BeforeNed, _s.PositionNed - target.AfterNed);
                if (closest < ClosestM) ClosestM = closest;
            }
            if (_s.TimeS >= _c.ArmTimeS)
            {
                for (int k = 0; k < bodies.Count; k++)
                {
                    AirBody o = bodies[k];
                    if (k == launcherIndex || !o.Alive || o.Side == ignoreSide) continue;
                    Vec3 a = before - o.BeforeNed, b = _s.PositionNed - o.AfterNed;
                    double closest = HitTest.ClosestDistance(a, b);
                    bool passed = b.Length > closest + 1e-9;
                    if (passed && closest <= _c.FuzeRadiusM)
                    {
                        FuzedIndex = k;
                        Status = _rng.NextDouble() < Guidance.KillProbability(_c, closest)
                            ? MissileStatus.Hit : MissileStatus.Missed;
                        return;
                    }
                }
            }
            if (_s.TimeS >= _c.MaxFlightS - 1e-9 || _s.VelocityNed.Length < _c.MinSpeedMps)
                Status = MissileStatus.Expired;
        }

        // Lateral acceleration command toward the intensity-weighted centre of the field of view; clears Guided when
        // the seeker loses it.
        private Vec3 Seek(Vec3 targetPos, Vec3 targetVel, Vec3 targetTail, IReadOnlyList<IrSource> decoys,
                          double gravity, double dt)
        {
            Vec3 zero = new Vec3(0.0, 0.0, 0.0);
            Vec3 pos = _s.PositionNed;
            if (!_hasTrack)
            {
                Vec3 toTarget = targetPos - pos;
                double d = toTarget.Length;
                _track = d > 1e-9 ? toTarget / d : (_s.VelocityNed.Length > 1e-9
                    ? _s.VelocityNed / _s.VelocityNed.Length : new Vec3(1.0, 0.0, 0.0));
                _hasTrack = true;
                _speedEst = targetVel.Length;
            }

            double cosFov = System.Math.Cos(_c.SeekerFovRad);
            double sumW = 0.0, targetW = 0.0;
            Vec3 sumP = zero, sumV = zero;
            bool targetSeen = InView(targetPos - pos, cosFov) && !Rejected(TargetId, targetVel, dt);
            if (targetSeen)
            {
                double w = Infrared.AircraftIntensity(_c.Ir, targetTail, pos - targetPos);
                sumW += w;
                targetW = w;
                sumP = sumP + targetPos * w;
                sumV = sumV + targetVel * w;
            }
            for (int i = 0; i < decoys.Count; i++)
            {
                IrSource s = decoys[i];
                if (s.Intensity <= 0.0 || !InView(s.PositionNed - pos, cosFov)) continue;
                if (s.Id != 0 && Rejected(s.Id, s.VelocityNed, dt)) continue;
                sumW += s.Intensity;
                if (s.IsTarget) targetW += s.Intensity;
                sumP = sumP + s.PositionNed * s.Intensity;
                sumV = sumV + s.VelocityNed * s.Intensity;
            }
            if (sumW <= 0.0 && Guidance.InSeekerCone(_s.VelocityNed, targetPos - pos, _c.SeekerGimbalRad)
                && (targetPos - pos).Length > 1e-9 && !_rejected.Contains(TargetId))
            {
                // Reacquisition: nothing in view, but the target is within the gimbal cone: look at it again.
                _track = (targetPos - pos) / (targetPos - pos).Length;
                double w = Infrared.AircraftIntensity(_c.Ir, targetTail, pos - targetPos);
                sumW = w;
                targetW = w;
                sumP = targetPos * w;
                sumV = targetVel * w;
            }
            if (sumW <= 0.0)
            {
                Guided = false;
                return zero;
            }

            Vec3 aim = sumP / sumW, aimVel = sumV / sumW;
            AimPointNed = aim;
            if (_c.SeekerSpeedTauS > 0.0)
                _speedEst += (aimVel.Length - _speedEst) * (1.0 - System.Math.Exp(-dt / _c.SeekerSpeedTauS));
            else _speedEst = aimVel.Length;
            Decoyed = targetW < 0.5 * sumW;
            if (Decoyed) WasDecoyed = true;
            Vec3 relPos = aim - pos, relVel = aimVel - _s.VelocityNed;
            double r = relPos.Length;
            if (r > 1e-9) _track = relPos / r;

            if (!Trackable(relPos, relVel))
            {
                // The aim point got away (typically a flare passed close by). If it was not the target alone, search
                // for the target as on an empty field of view; otherwise the track is lost for good.
                Vec3 tRel = targetPos - pos, tVel = targetVel - _s.VelocityNed;
                if (targetW >= sumW || tRel.Length <= 1e-9 || !Trackable(tRel, tVel))
                {
                    Guided = false;
                    return zero;
                }
                aim = targetPos;
                AimPointNed = aim;
                Decoyed = false;
                relPos = tRel;
                relVel = tVel;
                r = relPos.Length;
                _track = relPos / r;
            }
            Vec3 cmd = Guidance.ProportionalNavigation(relPos, relVel, _c.NavConstant);
            if (_c.SeekerNoiseRad > 0.0 && r > 1e-6) cmd = cmd + NoiseCommand(relPos / r, relPos, relVel, dt);
            return cmd - new Vec3(0.0, 0.0, gravity); // also hold up against gravity
        }

        private bool Trackable(Vec3 relPos, Vec3 relVel)
        {
            return Guidance.InSeekerCone(_s.VelocityNed, relPos, _c.SeekerGimbalRad)
                   && Guidance.LineOfSightRate(relPos, relVel) <= _c.SeekerRateRadPerS;
        }

        // Flare rejection: a source that stays slower than the remembered speed by more than the threshold for the
        // delay is not counted again. The target is checked the same way (it does not slow down).
        private bool Rejected(int id, Vec3 vel, double dt)
        {
            if (_rejected.Contains(id)) return true;
            if (_speedEst - vel.Length > _c.SeekerRejectDeltaMps)
            {
                double t;
                _slowS.TryGetValue(id, out t);
                t += dt;
                _slowS[id] = t;
                if (t > _c.SeekerRejectDelayS + 1e-9)
                {
                    _rejected.Add(id);
                    return true;
                }
            }
            else _slowS[id] = 0.0;
            return false;
        }

        private bool InView(Vec3 rel, double cosFov)
        {
            double d = rel.Length;
            return d > 1e-9 && Vec3.Dot(rel, _track) / d >= cosFov;
        }

        // The seeker's angle noise moves the measured line of sight; its rate, times N Vc, adds to the PN command.
        private Vec3 NoiseCommand(Vec3 los, Vec3 relPos, Vec3 relVel, double dt)
        {
            Vec3 e1 = Vec3.Cross(los, System.Math.Abs(los.Z) < 0.9 ? new Vec3(0.0, 0.0, 1.0) : new Vec3(1.0, 0.0, 0.0));
            e1 = e1 / e1.Length;
            Vec3 e2 = Vec3.Cross(los, e1);
            Vec3 draw = (e1 * _rng.NextGaussian() + e2 * _rng.NextGaussian()) * _c.SeekerNoiseRad;
            Vec3 prev = _noise - los * Vec3.Dot(_noise, los);
            double k = _c.SeekerNoiseTauS > 0.0 ? 1.0 - System.Math.Exp(-dt / _c.SeekerNoiseTauS) : 1.0;
            _noise = prev + (draw - prev) * k;
            Vec3 rate = (_noise - prev) / dt;
            double vc = -Vec3.Dot(relPos, relVel) / relPos.Length;
            return rate * (_c.NavConstant * vc);
        }
    }
}
