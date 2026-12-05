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
        public int RoundsFired;
        public int MissilesFired;
        public int FlaresUsed;
        /// <summary>Time outside the aero tables: alpha or beta out of range, or above Mach 0.8.</summary>
        public double AeroOutOfRangeS;
        /// <summary>Time above Mach 0.6 and up to 0.8, where the tables (no Mach axis) are used as they are.</summary>
        public double MachExtrapolatedS;
        /// <summary>Time in each G stage, in GStage order (all zero when unmanned).</summary>
        public double[] GStageS = new double[5];
    }

    /// <summary>Match results as CSV: one row per aircraft (InvariantCulture, times with 2 decimals).</summary>
    public static class MatchCsv
    {
        public const string Header =
            "seed,outcome,end_time_s,index,team,slot,manned,alive,removal,killer,removed_at_s,kills,team_kills,"
            + "rounds,missiles,flares,aero_oor_s,mach_06_08_s,g_normal_s,g_greyout_s,g_blackout_s,g_aloc_s,g_gloc_s";

        public static void AppendRows(System.Text.StringBuilder sb, Match m)
        {
            System.Globalization.CultureInfo inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (Combatant c in m.Combatants)
            {
                MatchRecord r = c.Record;
                sb.Append(m.Config.Seed.ToString(inv)).Append(',').Append(m.Outcome).Append(',')
                  .Append(m.TimeS.ToString("F2", inv)).Append(',').Append(c.Index.ToString(inv)).Append(',')
                  .Append(c.Team).Append(',').Append(c.Slot.ToString(inv)).Append(',')
                  .Append(c.Manned ? 1 : 0).Append(',').Append(c.Alive ? 1 : 0).Append(',')
                  .Append(r.Removal).Append(',').Append(r.KillerIndex.ToString(inv)).Append(',')
                  .Append(r.RemovedAtS.ToString("F2", inv)).Append(',').Append(r.Kills.ToString(inv)).Append(',')
                  .Append(r.TeamKills.ToString(inv)).Append(',').Append(r.RoundsFired.ToString(inv)).Append(',')
                  .Append(r.MissilesFired.ToString(inv)).Append(',').Append(r.FlaresUsed.ToString(inv)).Append(',')
                  .Append(r.AeroOutOfRangeS.ToString("F2", inv)).Append(',')
                  .Append(r.MachExtrapolatedS.ToString("F2", inv));
                foreach (double s in r.GStageS) sb.Append(',').Append(s.ToString("F2", inv));
                sb.Append('\n');
            }
        }
    }
}
