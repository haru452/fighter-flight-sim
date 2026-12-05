using System;
using System.Text;
using FlightCore.Atmosphere;
using FlightCore.Combat.Matches;
using FlightCore.Control;
using Xunit;

namespace FlightCore.UnitTests
{
    public class MatchRecordTests
    {
        private sealed class ScriptPilot : IPilot
        {
            private readonly Func<Match, int, PilotOrders> _f;
            public ScriptPilot(Func<Match, int, PilotOrders> f) { _f = f; }
            public void Reset(ulong seed) { }
            public PilotOrders Decide(Match match, int self) { return _f(match, self); }
        }

        private static Match NewMatch(MatchConfig c, params IPilot[] first)
        {
            var pilots = new IPilot[6];
            for (int i = 0; i < 6; i++) pilots[i] = i < first.Length && first[i] != null ? first[i] : new StraightPilot();
            return new Match(TestData.F16(), new Isa1976(), c, pilots);
        }

        private static void Run(Match m, double seconds)
        {
            int n = (int)System.Math.Round(seconds / 0.01);
            for (int i = 0; i < n; i++) m.Step();
        }

        [Fact]
        public void Records_count_weapons_used()
        {
            var p = new ScriptPilot((m, i) => new PilotOrders
            {
                Command = AutopilotCommand.Hold(0.0, 3000.0, 230.0),
                Trigger = m.TimeS < 0.9,         // decisions at 0 and 0.5 s: 1 s of fire
                FireMissile = m.TimeS < 0.1, MissileTarget = 3,
                Flares = m.TimeS < 0.1           // one press: 2 pairs
            });
            Match match = NewMatch(new MatchConfig(), p);
            Run(match, 2.0);
            MatchRecord r = match.Combatants[0].Record;
            Assert.InRange(r.RoundsFired, 99, 101);
            Assert.Equal(1, r.MissilesFired);
            Assert.Equal(4, r.FlaresUsed);
        }

        [Fact]
        public void Stage_times_add_up_to_the_time_alive()
        {
            var c = new MatchConfig { Manned = new[] { true, true, true, true, true, false } };
            Match m = NewMatch(c);
            m.RunToEnd();
            double sum = 0.0;
            foreach (double s in m.Combatants[0].Record.GStageS) sum += s;
            Assert.Equal(180.0, sum, 6);
            foreach (double s in m.Combatants[5].Record.GStageS) Assert.Equal(0.0, s);
        }

        [Fact]
        public void Mach_between_0_6_and_0_8_is_counted_apart()
        {
            // 230 m/s at 3000 m is Mach 0.70.
            Match m = NewMatch(new MatchConfig { SpeedJitterMps = 0.0, AltitudeJitterM = 0.0 });
            Run(m, 1.0);
            Assert.Equal(1.0, m.Combatants[0].Record.MachExtrapolatedS, 6);
            Assert.Equal(0.0, m.Combatants[0].Record.AeroOutOfRangeS);
        }

        [Fact]
        public void Csv_has_one_row_per_aircraft()
        {
            Match m = NewMatch(new MatchConfig());
            Run(m, 1.0);
            var sb = new StringBuilder();
            sb.Append(MatchCsv.Header).Append('\n');
            MatchCsv.AppendRows(sb, m);
            string[] lines = sb.ToString().TrimEnd('\n').Split('\n');
            Assert.Equal(7, lines.Length);
            int cols = lines[0].Split(',').Length;
            Assert.Equal(23, cols);
            foreach (string l in lines) Assert.Equal(cols, l.Split(',').Length);
        }

        [Fact]
        public void Same_seed_same_csv()
        {
            string Csv()
            {
                Match m = NewMatch(new MatchConfig { Seed = 3, MaxTimeS = 20.0 });
                m.RunToEnd();
                var sb = new StringBuilder();
                MatchCsv.AppendRows(sb, m);
                return sb.ToString();
            }
            Assert.Equal(Csv(), Csv());
        }
    }
}
