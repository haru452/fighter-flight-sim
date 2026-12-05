using FlightCore.Control;

namespace FlightCore.Combat.Matches
{
    /// <summary>What a pilot asks for until its next decision.</summary>
    public struct PilotOrders
    {
        public AutopilotCommand Command;
        /// <summary>Gun trigger held until the next decision.</summary>
        public bool Trigger;
        /// <summary>Fire one missile now, at <see cref="MissileTarget"/>.</summary>
        public bool FireMissile;
        /// <summary>Index of the enemy to fire at (read only when <see cref="FireMissile"/> is set).</summary>
        public int MissileTarget;
        /// <summary>Flare button held until the next decision.</summary>
        public bool Flares;
    }

    /// <summary>Whoever flies one aircraft of a match (rule AI, ML agent, test script). Asked every decision interval.</summary>
    public interface IPilot
    {
        /// <summary>Called at the start of every match with the pilot's own seed.</summary>
        void Reset(ulong seed);
        PilotOrders Decide(Match match, int self);
    }

    /// <summary>Holds the start heading, altitude and speed; never fires.</summary>
    public sealed class StraightPilot : IPilot
    {
        public void Reset(ulong seed) { }

        public PilotOrders Decide(Match match, int self)
        {
            StartPose p = match.StartPoses[self];
            return new PilotOrders
            {
                Command = AutopilotCommand.Hold(p.HeadingRad, -p.PositionNed.Z, p.SpeedMps), MissileTarget = -1
            };
        }
    }
}
