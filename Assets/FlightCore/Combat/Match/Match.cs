using System.Collections.Generic;
using FlightCore.Aircraft;
using FlightCore.Atmosphere;
using FlightCore.Control;
using FlightCore.Dynamics;
using FlightCore.Math;
using FlightCore.Pilot;

namespace FlightCore.Combat.Matches
{
    public enum MatchOutcome { Running, BlueWin, RedWin, Draw }

    /// <summary>
    /// A 3 v 3 match (stage 3 design 6.3), stepped 0.01 s at a time in a fixed order, so a seed gives the same match
    /// on any machine and at any frame rate. Each step:
    /// 1. on a decision step (every DecisionIntervalS from t = 0), each aircraft still in asks its pilot, in index
    ///    order, unless the pilot has lost control (A-LOC: the last orders stay, G-LOC: see below); a missile order
    ///    fires at once;
    /// 2. the aircraft still in fly one step, in index order, and the G model of a manned one follows its load factor;
    ///    while control is lost the gun and flares are off, and in a G-LOC the aircraft flies as with the stick let
    ///    go: 1 G at the bank and speed it had when the pilot passed out (so the G falls and the pilot wakes);
    /// 3. flares, then every gun in index order (rounds hit any aircraft still in, friends too; the 10th hit removes
    ///    it), then every missile in launch order (the fuze works on any aircraft but its launcher; friends are
    ///    neither seen nor hit unless MatchConfig.MissilesHitFriends);
    /// 4. aircraft below 0 m crash; beyond ArenaRadiusM horizontally or above CeilingM they are out of the arena;
    /// 5. the clock advances; a team with nobody left loses (both at once: a draw); at MaxTimeS it is a draw.
    /// An aircraft that is out is no longer flown or hit, but the rounds and missiles it fired fly on.
    /// </summary>
    public sealed class Match
    {
        private readonly F16Data _data;
        private readonly IAtmosphere _atm;
        private readonly MatchConfig _c;
        private readonly IReadOnlyList<IPilot> _pilots;
        private readonly List<Combatant> _combatants = new List<Combatant>();
        private readonly List<Missile> _missiles = new List<Missile>();
        private readonly List<int> _missileLauncher = new List<int>();
        private readonly List<int> _missileTarget = new List<int>();
        private readonly List<IrSource> _decoys = new List<IrSource>();
        private PilotOrders[] _orders;
        private bool[] _wasGloc;
        private AirBody[] _bodies;
        private GunTarget[] _gunTargets;
        private int[] _hits;
        private int[] _missilesFired;
        private StartPose[] _poses;
        private long _step;
        private int _decisionSteps;

        public Match(F16Data data, IAtmosphere atm, MatchConfig config, IReadOnlyList<IPilot> pilots)
        {
            _data = data;
            _atm = atm;
            _c = config;
            _pilots = pilots;
            Reset(config.Seed);
        }

        public MatchConfig Config { get { return _c; } }
        public IReadOnlyList<Combatant> Combatants { get { return _combatants; } }
        public IReadOnlyList<StartPose> StartPoses { get { return _poses; } }
        /// <summary>Missiles fired so far, in launch order (those that ended stay in the list).</summary>
        public IReadOnlyList<Missile> Missiles { get { return _missiles; } }
        public int MissileLauncher(int missile) { return _missileLauncher[missile]; }
        public int MissileTarget(int missile) { return _missileTarget[missile]; }
        /// <summary>The orders each aircraft flies on now.</summary>
        public PilotOrders Orders(int index) { return _orders[index]; }
        public double TimeS { get { return _step * Simulation.Dt; } }
        public MatchOutcome Outcome { get; private set; }

        /// <summary>Starts again with the same settings and the given seed.</summary>
        public void Reset(ulong seed)
        {
            _c.Seed = seed;
            int n = 2 * _c.TeamSize;
            if (_pilots.Count != n) throw new System.ArgumentException("a match needs " + n + " pilots");
            _poses = MatchStart.Poses(_c);
            _combatants.Clear();
            for (int i = 0; i < n; i++) _combatants.Add(Combatant.Create(_data, _atm, _c, i, _poses[i]));
            _missiles.Clear();
            _missileLauncher.Clear();
            _missileTarget.Clear();
            _orders = new PilotOrders[n];
            for (int i = 0; i < n; i++)
            {
                _orders[i] = new PilotOrders { Command = _combatants[i].Session.Command, MissileTarget = -1 };
                _pilots[i].Reset(Combatant.PartSeed(_c, i, 5));
            }
            _wasGloc = new bool[n];
            _bodies = new AirBody[n];
            _gunTargets = new GunTarget[n];
            _hits = new int[n];
            _missilesFired = new int[n];
            _step = 0;
            _decisionSteps = System.Math.Max(1, (int)System.Math.Round(_c.DecisionIntervalS / Simulation.Dt));
            Outcome = MatchOutcome.Running;
        }

        public void RunToEnd()
        {
            while (Outcome == MatchOutcome.Running) Step();
        }

        public void Step()
        {
            if (Outcome != MatchOutcome.Running) return;
            const double dt = Simulation.Dt;
            const double g = MissileDynamics.G0;
            int n = _combatants.Count;

            if (_step % _decisionSteps == 0)
                for (int i = 0; i < n; i++)
                {
                    Combatant c = _combatants[i];
                    if (!c.Alive || (c.Pilot != null && c.Pilot.ControlLost)) continue;
                    _orders[i] = _pilots[i].Decide(this, i);
                    if (_orders[i].FireMissile) FireMissile(i, _orders[i].MissileTarget);
                }

            for (int i = 0; i < n; i++)
            {
                Combatant c = _combatants[i];
                AircraftState before = c.Session.Sim.State;
                if (c.Alive)
                {
                    bool gloc = c.Pilot != null && c.Pilot.Stage == GStage.GLoc;
                    if (gloc && !_wasGloc[i])
                    {
                        // Stick let go: 1 G at the present bank and speed until the pilot's next decision after waking.
                        FlightOutputs o = c.Session.Sim.Outputs();
                        _orders[i] = new PilotOrders
                        {
                            Command = AutopilotCommand.InnerLoop(1.0, o.Phi, o.Tas), MissileTarget = -1
                        };
                    }
                    _wasGloc[i] = gloc;
                    c.Session.Command = _orders[i].Command;
                    c.Session.Advance(dt);
                    FlightOutputs after0 = c.Session.Sim.Outputs();
                    if (c.Pilot != null)
                    {
                        c.Pilot.Update(after0.LoadFactorG, dt);
                        c.Record.GStageS[(int)c.Pilot.Stage] += dt;
                    }
                    if (c.Session.Sim.Flags.AeroOutOfRange || after0.Mach > 0.8) c.Record.AeroOutOfRangeS += dt;
                    else if (after0.Mach > 0.6) c.Record.MachExtrapolatedS += dt;
                }
                AircraftState after = c.Session.Sim.State;
                _bodies[i] = new AirBody
                {
                    BeforeNed = before.PositionNed, AfterNed = after.PositionNed,
                    VelocityNed = after.Attitude.RotateBodyToEarth(after.VelocityBody),
                    TailDirNed = after.Attitude.RotateBodyToEarth(new Vec3(-1.0, 0.0, 0.0)), Alive = c.Alive,
                    Side = (int)c.Team
                };
            }

            // Flares: dropped only by an aircraft in control; those already out burn on.
            _decoys.Clear();
            for (int i = 0; i < n; i++)
            {
                Combatant c = _combatants[i];
                c.Flares.Step(_orders[i].Flares && InControl(c), c.Session.Sim.State, g, dt);
                foreach (Flare f in c.Flares.Flares)
                    _decoys.Add(new IrSource
                    {
                        PositionNed = f.PositionNed, VelocityNed = f.VelocityNed,
                        Intensity = Infrared.FlareIntensity(_c.Missile.Ir, f), Id = f.Id + 1000 * i
                    });
            }

            for (int i = 0; i < n; i++)
            {
                Combatant c = _combatants[i];
                for (int k = 0; k < n; k++)
                    _gunTargets[k] = new GunTarget
                    {
                        BeforeNed = _bodies[k].BeforeNed, AfterNed = _bodies[k].AfterNed,
                        Alive = k != i && _combatants[k].Alive
                    };
                c.Gun.Step(_orders[i].Trigger && InControl(c), c.Session.Sim.State, _gunTargets, _hits, g, dt);
                for (int k = 0; k < n; k++)
                {
                    if (_hits[k] == 0 || !_combatants[k].Alive) continue;
                    Combatant t = _combatants[k];
                    t.GunHitsTaken = System.Math.Min(_c.Gun.HitsToKill, t.GunHitsTaken + _hits[k]);
                    if (t.GunHitsTaken >= _c.Gun.HitsToKill) Remove(k, Removal.Gun, i);
                }
            }

            for (int j = 0; j < _missiles.Count; j++)
            {
                Missile m = _missiles[j];
                if (m.Status != MissileStatus.Flying) continue;
                for (int k = 0; k < n; k++) _bodies[k].Alive = _combatants[k].Alive;
                int ignore = _c.MissilesHitFriends ? -1 : (int)_combatants[_missileLauncher[j]].Team;
                m.Step(_bodies, _missileTarget[j], _missileLauncher[j], _decoys, _atm, g, dt, ignore);
                if (m.Status == MissileStatus.Hit && _combatants[m.FuzedIndex].Alive)
                    Remove(m.FuzedIndex, Removal.Missile, _missileLauncher[j]);
            }

            for (int i = 0; i < n; i++)
            {
                Combatant c = _combatants[i];
                if (!c.Alive) continue;
                Vec3 p = c.Session.Sim.State.PositionNed;
                if (-p.Z <= 0.0) Remove(i, Removal.Crash, -1);
                else if (System.Math.Sqrt(p.X * p.X + p.Y * p.Y) > _c.ArenaRadiusM || -p.Z > _c.CeilingM)
                    Remove(i, Removal.OutOfArena, -1);
            }

            foreach (Combatant c in _combatants)
            {
                c.Record.RoundsFired = _c.Gun.Rounds - c.Gun.RoundsLeft;
                c.Record.MissilesFired = _c.MissilesPerAircraft - c.MissilesLeft;
                c.Record.FlaresUsed = _c.Missile.Ir.Flares - c.Flares.Left;
            }

            _step++;
            bool blue = false, red = false;
            foreach (Combatant c in _combatants)
                if (c.Alive)
                {
                    if (c.Team == Team.Blue) blue = true;
                    else red = true;
                }
            if (!blue && !red) Outcome = MatchOutcome.Draw;
            else if (!red) Outcome = MatchOutcome.BlueWin;
            else if (!blue) Outcome = MatchOutcome.RedWin;
            else if (TimeS >= _c.MaxTimeS - 1e-9) Outcome = MatchOutcome.Draw;
        }

        private static bool InControl(Combatant c)
        {
            return c.Alive && (c.Pilot == null || !c.Pilot.ControlLost);
        }

        // Fires one missile at an enemy still in, from ahead of the nose; it guides if the target is within lock
        // range and the seeker's gimbal cone (as in the weapons range).
        private void FireMissile(int shooter, int target)
        {
            Combatant s = _combatants[shooter];
            if (s.MissilesLeft <= 0 || target < 0 || target >= _combatants.Count) return;
            Combatant t = _combatants[target];
            if (!t.Alive || t.Team == s.Team) return;
            AircraftState p = s.Session.Sim.State;
            Vec3 nose = p.Attitude.RotateBodyToEarth(new Vec3(1.0, 0.0, 0.0));
            Vec3 rel = t.Session.Sim.State.PositionNed - p.PositionNed;
            bool locked = rel.Length <= _c.Missile.LockRangeM
                          && Guidance.InSeekerCone(nose, rel, _c.Missile.SeekerGimbalRad);
            var launch = new MissileState
            {
                PositionNed = p.PositionNed + nose * _c.Missile.LaunchAheadM,
                VelocityNed = p.Attitude.RotateBodyToEarth(p.VelocityBody),
                MassKg = _c.Missile.LaunchMassKg
            };
            _missilesFired[shooter]++;
            ulong seed = Combatant.PartSeed(_c, shooter, 4) * 1009UL + (ulong)_missilesFired[shooter];
            _missiles.Add(new Missile(_c.Missile, launch, locked, seed));
            _missileLauncher.Add(shooter);
            _missileTarget.Add(target);
            s.MissilesLeft--;
        }

        private void Remove(int index, Removal reason, int killer)
        {
            Combatant c = _combatants[index];
            c.Alive = false;
            c.Record.Removal = reason;
            c.Record.KillerIndex = killer;
            c.Record.RemovedAtS = TimeS + Simulation.Dt;
            if (killer < 0) return;
            if (_combatants[killer].Team == c.Team) _combatants[killer].Record.TeamKills++;
            else _combatants[killer].Record.Kills++;
        }
    }
}
