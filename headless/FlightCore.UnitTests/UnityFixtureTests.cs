using System;
using System.Globalization;
using System.IO;
using FlightCore.Scenarios;
using Xunit;

namespace FlightCore.UnitTests
{
    /// <summary>
    /// Keeps the Unity EditMode fixture Assets/FlightCore.Tests/Data/trimmed_60s_t_n_d.csv in step with the core:
    /// the run is regenerated here from Assets/FlightCore.Tests/Data/trimmed_60s.json and compared with the file,
    /// so any change to the core or the scenario that changes these columns makes `dotnet test` fail.
    /// Note: a trimmed level flight keeps n = TAS * t and d = -altitude, so these columns do not depend on the
    /// aero/engine tables (checked: editing one cm or cx entry near the trim point leaves them unchanged and the
    /// Unity test, which flies the same edited core, still agrees). The fixture only goes stale when these
    /// columns change, and then this test fails (checked by editing the fixture and the scenario altitude).
    /// To regenerate the fixture (t, n and d columns of the CLI's CSV, "\n" line endings):
    ///   dotnet run --project headless/FlightCore.Cli -- Assets/FlightCore.Tests/Data/trimmed_60s.json out/trimmed_60s.csv
    ///   cut -d, -f1,2,4 out/trimmed_60s.csv > Assets/FlightCore.Tests/Data/trimmed_60s_t_n_d.csv
    /// </summary>
    public class UnityFixtureTests
    {
        private static string RepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "Assets", "FlightCore.Tests", "Data"))) return dir.FullName;
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("Assets/FlightCore.Tests/Data not found");
        }

        [Fact]
        public void Unity_fixture_matches_a_fresh_headless_run()
        {
            string data = Path.Combine(RepoRoot(), "Assets", "FlightCore.Tests", "Data");
            Scenario sc = Scenario.Parse(File.ReadAllText(Path.Combine(data, "trimmed_60s.json")));
            string[] fresh = ScenarioRunner.RunToCsv(sc, StevensLewisCheckCase.LoadData()).TrimEnd('\n').Split('\n');
            string[] fixture = File.ReadAllText(Path.Combine(data, "trimmed_60s_t_n_d.csv"))
                .Replace("\r\n", "\n").TrimEnd('\n').Split('\n');

            Assert.Equal("t,n,d", fixture[0]);
            Assert.StartsWith("t,n,e,d,", fresh[0]);
            Assert.Equal(fresh.Length, fixture.Length);
            for (int i = 1; i < fresh.Length; i++)
            {
                string[] c = fresh[i].Split(',');
                string[] f = fixture[i].Split(',');
                Assert.True(f.Length == 3, "fixture row " + i + " has " + f.Length + " columns");
                Assert.True(c[0] == f[0], "t on row " + i + ": " + c[0] + " vs " + f[0]);
                // 1e-9 m: practically exact, but does not depend on the last bit of the printed double
                Assert.True(System.Math.Abs(Parse(c[1]) - Parse(f[1])) <= 1e-9, "n on row " + i + ": " + c[1] + " vs " + f[1]);
                Assert.True(System.Math.Abs(Parse(c[3]) - Parse(f[2])) <= 1e-9, "d on row " + i + ": " + c[3] + " vs " + f[2]);
            }
        }

        private static double Parse(string s)
        {
            return double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }
}
