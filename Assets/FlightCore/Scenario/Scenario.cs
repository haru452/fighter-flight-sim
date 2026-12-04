using System;
using System.Collections.Generic;

namespace FlightCore.Scenarios
{
    // Folder is FlightCore/Scenario, namespace is FlightCore.Scenarios so the class name Scenario does not clash with it.

    /// <summary>One step-wise input entry. Null = field not given (keeps the previous delta). Deltas from the trim controls.</summary>
    public sealed class ScenarioInput
    {
        public double T;
        public double? ElevatorDeg, AileronDeg, RudderDeg;
        /// <summary>Throttle delta in 0..1 units.</summary>
        public double? Throttle;
    }

    /// <summary>
    /// One autopilot command change. Null = not given (keeps the previous value). A row with headingDeg or altitudeM
    /// switches to the outer (heading/altitude/speed) command, a row with nz or bankDeg to the inner (G/bank) one.
    /// </summary>
    public sealed class ScenarioAutopilot
    {
        public double T;
        public double? HeadingDeg, AltitudeM, TasMps, Nz, BankDeg;
    }

    /// <summary>A scripted run: trim condition, duration and step-wise control deltas from trim.</summary>
    public sealed class Scenario
    {
        public string Name;
        /// <summary>"isa1976" or "stevensLewis".</summary>
        public string Atmosphere;
        public double Xcg;
        public double TrimTasMps;
        public double TrimAltitudeM;
        public double DurationS;
        /// <summary>Upper limit for durationS (sanity limit; also keeps the step count far from int overflow).</summary>
        public const double MaxDurationS = 3600.0;

        /// <summary>Sorted by T (stable).</summary>
        public List<ScenarioInput> Inputs = new List<ScenarioInput>();
        /// <summary>SAS (SimpleSas default gains) on under the controls. Default false.</summary>
        public bool Sas;
        /// <summary>Autopilot command changes, sorted by T (stable). Empty = no autopilot (manual inputs only).</summary>
        public List<ScenarioAutopilot> Autopilot = new List<ScenarioAutopilot>();

        /// <summary>Parses the scenario JSON. Throws FormatException with a clear message on any problem.</summary>
        public static Scenario Parse(string json)
        {
            var root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) throw new FormatException("scenario: top level must be a JSON object");
            CheckKeys(root, "scenario", "name", "atmosphere", "xcg", "trim", "durationS", "inputs", "sas", "autopilot");
            var s = new Scenario();
            s.Name = Str(root, "name", "scenario");
            s.Atmosphere = Str(root, "atmosphere", "isa1976");
            if (!FlightCore.Atmosphere.AtmosphereFactory.IsKnown(s.Atmosphere))
                throw new FormatException("scenario: unknown atmosphere '" + s.Atmosphere + "' (use isa1976 or stevensLewis)");
            s.Xcg = Num(root, "xcg", 0.35, false);
            var trim = Get(root, "trim") as Dictionary<string, object>;
            if (trim == null) throw new FormatException("scenario: missing object 'trim'");
            CheckKeys(trim, "trim", "tasMps", "altitudeM");
            s.TrimTasMps = Num(trim, "tasMps", 0.0, true);
            s.TrimAltitudeM = Num(trim, "altitudeM", 0.0, true);
            s.DurationS = Num(root, "durationS", 0.0, true);
            if (!(s.DurationS >= 0.0) || s.DurationS > MaxDurationS)
                throw new FormatException("scenario: durationS must be in 0.." + MaxDurationS + " s");

            object arr = Get(root, "inputs");
            if (arr != null)
            {
                var list = arr as List<object>;
                if (list == null) throw new FormatException("scenario: 'inputs' must be an array");
                foreach (object o in list)
                {
                    var e = o as Dictionary<string, object>;
                    if (e == null) throw new FormatException("scenario: each input must be an object");
                    CheckKeys(e, "input", "t", "elevatorDeg", "aileronDeg", "rudderDeg", "throttle");
                    var inp = new ScenarioInput();
                    inp.T = Num(e, "t", 0.0, true);
                    inp.ElevatorDeg = Opt(e, "elevatorDeg");
                    inp.AileronDeg = Opt(e, "aileronDeg");
                    inp.RudderDeg = Opt(e, "rudderDeg");
                    inp.Throttle = Opt(e, "throttle");
                    s.Inputs.Add(inp);
                }
                SortByT(s.Inputs, e => e.T);
            }

            object sas = Get(root, "sas");
            if (sas != null)
            {
                if (!(sas is bool)) throw new FormatException("scenario: 'sas' must be true or false");
                s.Sas = (bool)sas;
            }

            object ap = Get(root, "autopilot");
            if (ap != null)
            {
                if (arr != null) throw new FormatException("scenario: give either 'inputs' or 'autopilot', not both");
                var list = ap as List<object>;
                if (list == null) throw new FormatException("scenario: 'autopilot' must be an array");
                foreach (object o in list)
                {
                    var e = o as Dictionary<string, object>;
                    if (e == null) throw new FormatException("scenario: each autopilot entry must be an object");
                    CheckKeys(e, "autopilot entry", "t", "headingDeg", "altitudeM", "tasMps", "nz", "bankDeg");
                    s.Autopilot.Add(new ScenarioAutopilot
                    {
                        T = Num(e, "t", 0.0, true),
                        HeadingDeg = Opt(e, "headingDeg"), AltitudeM = Opt(e, "altitudeM"), TasMps = Opt(e, "tasMps"),
                        Nz = Opt(e, "nz"), BankDeg = Opt(e, "bankDeg")
                    });
                }
                SortByT(s.Autopilot, e => e.T);
            }
            return s;
        }

        // Stable insertion sort by time.
        private static void SortByT<T>(List<T> items, Func<T, double> time)
        {
            for (int i = 1; i < items.Count; i++)
            {
                T x = items[i];
                int j = i - 1;
                while (j >= 0 && time(items[j]) > time(x)) { items[j + 1] = items[j]; j--; }
                items[j + 1] = x;
            }
        }

        private static void CheckKeys(Dictionary<string, object> d, string where, params string[] allowed)
        {
            foreach (string k in d.Keys)
                if (Array.IndexOf(allowed, k) < 0)
                    throw new FormatException("scenario: unknown key '" + k + "' in " + where + " (allowed: " + string.Join(", ", allowed) + ")");
        }

        private static object Get(Dictionary<string, object> d, string key)
        {
            object v;
            return d.TryGetValue(key, out v) ? v : null;
        }

        private static string Str(Dictionary<string, object> d, string key, string def)
        {
            object v = Get(d, key);
            if (v == null) return def;
            var s = v as string;
            if (s == null) throw new FormatException("scenario: '" + key + "' must be a string");
            return s;
        }

        private static double Num(Dictionary<string, object> d, string key, double def, bool required)
        {
            object v = Get(d, key);
            if (v == null)
            {
                if (required) throw new FormatException("scenario: missing number '" + key + "'");
                return def;
            }
            if (!(v is double)) throw new FormatException("scenario: '" + key + "' must be a number");
            double x = (double)v;
            if (double.IsNaN(x) || double.IsInfinity(x)) throw new FormatException("scenario: '" + key + "' is not finite");
            return x;
        }

        private static double? Opt(Dictionary<string, object> d, string key)
        {
            return Get(d, key) == null ? (double?)null : Num(d, key, 0.0, true);
        }
    }
}
