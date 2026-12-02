using System;
using FlightCore.Tables;

namespace FlightCore.Aircraft
{
    /// <summary>
    /// F-16 aerodynamic and thrust tables (Stevens and Lewis), axes exactly as in the book (angles in degrees).
    /// Table2D semantics (x = rows of the CSV, y = columns of the CSV):
    ///   Cx, Cm        : x = alpha [deg], y = elevator [deg]  (-24..24 step 12)
    ///   Cl, Cn        : x = alpha [deg], y = |beta| [deg]    (0..30 step 5; caller applies sign(beta))
    ///   Dlda, Dldr, Dnda, Dndr : x = alpha [deg], y = beta [deg] (-30..30 step 10)
    ///   ThrustIdle/Mil/Max : x = altitude [ft] (0..50000 step 10000), y = Mach (0..1 step 0.2), lbf
    /// Cz   : Table1D over alpha [deg]; the beta and elevator correction is applied by the caller.
    /// Damp : 9 Table1D over alpha [deg], in order CXq, CYr, CYp, CZq, Clr, Clp, Cmq, Cnr, Cnp.
    /// alpha axis for all alpha tables: -10..45 step 5 (12 points).
    /// </summary>
    public sealed class F16Data
    {
        public Table2D Cx, Cm, Cl, Cn, Dlda, Dldr, Dnda, Dndr, ThrustIdle, ThrustMil, ThrustMax;
        public Table1D Cz;
        public Table1D[] Damp;

        /// <param name="readFile">Receives a file name such as "cx.csv" and returns its text.</param>
        public static F16Data Load(Func<string, string> readFile)
        {
            if (readFile == null) throw new ArgumentNullException("readFile");
            var d = new F16Data();
            d.Cx = CsvTable.Parse2D(readFile("cx.csv"));
            d.Cm = CsvTable.Parse2D(readFile("cm.csv"));
            d.Cl = CsvTable.Parse2D(readFile("cl.csv"));
            d.Cn = CsvTable.Parse2D(readFile("cn.csv"));
            d.Dlda = CsvTable.Parse2D(readFile("dlda.csv"));
            d.Dldr = CsvTable.Parse2D(readFile("dldr.csv"));
            d.Dnda = CsvTable.Parse2D(readFile("dnda.csv"));
            d.Dndr = CsvTable.Parse2D(readFile("dndr.csv"));
            d.ThrustIdle = CsvTable.Parse2D(readFile("thrust_idle.csv"));
            d.ThrustMil = CsvTable.Parse2D(readFile("thrust_mil.csv"));
            d.ThrustMax = CsvTable.Parse2D(readFile("thrust_max.csv"));
            d.Cz = CsvTable.Parse1D(readFile("cz.csv"));
            d.Damp = CsvTable.ParseMulti1D(readFile("damp.csv"));
            return d;
        }
    }
}
