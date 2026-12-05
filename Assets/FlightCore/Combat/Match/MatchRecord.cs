namespace FlightCore.Combat.Matches
{
    /// <summary>Why an aircraft left the match.</summary>
    public enum Removal { None, Gun, Missile, Crash, OutOfArena }

    /// <summary>What one aircraft did in a match (filled in by the match).</summary>
    public sealed class MatchRecord
    {
        /// <summary>Enemies this aircraft finished off (the 10th gun hit, or its missile).</summary>
        public int Kills;
        /// <summary>Team mates this aircraft finished off.</summary>
        public int TeamKills;
        public Removal Removal;
        /// <summary>Aircraft that finished this one off, or -1 (still in, crashed or left the arena).</summary>
        public int KillerIndex = -1;
        public double RemovedAtS;
    }
}
