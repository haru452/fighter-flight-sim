using System;
using System.Globalization;
using System.IO;
using FlightCore.Scenarios;
using Xunit;

namespace FlightCore.UnitTests
{
    public class ScenarioAutopilotTests
    {
        private const string ApJson =
            "{ \"name\": \"ap\", \"xcg\": 0.30, \"trim\": { \"tasMps\": 150.0, \"altitudeM\": 3000.0 }," +
            "  \"durationS\": 8.0, \"sas\": true," +
            "  \"autopilot\": [ { \"t\": 5, \"altitudeM\": 3300 }," +
            "                  { \"t\": 0, \"headingDeg\": 0, \"altitudeM\": 3000, \"tasMps\": 150 }," +
            "                  { \"t\": 1, \"nz\": 3, \"bankDeg\": 0 } ] }";

        private static string FindUp(string relative)
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                string cand = Path.Combine(dir.FullName, relative);
                if (File.Exists(cand)) return cand;
                dir = dir.Parent;
            }
            throw new FileNotFoundException(relative);
        }

        [Fact]
        public void Parses_autopilot_and_sas()
        {
            Scenario sc = Scenario.Parse(ApJson);
            Assert.True(sc.Sas);
            Assert.Equal(3, sc.Autopilot.Count);
            Assert.Equal(new[] { 0.0, 1.0, 5.0 }, sc.Autopilot.ConvertAll(e => e.T).ToArray());
            Assert.Equal(3300.0, sc.Autopilot[2].AltitudeM);
            Assert.Equal(3.0, sc.Autopilot[1].Nz);
            Assert.Null(sc.Autopilot[1].HeadingDeg);
        }

        [Fact]
        public void Sas_defaults_to_false_and_autopilot_to_empty()
        {
            Scenario sc = Scenario.Parse(File.ReadAllText(FindUp(Path.Combine("scenarios", "elevator_step.json"))));
            Assert.False(sc.Sas);
            Assert.Empty(sc.Autopilot);
        }

        [Fact]
        public void Rejects_inputs_together_with_autopilot()
        {
            string bad = ApJson.Replace("\"sas\": true,", "\"sas\": true, \"inputs\": [ { \"t\": 1, \"elevatorDeg\": -1 } ],");
            var ex = Assert.Throws<FormatException>(() => Scenario.Parse(bad));
            Assert.Contains("autopilot", ex.Message);
        }

        [Fact]
        public void Rejects_unknown_autopilot_key()
        {
            var ex = Assert.Throws<FormatException>(() => Scenario.Parse(ApJson.Replace("\"bankDeg\"", "\"rollDeg\"")));
            Assert.Contains("rollDeg", ex.Message);
        }

        [Fact]
        public void Old_scenarios_produce_identical_csv()
        {
            string csv = ScenarioRunner.RunToCsv(
                Scenario.Parse(File.ReadAllText(FindUp(Path.Combine("scenarios", "elevator_step.json")))),
                StevensLewisCheckCase.LoadData());
            string[] rows = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            string[] baseline = File.ReadAllLines(FindUp(Path.Combine("headless", "FlightCore.UnitTests", "Data",
                                                                       "elevator_step_baseline_every100.csv")));
            Assert.Equal(baseline[0], rows[0]);
            Assert.Equal(3002, rows.Length);
            for (int i = 1; i < baseline.Length; i++)
            {
                string[] want = baseline[i].Split(',');
                string[] got = rows[1 + (i - 1) * 100].Split(',');
                Assert.Equal(want.Length, got.Length);
                for (int c = 0; c < want.Length; c++)
                {
                    double w = double.Parse(want[c], CultureInfo.InvariantCulture);
                    double g = double.Parse(got[c], CultureInfo.InvariantCulture);
                    Assert.True(System.Math.Abs(g - w) <= 1e-9 * System.Math.Max(1.0, System.Math.Abs(w)),
                                "row " + want[0] + " col " + c + ": " + g + " vs " + w);
                }
            }
        }

        [Fact]
        public void Autopilot_scenario_csv_has_command_columns()
        {
            string csv = ScenarioRunner.RunToCsv(Scenario.Parse(ApJson), StevensLewisCheckCase.LoadData());
            string[] rows = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.EndsWith(",flags,cmd_heading,cmd_altitude,cmd_tas,cmd_nz,cmd_bank,ap_limits", rows[0]);
            string[] header = rows[0].Split(',');
            int alt = Array.IndexOf(header, "cmd_altitude"), nz = Array.IndexOf(header, "cmd_nz");
            double Col(int row, int col) => double.Parse(rows[1 + row].Split(',')[col], CultureInfo.InvariantCulture);
            Assert.Equal(3000.0, Col(0, alt));
            Assert.Equal(3000.0, Col(499, alt));
            Assert.Equal(3300.0, Col(500, alt));
            Assert.Equal(3.0, Col(100, nz)); // inner command from t = 1 s
        }
    }
}
