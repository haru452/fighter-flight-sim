using System;
using System.IO;
using System.Text;
using FlightCore.Aircraft;
using FlightCore.Scenarios;

namespace FlightCore.Cli
{
    /// <summary>
    /// Usage: FlightCore.Cli [--data &lt;dir&gt;] &lt;scenario.json&gt; &lt;out.csv&gt;
    ///        FlightCore.Cli [--data &lt;dir&gt;] --trim-only &lt;scenario.json&gt;
    ///        FlightCore.Cli --weapons-report &lt;dir&gt;
    ///        FlightCore.Cli [--data &lt;dir&gt;] --match &lt;seed&gt; &lt;count&gt; &lt;out.csv&gt;
    ///        FlightCore.Cli [--data &lt;dir&gt;] --bench &lt;count&gt;
    /// --match and --bench run 3 v 3 matches with random pilots (see MatchCommand).
    /// --weapons-report writes the missile validation CSVs (see WeaponsReport) and needs no F-16 data.
    /// --trim-only prints the scenario's trim as one JSON line {alphaRad, elevatorRad, throttle, cost, converged}
    /// to stdout and exits 0 if the trim converged, 2 if not (the JSON is printed either way).
    /// The F-16 data folder (Assets/StreamingAssets/FlightData/f16) is searched by walking up from the scenario
    /// file's folder, then from the current directory, unless --data is given.
    /// </summary>
    public static class Program
    {
        private const string Usage = "usage: FlightCore.Cli [--data <dir>] <scenario.json> <out.csv> | [--data <dir>] --trim-only <scenario.json> | --weapons-report <dir> | [--data <dir>] --match <seed> <count> <out.csv> | [--data <dir>] --bench <count>";

        public static int Main(string[] args)
        {
            try
            {
                if (args.Length > 0 && args[0] == "--weapons-report")
                {
                    if (args.Length != 2) return Fail("--weapons-report needs one directory. " + Usage);
                    WeaponsReport.Write(args[1]);
                    return 0;
                }
                int m0 = args.Length >= 2 && args[0] == "--data" ? 2 : 0;
                if (args.Length > m0 && (args[m0] == "--match" || args[m0] == "--bench"))
                {
                    string dir = m0 == 2 ? args[1] : FindDataDir(Directory.GetCurrentDirectory());
                    if (dir == null || !Directory.Exists(dir))
                        return Fail("F-16 data folder not found; use --data <dir>");
                    F16Data f16 = F16Data.Load(name => File.ReadAllText(Path.Combine(dir, name)));
                    var inv = System.Globalization.CultureInfo.InvariantCulture;
                    if (args[m0] == "--match")
                    {
                        if (args.Length != m0 + 4) return Fail("--match needs <seed> <count> <out.csv>. " + Usage);
                        return MatchCommand.Run(f16, ulong.Parse(args[m0 + 1], inv), int.Parse(args[m0 + 2], inv),
                                                args[m0 + 3]);
                    }
                    if (args.Length != m0 + 2) return Fail("--bench needs <count>. " + Usage);
                    return MatchCommand.Bench(f16, int.Parse(args[m0 + 1], inv));
                }
                string dataDir = null, scenarioPath = null, outPath = null;
                bool trimOnly = false;
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--data")
                    {
                        if (i + 1 >= args.Length) return Fail("--data needs a directory. " + Usage);
                        dataDir = args[++i];
                    }
                    else if (args[i] == "--trim-only") trimOnly = true;
                    else if (scenarioPath == null) scenarioPath = args[i];
                    else if (outPath == null && !trimOnly) outPath = args[i];
                    else return Fail("too many arguments. " + Usage);
                }
                if (trimOnly && outPath != null) return Fail("--trim-only takes no output file. " + Usage);
                if (scenarioPath == null || (outPath == null && !trimOnly)) return Fail(Usage);
                if (!File.Exists(scenarioPath)) return Fail("scenario file not found: " + scenarioPath);

                if (dataDir == null) dataDir = FindDataDir(Path.GetDirectoryName(Path.GetFullPath(scenarioPath)))
                                              ?? FindDataDir(Directory.GetCurrentDirectory());
                if (dataDir == null || !Directory.Exists(dataDir))
                    return Fail("F-16 data folder not found (looked for Assets/StreamingAssets/FlightData/f16 above the scenario and the current directory); use --data <dir>");

                Scenario sc = Scenario.Parse(File.ReadAllText(scenarioPath));
                F16Data data = F16Data.Load(name => File.ReadAllText(Path.Combine(dataDir, name)));
                if (trimOnly)
                {
                    Trim.TrimResult trim = ScenarioRunner.Trim(sc, data);
                    Console.WriteLine(ScenarioRunner.TrimJson(trim));
                    return trim.Converged ? 0 : 2;
                }
                string csv = ScenarioRunner.RunToCsv(sc, data);

                string outDir = Path.GetDirectoryName(Path.GetFullPath(outPath));
                if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);
                File.WriteAllBytes(outPath, new UTF8Encoding(false).GetBytes(csv));
                Console.WriteLine("wrote " + outPath);
                return 0;
            }
            catch (Exception e)
            {
                return Fail(e.Message);
            }
        }

        private static int Fail(string message)
        {
            Console.Error.WriteLine("error: " + message);
            return 1;
        }

        private static string FindDataDir(string start)
        {
            var dir = new DirectoryInfo(start);
            while (dir != null)
            {
                string cand = Path.Combine(dir.FullName, "Assets", "StreamingAssets", "FlightData", "f16");
                if (Directory.Exists(cand)) return cand;
                dir = dir.Parent;
            }
            return null;
        }
    }
}
