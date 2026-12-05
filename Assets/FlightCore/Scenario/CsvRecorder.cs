using System;
using System.IO;
using System.Text;
using FlightCore.Dynamics;
using FlightCore.Session;

namespace FlightCore.Scenarios
{
    /// <summary>
    /// Records a flight in memory with the headless CSV format (CsvLog: same columns, units and row convention),
    /// so validation/compare.py reads it next to a headless run. Row k = state at t = k*Dt from the start of the
    /// recording plus the command for the step that follows; End adds the last state with the current command,
    /// so N recorded steps give N+1 rows, as in the CLI.
    /// </summary>
    public sealed class CsvRecorder
    {
        private StringBuilder _sb;
        private long _rows;

        public bool IsRecording { get { return _sb != null; } }
        /// <summary>Recorded duration in seconds.</summary>
        public double Seconds { get { return _rows * Simulation.Dt; } }

        public void Begin()
        {
            _sb = new StringBuilder(1 << 20);
            CsvLog.AppendHeader(_sb);
            _rows = 0;
        }

        /// <summary>Appends the row for the current state and the command about to be applied.</summary>
        public void Record(Simulation sim, ControlInputs command)
        {
            if (_sb == null) return;
            CsvLog.AppendRow(_sb, _rows, sim.State, sim.Outputs(command), command, sim.Flags);
            _rows++;
        }

        /// <summary>Adds the final row and returns the CSV text; recording stops.</summary>
        public string End(FlightSession session)
        {
            if (_sb == null) throw new InvalidOperationException("not recording");
            Record(session.Sim, session.Controls);
            string csv = _sb.ToString();
            _sb = null;
            return csv;
        }

        /// <summary>Writes the CSV (UTF-8 without BOM, as the CLI) as flight_yyyyMMdd_HHmmss.csv; returns the path.</summary>
        public static string Save(string csv, string directory)
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "flight_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
            File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(csv));
            return path;
        }
    }
}
