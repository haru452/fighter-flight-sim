using System;
using System.Collections.Generic;
using System.Globalization;

namespace FlightCore.Tables
{
    /// <summary>
    /// CSV table parser (InvariantCulture). Blank lines and lines starting with '#' are skipped.
    /// 1D: row 1 = label, x values; row 2 = label, y values.
    /// 2D: row 1 = label, y (column-axis) values; each later row = x (row-axis) value, then z values.
    /// </summary>
    public static class CsvTable
    {
        private static List<string[]> Rows(string text)
        {
            var rows = new List<string[]>();
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                string[] cells = line.Split(',');
                for (int i = 0; i < cells.Length; i++) cells[i] = cells[i].Trim();
                rows.Add(cells);
            }
            return rows;
        }

        private static double Num(string s)
        {
            return double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        private static double[] Nums(string[] cells, int start)
        {
            var r = new double[cells.Length - start];
            for (int i = 0; i < r.Length; i++) r[i] = Num(cells[start + i]);
            return r;
        }

        public static Table1D Parse1D(string text)
        {
            Table1D[] t = ParseMulti1D(text);
            if (t.Length != 1) throw new FormatException("1D table needs exactly one data row");
            return t[0];
        }

        /// <summary>Row 1 = label, x values; each later row = label, y values (shared x axis).</summary>
        public static Table1D[] ParseMulti1D(string text)
        {
            var rows = Rows(text);
            if (rows.Count < 2) throw new FormatException("1D table needs an axis row and a data row");
            double[] x = Nums(rows[0], 1);
            var result = new Table1D[rows.Count - 1];
            for (int r = 1; r < rows.Count; r++)
            {
                if (rows[r].Length != x.Length + 1) throw new FormatException("row " + r + " has wrong column count");
                result[r - 1] = new Table1D(x, Nums(rows[r], 1));
            }
            return result;
        }

        public static Table2D Parse2D(string text)
        {
            var rows = Rows(text);
            if (rows.Count < 3) throw new FormatException("2D table needs a header and at least 2 rows");
            double[] y = Nums(rows[0], 1);
            int nx = rows.Count - 1;
            var x = new double[nx];
            var z = new double[nx, y.Length];
            for (int i = 0; i < nx; i++)
            {
                string[] c = rows[i + 1];
                if (c.Length != y.Length + 1) throw new FormatException("row " + (i + 1) + " has wrong column count");
                x[i] = Num(c[0]);
                for (int j = 0; j < y.Length; j++) z[i, j] = Num(c[j + 1]);
            }
            return new Table2D(x, y, z);
        }
    }
}
