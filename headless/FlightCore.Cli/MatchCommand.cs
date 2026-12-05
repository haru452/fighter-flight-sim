using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using FlightCore.Aircraft;
using FlightCore.Atmosphere;
using FlightCore.Combat.Matches;

namespace FlightCore.Cli
{
    /// <summary>
    /// --match: runs count matches from seed (all six aircraft on RandomPilot) and writes one CSV (MatchCsv rows).
    /// --bench: runs count matches the same way and prints the mean wall time per match and the real-time factor
    /// (simulated seconds / wall seconds, building the match included), plus how the matches ended.
    /// </summary>
    public static class MatchCommand
    {
        public static int Run(F16Data data, ulong seed, int count, string outPath)
        {
            var sb = new StringBuilder();
            sb.Append(MatchCsv.Header).Append('\n');
            Play(data, seed, count, m => MatchCsv.AppendRows(sb, m));
            string dir = Path.GetDirectoryName(Path.GetFullPath(outPath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllBytes(outPath, new UTF8Encoding(false).GetBytes(sb.ToString()));
            Console.WriteLine("wrote " + outPath + " (" + count + " matches)");
            return 0;
        }

        public static int Bench(F16Data data, int count)
        {
            var outcomes = new Dictionary<string, int>();
            var removals = new Dictionary<string, int>();
            double simulated = 0.0;
            var watch = Stopwatch.StartNew();
            Play(data, 1, count, m =>
            {
                simulated += m.TimeS;
                Add(outcomes, m.Outcome.ToString());
                foreach (Combatant c in m.Combatants) Add(removals, c.Record.Removal.ToString());
            });
            watch.Stop();
            double wall = watch.Elapsed.TotalSeconds;
            Console.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "matches {0}, wall {1:F2} s, mean {2:F3} s per match, simulated {3:F1} s, {4:F1}x real time",
                count, wall, wall / count, simulated, simulated / wall));
            Console.WriteLine("outcomes: " + Join(outcomes));
            Console.WriteLine("removals: " + Join(removals));
            return 0;
        }

        private static void Play(F16Data data, ulong seed, int count, Action<Match> after)
        {
            var pilots = new IPilot[6];
            for (int i = 0; i < pilots.Length; i++) pilots[i] = new RandomPilot();
            Match m = null;
            for (int k = 0; k < count; k++)
            {
                ulong s = seed + (ulong)k;
                if (m == null) m = new Match(data, new Isa1976(), new MatchConfig { Seed = s }, pilots);
                else m.Reset(s);
                m.RunToEnd();
                after(m);
            }
        }

        private static void Add(Dictionary<string, int> d, string key)
        {
            int n;
            d.TryGetValue(key, out n);
            d[key] = n + 1;
        }

        private static string Join(Dictionary<string, int> d)
        {
            var parts = new List<string>();
            foreach (KeyValuePair<string, int> kv in d) parts.Add(kv.Key + " " + kv.Value);
            parts.Sort(StringComparer.Ordinal);
            return string.Join(", ", parts);
        }
    }
}
