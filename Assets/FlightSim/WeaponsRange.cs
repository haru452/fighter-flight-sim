using System.Collections.Generic;
using FlightCore;
using FlightCore.Atmosphere;
using FlightCore.Combat;
using FlightCore.Control;
using FlightCore.Dynamics;
using FlightCore.Math;
using FlightCore.Session;

namespace FlightSim
{
    public enum TargetManeuver { Straight, BreakRight, BreakLeft }

    /// <summary>
    /// Weapons test range (weapons test design): one target aircraft flown by the autopilot, the player's gun and two
    /// missiles. UnityEngine-free. It steps on the player's <see cref="FlightSession.Stepped"/>, so the target, the
    /// rounds and the missiles move with the player's fixed 0.01 s steps, in this order: target, its flares, gun,
    /// missiles (whose infrared seekers see the target and the burning flares).
    /// <para>
    /// The target starts 1.5 km ahead at the player's altitude and heading, at 150 m/s. Ten gun hits or a missile hit
    /// destroy it: it stops, and 3 s later it comes back 1.5 km ahead. Missiles in flight when the target is destroyed
    /// or moved lose it for good: they fly on unguided and cannot fuze on the target that comes back.
    /// </para>
    /// </summary>
    public sealed class WeaponsRange
    {
        public const double TargetSpeedMps = 150.0;
        public const double TargetAheadM = 1500.0;
        public const double RespawnDelayS = 3.0;
        public const int MissileCount = 6; // an F-16 can carry six short-range IR missiles (wingtips and four underwing)
        public const double BreakNz = 7.0;
        public const double BreakBankRad = 80.0 * Units.DegToRad;

        private readonly FlightSession _player;
        private readonly GunConfig _gunConfig;
        private readonly MissileConfig _missileConfig;
        private readonly ulong _seed;
        private readonly IAtmosphere _atm = new Isa1976();
        private readonly List<Missile> _missiles = new List<Missile>();
        private readonly List<int> _missileLife = new List<int>(); // the target life each missile was fired at
        private readonly List<IrSource> _decoys = new List<IrSource>();
        private int _life;              // counts target placements; a missile only sees the life it was fired at
        private int _hitsThisLife;
        private double _deadTimeS;
        private bool _nextBreakRight = true;
        private int _fired;

        public WeaponsRange(FlightSession player, FlightSession target, GunConfig gun, MissileConfig missile, ulong seed)
        {
            _player = player;
            Target = target;
            _gunConfig = gun;
            _missileConfig = missile;
            _seed = seed;
            Gun = new Gun(gun, seed);
            TargetFlares = new FlareDispenser(missile.Ir, seed * 7919UL + 17UL);
            target.Autopilot = new Autopilot(new AutopilotGains(), new AutopilotLimits { MaxBankRad = BreakBankRad },
                                             target.TrimControls);
            target.Sas.Enabled = true;
            player.Stepped += OnPlayerStepped;
            MissilesLeft = MissileCount;
            PlaceTargetAhead(TargetAheadM);
        }

        public FlightSession Target { get; }
        public Gun Gun { get; }
        /// <summary>Missiles fired since the last Reset (finished ones stay, with their result).</summary>
        public IReadOnlyList<Missile> Missiles { get { return _missiles; } }
        public int MissilesLeft { get; private set; }
        /// <summary>Gun hits on the target since the last Reset.</summary>
        public int TargetHits { get; private set; }
        /// <summary>Gun hits on the target now flying (it is destroyed at <see cref="HitsToKill"/>).</summary>
        public int HitsOnThisTarget { get { return _hitsThisLife; } }
        public int HitsToKill { get { return _gunConfig.HitsToKill; } }
        public bool TargetAlive { get; private set; }
        public TargetManeuver Maneuver { get; private set; }
        /// <summary>Gun trigger, held while true.</summary>
        public bool Trigger { get; set; }
        /// <summary>The target's flares (30, see IrConfig).</summary>
        public FlareDispenser TargetFlares { get; }
        /// <summary>The missile (and seeker / flare) settings in use.</summary>
        public MissileConfig MissileSettings { get { return _missileConfig; } }
        /// <summary>Target flare button (G key): a press drops two pairs 0.3 s apart, holding then a pair every 0.5 s.</summary>
        public bool DropFlares { get; set; }

        /// <summary>The seeker would see the target: within the gimbal angle of the nose and the lock range.</summary>
        public bool Locked
        {
            get
            {
                if (!TargetAlive) return false;
                AircraftState p = _player.Sim.State;
                Vec3 rel = Target.Sim.State.PositionNed - p.PositionNed;
                return rel.Length <= _missileConfig.LockRangeM
                       && Guidance.InSeekerCone(p.Attitude.RotateBodyToEarth(new Vec3(1.0, 0.0, 0.0)), rel,
                                                _missileConfig.SeekerGimbalRad);
            }
        }

        /// <summary>Fires one missile from ahead of the nose; it guides only if <see cref="Locked"/>.</summary>
        public void FireMissile()
        {
            if (MissilesLeft <= 0) return;
            AircraftState p = _player.Sim.State;
            Vec3 nose = p.Attitude.RotateBodyToEarth(new Vec3(1.0, 0.0, 0.0));
            var launch = new MissileState
            {
                PositionNed = p.PositionNed + nose * _missileConfig.LaunchAheadM,
                VelocityNed = p.Attitude.RotateBodyToEarth(p.VelocityBody),
                MassKg = _missileConfig.LaunchMassKg
            };
            _fired++;
            _missiles.Add(new Missile(_missileConfig, launch, Locked, _seed * 1000003UL + (ulong)_fired));
            _missileLife.Add(_life);
            MissilesLeft--;
        }

        /// <summary>Straight -> break right -> straight -> break left -> straight ...</summary>
        public void ToggleManeuver()
        {
            if (Maneuver != TargetManeuver.Straight)
            {
                HoldStraight();
                return;
            }
            Maneuver = _nextBreakRight ? TargetManeuver.BreakRight : TargetManeuver.BreakLeft;
            _nextBreakRight = !_nextBreakRight;
            double bank = Maneuver == TargetManeuver.BreakRight ? BreakBankRad : -BreakBankRad;
            Target.Command = AutopilotCommand.InnerLoop(BreakNz, bank, TargetSpeedMps);
        }

        /// <summary>Puts the target the given distance ahead of the player (negative: behind), same altitude and heading.</summary>
        public void PlaceTargetAhead(double distanceM)
        {
            Vec3 p = _player.Sim.State.PositionNed;
            double psi = _player.Sim.Outputs().Psi;
            PlaceTarget(new Vec3(p.X + distanceM * System.Math.Cos(psi), p.Y + distanceM * System.Math.Sin(psi), p.Z),
                        psi);
        }

        /// <summary>Puts a new target, flying straight and level at 150 m/s, at the position and heading.</summary>
        public void PlaceTarget(Vec3 positionNed, double headingRad)
        {
            DropMissiles();
            Target.Restart(positionNed, headingRad);
            TargetAlive = true;
            _hitsThisLife = 0;
            _deadTimeS = 0.0;
            HoldStraight();
        }

        /// <summary>Clears rounds and missiles, refills them, and puts the target back ahead (call after the player's Reset).</summary>
        public void Reset()
        {
            Gun.Reset();
            TargetFlares.Reset();
            DropFlares = false;
            _missiles.Clear();
            _missileLife.Clear();
            MissilesLeft = MissileCount;
            TargetHits = 0;
            Trigger = false;
            _nextBreakRight = true;
            PlaceTargetAhead(TargetAheadM);
        }

        private void HoldStraight()
        {
            Maneuver = TargetManeuver.Straight;
            FlightOutputs o = Target.Sim.Outputs();
            Target.Command = AutopilotCommand.Hold(o.Psi, o.AltitudeM, TargetSpeedMps);
        }

        private void DropMissiles()
        {
            _life++;
            foreach (Missile m in _missiles) m.DropTarget();
        }

        private void Destroy()
        {
            TargetAlive = false;
            _deadTimeS = 0.0;
            DropMissiles();
        }

        private void OnPlayerStepped()
        {
            const double dt = Simulation.Dt;
            const double g = MissileDynamics.G0;
            AircraftState before = Target.Sim.State;
            if (TargetAlive) Target.Advance(dt);
            else
            {
                _deadTimeS += dt;
                if (_deadTimeS >= RespawnDelayS - 1e-9)
                {
                    PlaceTargetAhead(TargetAheadM);
                    before = Target.Sim.State;
                }
            }
            AircraftState after = Target.Sim.State;
            Vec3 targetVel = after.Attitude.RotateBodyToEarth(after.VelocityBody);
            Vec3 targetTail = after.Attitude.RotateBodyToEarth(new Vec3(-1.0, 0.0, 0.0));

            // Flares: dropped only while the target flies; those already out burn on after a kill.
            TargetFlares.Step(DropFlares && TargetAlive, after, g, dt);
            _decoys.Clear();
            foreach (Flare f in TargetFlares.Flares)
                _decoys.Add(new IrSource
                {
                    PositionNed = f.PositionNed, VelocityNed = f.VelocityNed,
                    Intensity = Infrared.FlareIntensity(_missileConfig.Ir, f), Id = f.Id
                });

            int hits = Gun.Step(Trigger, _player.Sim.State, before.PositionNed, after.PositionNed, TargetAlive, g, dt);
            if (TargetAlive && hits > 0)
            {
                int counted = System.Math.Min(hits, _gunConfig.HitsToKill - _hitsThisLife);
                TargetHits += counted;
                _hitsThisLife += counted;
                if (_hitsThisLife >= _gunConfig.HitsToKill) Destroy();
            }

            for (int i = 0; i < _missiles.Count; i++)
            {
                Missile m = _missiles[i];
                bool sees = TargetAlive && _missileLife[i] == _life;
                m.Step(before.PositionNed, after.PositionNed, targetVel, targetTail, sees, _decoys, _atm, g, dt);
                if (sees && m.Status == MissileStatus.Hit) Destroy();
            }
        }
    }
}
