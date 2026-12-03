using System;
using System.IO;
using FlightCore.Aircraft;
using FlightCore.Tables;
using Xunit;

namespace FlightCore.UnitTests
{
    public class TableTests
    {
        private static readonly double[] Ax = { 0.0, 10.0, 20.0 };

        [Fact]
        public void Table1D_exact_at_grid()
        {
            var t = new Table1D(Ax, new[] { 1.0, 5.0, -3.0 });
            bool c;
            Assert.Equal(1.0, t.Eval(0.0, out c)); Assert.False(c);
            Assert.Equal(5.0, t.Eval(10.0, out c)); Assert.False(c);
            Assert.Equal(-3.0, t.Eval(20.0, out c)); Assert.False(c);
        }

        [Fact]
        public void Table1D_linear_between()
        {
            var t = new Table1D(Ax, new[] { 1.0, 5.0, -3.0 });
            bool c;
            Assert.Equal(3.0, t.Eval(5.0, out c), 12); Assert.False(c);
            Assert.Equal(1.0, t.Eval(15.0, out c), 12); Assert.False(c);
        }

        [Fact]
        public void Table1D_clamps_outside_and_flags()
        {
            var t = new Table1D(Ax, new[] { 1.0, 5.0, -3.0 });
            bool c;
            Assert.Equal(1.0, t.Eval(-100.0, out c)); Assert.True(c);
            Assert.Equal(-3.0, t.Eval(21.0, out c)); Assert.True(c);
            Assert.Equal(1.0, t.Eval(double.NaN, out c)); Assert.True(c);
        }

        [Fact]
        public void Table2D_bilinear_center()
        {
            var z = new double[,] { { 1.0, 2.0 }, { 3.0, 8.0 } };
            var t = new Table2D(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, z);
            bool c;
            Assert.Equal(3.5, t.Eval(0.5, 0.5, out c), 12); Assert.False(c);
            Assert.Equal(2.0, t.Eval(0.0, 1.0, out c), 12); Assert.False(c);
            // x is the first (row) index: z[1,0] = 3
            Assert.Equal(3.0, t.Eval(1.0, 0.0, out c), 12);
        }

        [Fact]
        public void Table2D_clamps_each_axis()
        {
            var z = new double[,] { { 1.0, 2.0 }, { 3.0, 8.0 } };
            var t = new Table2D(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, z);
            bool c;
            Assert.Equal(8.0, t.Eval(5.0, 5.0, out c)); Assert.True(c);
            Assert.Equal(2.0, t.Eval(0.0, 9.0, out c)); Assert.True(c);
        }

        [Fact]
        public void CsvTable_skips_comments_and_uses_invariant_culture()
        {
            var t = CsvTable.Parse2D("# c\nlabel,0,1\n\n0,1.5,2.5\n1,3.5,4.5\n");
            bool c;
            Assert.Equal(3.0, t.Eval(0.5, 0.5, out c), 12);
            var t1 = CsvTable.Parse1D("# c\nx,0,10\ny,0,1e1\n");
            Assert.Equal(5.0, t1.Eval(5.0, out c), 12);
        }

        // ---- real data ----

        private static string FindDataDir()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                string cand = Path.Combine(dir.FullName, "Assets", "StreamingAssets", "FlightData", "f16");
                if (Directory.Exists(cand)) return cand;
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("Assets/StreamingAssets/FlightData/f16 not found above " + AppContext.BaseDirectory);
        }

        private static F16Data Load()
        {
            string d = FindDataDir();
            return F16Data.Load(name => File.ReadAllText(Path.Combine(d, name)));
        }

        [Fact]
        public void F16Data_loads_all_tables()
        {
            var d = Load();
            Assert.Equal(12, d.Cx.XCount); Assert.Equal(5, d.Cx.YCount);
            Assert.Equal(12, d.Cm.XCount); Assert.Equal(5, d.Cm.YCount);
            Assert.Equal(12, d.Cl.XCount); Assert.Equal(7, d.Cl.YCount);
            Assert.Equal(12, d.Cn.XCount); Assert.Equal(7, d.Cn.YCount);
            foreach (var t in new[] { d.Dlda, d.Dldr, d.Dnda, d.Dndr })
            {
                Assert.Equal(12, t.XCount); Assert.Equal(7, t.YCount);
            }
            foreach (var t in new[] { d.ThrustIdle, d.ThrustMil, d.ThrustMax })
            {
                Assert.Equal(6, t.XCount); Assert.Equal(6, t.YCount);
            }
            Assert.Equal(12, d.Cz.Length);
            Assert.Equal(9, d.Damp.Length);
            foreach (var t in d.Damp) Assert.Equal(12, t.Length);
        }

        private static void Spot(Table2D t, double x, double y, double expected)
        {
            bool c;
            Assert.Equal(expected, t.Eval(x, y, out c), 12);
            Assert.False(c);
        }

        private static void Spot(Table1D t, double x, double expected)
        {
            bool c;
            Assert.Equal(expected, t.Eval(x, out c), 12);
            Assert.False(c);
        }

        // Expected values are taken from the AeroBenchVVPython source arrays (cx.py etc.).
        // "row r, col c" = r-th written row / c-th value in the np.array literal (before .T).
        // For alpha tables c = (alpha + 10) / 5; r indexes the other axis.
        [Fact]
        public void F16Data_spot_values()
        {
            var d = Load();
            // cx.py: row0 (el -24) col0 (a -10); row2 (el 0) col5 (a 15); row4 (el 24) col11 (a 45)
            Spot(d.Cx, -10, -24, -0.099); Spot(d.Cx, 15, 0, 0.094); Spot(d.Cx, 45, 24, 0.040);
            // cm.py: row0 col0; row2 (el 0) col5 (a 15); row4 (el 24) col11 (a 45)
            Spot(d.Cm, -10, -24, 0.205); Spot(d.Cm, 15, 0, 0.010); Spot(d.Cm, 45, 24, -0.005);
            // cl: (a 20, |b| 30), (a 15, |b| 15), (a -10, |b| 5). Rows a=15..25 are the textbook values, not
            // AeroBench's (which differ there). The Stevens-Lewis check case (alpha 28.6 deg, |beta| 11.5 deg)
            // interpolates between rows a=25 and a=30, so it confirms only row a=25; rows a=15 and a=20 are not
            // checked against the book yet (book check (a) in docs/notes/next-steps.md).
            Spot(d.Cl, 20, 30, -0.074); Spot(d.Cl, 15, 15, -0.044); Spot(d.Cl, -10, 5, -0.001);
            // cn.py: row6 (|b| 30) col0; row3 (|b| 15) col8 (a 30); row5 (|b| 25) col11 (a 45)
            Spot(d.Cn, -10, 30, 0.079); Spot(d.Cn, 30, 15, 0.002); Spot(d.Cn, 45, 25, -0.013);
            // dlda.py: row0 (b -30) col6 (a 20); row3 (b 0) col11 (a 45); row6 (b 30) col6 (a 20)
            Spot(d.Dlda, 20, -30, -0.082); Spot(d.Dlda, 45, 0, -0.012); Spot(d.Dlda, 20, 30, -0.003);
            // dldr.py: row0 (b -30) col4 (a 10); row3 (b 0) col7 (a 25); row6 (b 30) col9 (a 35)
            Spot(d.Dldr, 10, -30, -0.005); Spot(d.Dldr, 25, 0, 0.015); Spot(d.Dldr, 35, 30, 0.014);
            // dnda.py: row0 (b -30) col0; row4 (b 10) col5 (a 15); row6 (b 30) col11 (a 45)
            Spot(d.Dnda, -10, -30, 0.001); Spot(d.Dnda, 15, 10, -0.008); Spot(d.Dnda, 45, 30, 0.001);
            // dndr.py: row0 (b -30) col8 (a 30); row3 (b 0) col10 (a 40); row6 (b 30) col0 (a -10)
            Spot(d.Dndr, 30, -30, -0.030); Spot(d.Dndr, 40, 0, -0.033); Spot(d.Dndr, -10, 30, -0.062);
            // cz.py: a[0] (a -10), a[6] (a 20), a[11] (a 45)
            Spot(d.Cz, -10, 0.770); Spot(d.Cz, 20, -1.355); Spot(d.Cz, 45, -2.229);
            // dampp.py: row0 CXq col0; row6 Cmq col7 (a 25); row3 CZq col10 (a 40); row8 Cnp col11 (a 45)
            Spot(d.Damp[0], -10, -0.267); Spot(d.Damp[6], 25, -6.00);
            Spot(d.Damp[3], 40, -38.3); Spot(d.Damp[8], 45, 0.150);
            // thrust.py: array rows = Mach (0,.2,..1), cols = altitude (0,10k,..50k).
            // a (idle): row0 col0; row3 (M .6) col4 (40k); row5 (M 1) col5 (50k)
            Spot(d.ThrustIdle, 0, 0.0, 1060); Spot(d.ThrustIdle, 40000, 0.6, 910); Spot(d.ThrustIdle, 50000, 1.0, 700);
            // b (mil): row0 col0; row4 (M .8) col1 (10k); row5 col5
            Spot(d.ThrustMil, 0, 0.0, 12680); Spot(d.ThrustMil, 10000, 0.8, 10176); Spot(d.ThrustMil, 50000, 1.0, 2310);
            // c (max): row0 col0; row2 (M .4) col3 (30k); row5 col5
            Spot(d.ThrustMax, 0, 0.0, 20000); Spot(d.ThrustMax, 30000, 0.4, 8154); Spot(d.ThrustMax, 50000, 1.0, 5057);
        }
    }
}
