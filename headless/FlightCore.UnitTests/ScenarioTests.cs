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
            string csv = ScenarioRunner.RunToCsv(Scenario.Parse(Example), StevensLewisCheckCase.LoadData());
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
            string a = ScenarioRunner.RunToCsv(Scenario.Parse(Example), data);
            string b = ScenarioRunner.RunToCsv(Scenario.Parse(Example), data);
            Assert.Equal(a, b);
            Assert.True(System.Text.Encoding.UTF8.GetBytes(a).SequenceEqual(System.Text.Encoding.UTF8.GetBytes(b)));
        }

        [Fact]
        public void Input_is_a_delta_from_trim_and_holds_until_next_entry()
        {
            string json = Example.Replace("\"durationS\": 30.0", "\"durationS\": 3.0");
            string[] rows = ScenarioRunner.RunToCsv(Scenario.Parse(json), StevensLewisCheckCase.LoadData()).Split('\n');
            double[] r0 = Row(rows[1]), r99 = Row(rows[100]), r100 = Row(rows[101]), r300 = Row(rows[301]);
            int el = Array.IndexOf(CsvLog.Header.Split(','), "elevator");
            Assert.Equal(r0[el], r99[el]);
            Assert.Equal(r0[el] - 1.0 * System.Math.PI / 180.0, r100[el], 12);
            Assert.Equal(r100[el], r300[el]);
        }

        private static double[] Row(string line)
        {
            return line.Split(',').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        }
    }
}
