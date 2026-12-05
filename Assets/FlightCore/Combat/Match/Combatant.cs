using FlightCore.Aircraft;
using FlightCore.Atmosphere;
using FlightCore.Control;
using FlightCore.Pilot;
using FlightCore.Session;

namespace FlightCore.Combat.Matches
{
    /// <summary>
    /// One aircraft of a match: the F-16 (trimmed at its start pose, SAS on, combat autopilot limits), the pilot's G
    /// model (null when unmanned), gun, flares and missiles, whether it is still in the match, and its record.
    /// </summary>
    public sealed class Combatant
    {
        private Combatant() { }

        public int Index { get; private set; }
        public Team Team { get; private set; }
        /// <summary>Place in the team: 0 = lead.</summary>
        public int Slot { get; private set; }
        public bool Manned { get; private set; }
        public FlightSession Session { get; private set; }
        public GTolerance Pilot { get; private set; }
        public Gun Gun { get; private set; }
        public FlareDispenser Flares { get; private set; }
        public int MissilesLeft { get; set; }
        /// <summary>Gun rounds that hit this aircraft (counted up to the kill).</summary>
        public int GunHitsTaken { get; set; }
        public bool Alive { get; set; }
        public MatchRecord Record { get; private set; }

        public static Combatant Create(F16Data data, IAtmosphere atm, MatchConfig c, int index, StartPose pose)
        {
            var s = new FlightSession(data, atm, c.Xcg, pose.SpeedMps, -pose.PositionNed.Z);
            s.Sas.Enabled = true;
            s.Autopilot = new Autopilot(new AutopilotGains(), AutopilotLimits.Combat(), s.TrimControls);
            s.Command = AutopilotCommand.Hold(pose.HeadingRad, -pose.PositionNed.Z, pose.SpeedMps);
            s.Restart(pose.PositionNed, pose.HeadingRad);
            bool manned = c.Manned == null || index >= c.Manned.Length || c.Manned[index];
            return new Combatant
            {
                Index = index,
                Team = index < c.TeamSize ? Team.Blue : Team.Red,
                Slot = index % c.TeamSize,
                Manned = manned,
                Session = s,
                Pilot = manned ? new GTolerance(c.Pilot, PartSeed(c, index, 3)) : null,
                Gun = new Gun(c.Gun, PartSeed(c, index, 1)),
                Flares = new FlareDispenser(c.Missile.Ir, PartSeed(c, index, 2)),
                MissilesLeft = c.MissilesPerAircraft,
                Alive = true,
                Record = new MatchRecord()
            };
        }

        /// <summary>Seed for one random part (1 gun, 2 flares, 3 G model, 4 missiles, 5 pilot) of one aircraft.</summary>
        public static ulong PartSeed(MatchConfig c, int index, int part)
        {
            return SeededRandom.Mix(SeededRandom.Mix(c.Seed) + (ulong)(index * 16 + part));
        }
    }
}
