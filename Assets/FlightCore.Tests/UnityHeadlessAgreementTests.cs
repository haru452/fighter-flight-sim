using System.Collections.Generic;
using System.Globalization;
using System.IO;
using FlightCore.Aircraft;
using FlightCore.Atmosphere;
using FlightCore.Dynamics;
using FlightCore.Scenarios;
using FlightCore.Session;
using NUnit.Framework;
using UnityEngine;

namespace FlightSim.Tests
{
    /// <summary>
    /// Design 6.14: on a stable scenario the Unity path (FlightSession driven by frame times, CsvRecorder) must
    /// reproduce the headless CLI. Reference: Data/trimmed_60s_t_n_d.csv, the t, n and d columns of
    /// `dotnet run --project headless/FlightCore.Cli -- Assets/FlightCore.Tests/Data/trimmed_60s.json out.csv`
    /// (trim part of scenarios/elevator_step.json, no inputs, 60 s). To regenerate it:
    /// `cut -d, -f1,2,4 out.csv > Assets/FlightCore.Tests/Data/trimmed_60s_t_n_d.csv`. The headless test
    /// headless/FlightCore.UnitTests/UnityFixtureTests.cs reruns the scenario and fails if this file is stale.
    /// </summary>
    public class UnityHeadlessAgreementTests
    {
        private const string DataDir = "Assets/FlightCore.Tests/Data";

        [Test]
        public void Reference_scenario_uses_the_elevator_step_condition()
        {
            Scenario step = Scenario.Parse(File.ReadAllText("scenarios/elevator_step.json"));
            Scenario reference = Scenario.Parse(File.ReadAllText(Path.Combine(DataDir, "trimmed_60s.json")));
            Assert.That(reference.Atmosphere, Is.EqualTo(step.Atmosphere));
            Assert.That(reference.Xcg, Is.EqualTo(step.Xcg));
            Assert.That(reference.TrimTasMps, Is.EqualTo(step.TrimTasMps));
            Assert.That(reference.TrimAltitudeM, Is.EqualTo(step.TrimAltitudeM));
            Assert.That(reference.Inputs, Is.Empty);
            Assert.That(reference.DurationS, Is.EqualTo(60.0));
        }

        [Test]
        public void Unity_matches_headless_on_trimmed_flight()
        {
            Scenario sc = Scenario.Parse(File.ReadAllText("scenarios/elevator_step.json"));
            F16Data data = FlightDataLoader.LoadF16();
            IAtmosphere atm = AtmosphereFactory.FromName(sc.Atmosphere);
            var session = new FlightSession(data, atm, sc.Xcg, sc.TrimTasMps, sc.TrimAltitudeM);
            session.Controls = session.TrimControls;

            const long steps = 6000; // 60 s
            var rec = new CsvRecorder();
            rec.Begin();
            session.Recorder = rec;
            const double frame = 1.0 / 60.0; // frame times that are not a multiple of Dt
            while (session.StepCount < steps)
                session.Advance(System.Math.Min(frame, (steps - session.StepCount) * Simulation.Dt));
            Assert.That(session.StepCount, Is.EqualTo(steps));
            string csv = rec.End(session);

            List<double[]> unity = ReadColumns(csv, "t", "n", "d");
            List<double[]> headless = ReadColumns(File.ReadAllText(Path.Combine(DataDir, "trimmed_60s_t_n_d.csv")), "t", "n", "d");
            Assert.That(unity.Count, Is.EqualTo(headless.Count), "row count");
            double maxAlt = 0.0, maxNorth = 0.0;
            for (int i = 0; i < unity.Count; i++)
            {
                Assert.That(unity[i][0], Is.EqualTo(headless[i][0]).Within(1e-9), "t on row " + i);
                maxNorth = System.Math.Max(maxNorth, System.Math.Abs(unity[i][1] - headless[i][1]));
                maxAlt = System.Math.Max(maxAlt, System.Math.Abs(unity[i][2] - headless[i][2]));
            }
            Debug.Log("Unity vs headless over 60 s: max |altitude diff| = " + maxAlt + " m, max |north diff| = " + maxNorth + " m");
            Assert.That(maxAlt, Is.LessThanOrEqualTo(0.01), "altitude");
            Assert.That(maxNorth, Is.LessThanOrEqualTo(0.01), "north position (checks that the steps really ran)");
        }

        private static List<double[]> ReadColumns(string csv, params string[] names)
        {
            // a Windows checkout with core.autocrlf=true gives the fixture CRLF line endings
            string[] lines = csv.Replace("\r\n", "\n").Split('\n');
            string[] header = lines[0].Split(',');
            var idx = new int[names.Length];
            for (int j = 0; j < names.Length; j++)
            {
                idx[j] = System.Array.IndexOf(header, names[j]);
                Assert.That(idx[j], Is.GreaterThanOrEqualTo(0), "column " + names[j]);
            }
            var rows = new List<double[]>();
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].Length == 0) continue;
                string[] f = lines[i].Split(',');
                var r = new double[names.Length];
                for (int j = 0; j < names.Length; j++) r[j] = double.Parse(f[idx[j]], CultureInfo.InvariantCulture);
                rows.Add(r);
            }
            return rows;
        }
    }
}
