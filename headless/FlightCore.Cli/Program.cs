using System;
using System.IO;
using System.Text;
using FlightCore.Aircraft;
using FlightCore.Scenarios;

namespace FlightCore.Cli
{
    /// <summary>
    /// Usage: FlightCore.Cli [--data &lt;dir&gt;] &lt;scenario.json&gt; &lt;out.csv&gt;
    /// The F-16 data folder (Assets/StreamingAssets/FlightData/f16) is searched by walking up from the scenario
    /// file's folder, then from the current directory, unless --data is given.
    /// </summary>
    public static class Program
    {
        private const string Usage = "usage: FlightCore.Cli [--data <dir>] <scenario.json> <out.csv>";

        public static int Main(string[] args)
        {
            try
            {
                string dataDir = null, scenarioPath = null, outPath = null;
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--data")
                    {
                        if (i + 1 >= args.Length) return Fail("--data needs a directory. " + Usage);
                        dataDir = args[++i];
                    }
                    else if (scenarioPath == null) scenarioPath = args[i];
                    else if (outPath == null) outPath = args[i];
                    else return Fail("too many arguments. " + Usage);
                }
                if (scenarioPath == null || outPath == null) return Fail(Usage);
                if (!File.Exists(scenarioPath)) return Fail("scenario file not found: " + scenarioPath);

                if (dataDir == null) dataDir = FindDataDir(Path.GetDirectoryName(Path.GetFullPath(scenarioPath)))
                                              ?? FindDataDir(Directory.GetCurrentDirectory());
                if (dataDir == null || !Directory.Exists(dataDir))
                    return Fail("F-16 data folder not found (looked for Assets/StreamingAssets/FlightData/f16 above the scenario and the current directory); use --data <dir>");

                Scenario sc = Scenario.Parse(File.ReadAllText(scenarioPath));
                F16Data data = F16Data.Load(name => File.ReadAllText(Path.Combine(dataDir, name)));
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
