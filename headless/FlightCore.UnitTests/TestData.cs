using System;
using System.IO;
using FlightCore.Aircraft;

namespace FlightCore.UnitTests
{
    /// <summary>Loads the F-16 tables from Assets/StreamingAssets, found above the test binaries.</summary>
    internal static class TestData
    {
        private static F16Data _f16;

        public static F16Data F16()
        {
            if (_f16 != null) return _f16;
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                string cand = Path.Combine(dir.FullName, "Assets", "StreamingAssets", "FlightData", "f16");
                if (Directory.Exists(cand))
                {
                    _f16 = F16Data.Load(name => File.ReadAllText(Path.Combine(cand, name)));
                    return _f16;
                }
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("Assets/StreamingAssets/FlightData/f16 not found above " + AppContext.BaseDirectory);
        }
    }
}
