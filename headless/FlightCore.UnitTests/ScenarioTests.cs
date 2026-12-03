using System;
using System.Linq;
using FlightCore.Scenarios;
using Xunit;

namespace FlightCore.UnitTests
{
    public class ScenarioTests
    {
        private const string Example =
            "{ \"name\": \"elevator_step\", \"atmosphere\": \"isa1976\", \"xcg\": 0.35," +
            "  \"trim\": { \"tasMps\": 150.0, \"altitudeM\": 3000.0 }," +
            "  \"durationS\": 30.0," +
            "  \"inputs\": [ { \"t\": 1.0, \"elevatorDeg\": -1.0 } ] }";

        // The brief's example uses xcg 0.35 (statically unstable); run-based tests use the stable 0.30 variant.
        private static readonly string Stable = Example.Replace("0.35", "0.30");

        private static string FindScenarioDir()
        {
            var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                string cand = System.IO.Path.Combine(dir.FullName, "scenarios");
                if (System.IO.Directory.Exists(cand)) return cand;
                dir = dir.Parent;
            }
            throw new System.IO.DirectoryNotFoundException("scenarios dir not found");
        }

        [Fact]
        public void Shipped_scenarios_parse_and_run_flag_free_for_full_duration()
        {
            string[] files = System.IO.Directory.GetFiles(FindScenarioDir(), "*.json");
            Assert.Equal(5, files.Length);
            var data = StevensLewisCheckCase.LoadData();
            foreach (string f in files)
            {
                Scenario sc = Scenario.Parse(System.IO.File.ReadAllText(f));
                Assert.Equal(0.30, sc.Xcg);
                Assert.Equal(30.0, sc.DurationS);
                string[] lines = ScenarioRunner.RunToCsv(sc, data).Split('\n');
                Assert.Equal(3001 + 2, lines.Length);
                for (int i = 1; i <= 3001; i++)
                {
                    string[] c = lines[i].Split(',');
                    Assert.True(c[24] == "0", f + " row " + (i - 1) + " flags " + c[24]);
                    Assert.All(c, x => Assert.True(double.IsFinite(double.Parse(x, System.Globalization.CultureInfo.InvariantCulture))));
                }
            }
        }

        [Fact]
        public void All_deltas_hold_missing_fields_keep_previous_and_inputs_are_sorted()
        {
            // deliberately unsorted; second entry (t=1) only gives some fields, the t=2 entry gives only aileron
            string json = "{\"trim\":{\"tasMps\":150,\"altitudeM\":3000},\"xcg\":0.30,\"durationS\":3," +
                "\"inputs\":[{\"t\":2.0,\"aileronDeg\":5.0},{\"t\":1.0,\"rudderDeg\":2.0,\"throttle\":0.05,\"elevatorDeg\":-1.0}]}";
            Scenario sc = Scenario.Parse(json);
            Assert.Equal(1.0, sc.Inputs[0].T);
            string[] rows = ScenarioRunner.RunToCsv(sc, StevensLewisCheckCase.LoadData()).Split('\n');
            string[] h = CsvLog.Header.Split(',');
            Func<int, string, double> at = (row, col) => Row(rows[row + 1])[Array.IndexOf(h, col)];
            double d2r = System.Math.PI / 180.0;
            Assert.Equal(0.0, at(99, "rudder"));
            Assert.Equal(2.0 * d2r, at(100, "rudder"), 12);
            Assert.Equal(at(0, "throttle") + 0.05, at(100, "throttle"), 12);
            Assert.Equal(0.0, at(199, "aileron"));
            Assert.Equal(5.0 * d2r, at(200, "aileron"), 12);
            // earlier fields keep their delta after the t=2 entry
            Assert.Equal(2.0 * d2r, at(300, "rudder"), 12);
            Assert.Equal(at(0, "throttle") + 0.05, at(300, "throttle"), 12);
            Assert.Equal(at(0, "elevator") - d2r, at(300, "elevator"), 12);
        }

        [Fact]
        public void Unknown_keys_are_parse_errors()
        {
            Assert.Throws<FormatException>(() => Scenario.Parse(Example.Replace("elevatorDeg", "elevatorDegg")));
            Assert.Throws<FormatException>(() => Scenario.Parse(Example.Replace("\"xcg\"", "\"xcgg\"")));
            Assert.Throws<FormatException>(() => Scenario.Parse(Example.Replace("tasMps", "tas")));
        }

        [Fact]
        public void Duration_is_limited()
        {
            Assert.Throws<FormatException>(() => Scenario.Parse(Example.Replace("30.0", "1e12")));
            Assert.Throws<FormatException>(() => Scenario.Parse(Example.Replace("30.0", "-1")));
        }

        [Fact]
        public void Parses_example_scenario()
        {
            Scenario s = Scenario.Parse(Example);
            Assert.Equal("elevator_step", s.Name);
            Assert.Equal("isa1976", s.Atmosphere);
            Assert.Equal(0.35, s.Xcg);
            Assert.Equal(150.0, s.TrimTasMps);
            Assert.Equal(3000.0, s.TrimAltitudeM);
            Assert.Equal(30.0, s.DurationS);
            Assert.Single(s.Inputs);
            Assert.Equal(1.0, s.Inputs[0].T);
            Assert.Equal(-1.0, s.Inputs[0].ElevatorDeg);
            Assert.Null(s.Inputs[0].AileronDeg);
        }

        [Fact]
        public void Unknown_atmosphere_is_a_parse_error()
        {
            string bad = Example.Replace("isa1976", "mars");
            Assert.Throws<FormatException>(() => Scenario.Parse(bad));
        }

        [Fact]
        public void Malformed_json_is_a_parse_error()
        {
            Assert.Throws<FormatException>(() => Scenario.Parse("{ \"name\": "));
        }

        [Fact]
        public void Csv_has_one_row_per_step()
        {
            string csv = ScenarioRunner.RunToCsv(Scenario.Parse(Stable), StevensLewisCheckCase.LoadData());
            string[] lines = csv.Split('\n');
            Assert.Equal("", lines[lines.Length - 1]); // trailing newline
            Assert.Equal(3001 + 1 + 1, lines.Length);
            Assert.Equal(CsvLog.Header, lines[0]);
            Assert.StartsWith("0.00,", lines[1]);
            Assert.StartsWith("30.00,", lines[3001]);
            Assert.DoesNotContain('\r', csv);
            Assert.All(lines.Skip(1).Take(3001), l => Assert.Equal(25, l.Split(',').Length));
        }

        [Fact]
        public void Same_scenario_twice_gives_identical_csv()
        {
            var data = StevensLewisCheckCase.LoadData();
            string a = ScenarioRunner.RunToCsv(Scenario.Parse(Stable), data);
            string b = ScenarioRunner.RunToCsv(Scenario.Parse(Stable), data);
            Assert.Equal(a, b);
            Assert.True(System.Text.Encoding.UTF8.GetBytes(a).SequenceEqual(System.Text.Encoding.UTF8.GetBytes(b)));
        }

        [Fact]
        public void Input_is_a_delta_from_trim_and_holds_until_next_entry()
        {
            string json = Stable.Replace("\"durationS\": 30.0", "\"durationS\": 3.0");
            string[] rows = ScenarioRunner.RunToCsv(Scenario.Parse(json), StevensLewisCheckCase.LoadData()).Split('\n');
            double[] r0 = Row(rows[1]), r99 = Row(rows[100]), r100 = Row(rows[101]), r300 = Row(rows[301]);
            int el = Array.IndexOf(CsvLog.Header.Split(','), "elevator");
            Assert.Equal(r0[el], r99[el]);
            Assert.Equal(r0[el] - 1.0 * System.Math.PI / 180.0, r100[el], 12);
            Assert.Equal(r100[el], r300[el]);
        }

        [Fact]
        public void Trim_json_has_the_five_fields_in_invariant_round_trip_format()
        {
            Scenario sc = Scenario.Parse(Stable);
            var data = StevensLewisCheckCase.LoadData();
            Trim.TrimResult r = ScenarioRunner.Trim(sc, data);
            string json = ScenarioRunner.TrimJson(r);
            var o = (System.Collections.Generic.Dictionary<string, object>)MiniJson.Parse(json);
            Assert.Equal(new[] { "alphaRad", "elevatorRad", "throttle", "cost", "converged" }, o.Keys.ToArray());
            Assert.Equal(System.Math.Atan2(r.State.VelocityBody.Z, r.State.VelocityBody.X), (double)o["alphaRad"]);
            Assert.Equal(r.Controls.ElevatorRad, (double)o["elevatorRad"]);
            Assert.Equal(r.Controls.Throttle, (double)o["throttle"]);
            Assert.Equal(r.Cost, (double)o["cost"]);
            Assert.Equal(true, o["converged"]);
            Assert.DoesNotContain('\n', json);
        }

        private static double[] Row(string line)
        {
            return line.Split(',').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        }
    }
}
