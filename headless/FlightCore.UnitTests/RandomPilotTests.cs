using System.Text;
using FlightCore.Atmosphere;
using FlightCore.Combat.Matches;
using FlightCore.Math;
using Xunit;

namespace FlightCore.UnitTests
{
    public class RandomPilotTests
    {
        private static Match NewMatch(ulong seed)
        {
            var pilots = new IPilot[6];
            for (int i = 0; i < 6; i++) pilots[i] = new RandomPilot();
            return new Match(TestData.F16(), new Isa1976(), new MatchConfig { Seed = seed }, pilots);
        }

        private static bool Finite(Vec3 v)
        {
            return !double.IsNaN(v.X + v.Y + v.Z) && !double.IsInfinity(v.X + v.Y + v.Z);
        }

        [Fact]
        public void Random_pilots_finish_a_match_without_nan()
        {
            for (ulong seed = 1; seed <= 5; seed++)
            {
                Match m = NewMatch(seed);
                m.RunToEnd();
                Assert.NotEqual(MatchOutcome.Running, m.Outcome);
                foreach (Combatant c in m.Combatants)
                {
                    Assert.True(Finite(c.Session.Sim.State.PositionNed));
                    Assert.True(Finite(c.Session.Sim.State.VelocityBody));
                }
            }
        }

        [Fact]
        public void Random_pilot_repeats_for_a_seed()
        {
            string Csv()
            {
                Match m = NewMatch(9);
                m.RunToEnd();
                var sb = new StringBuilder();
                MatchCsv.AppendRows(sb, m);
                return sb.ToString();
            }
            Assert.Equal(Csv(), Csv());
        }

        [Fact]
        public void Random_pilot_only_targets_living_enemies()
        {
            Match m = NewMatch(2);
            m.Combatants[4].Alive = false;
            var p = new RandomPilot();
            p.Reset(11);
            for (int i = 0; i < 1000; i++)
            {
                int t = p.Decide(m, 0).MissileTarget;
                Assert.True(t == -1 || t == 3 || t == 5, "target " + t);
            }
        }
    }
}
