using System.IO;
using FlightCore.Aircraft;
using UnityEngine;

namespace FlightSim
{
    /// <summary>Loads the F-16 tables from StreamingAssets/FlightData/f16 (the same CSVs the headless CLI reads).</summary>
    public static class FlightDataLoader
    {
        public static string F16Directory
        {
            get { return Path.Combine(Application.streamingAssetsPath, "FlightData", "f16"); }
        }

        public static F16Data LoadF16()
        {
            string dir = F16Directory;
            return F16Data.Load(name => File.ReadAllText(Path.Combine(dir, name)));
        }
    }
}
