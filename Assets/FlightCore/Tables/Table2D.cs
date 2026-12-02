using System;

namespace FlightCore.Tables
{
    /// <summary>
    /// 2D bilinear table, z[i, j] is the value at (x[i], y[j]).
    /// Out of range returns the edge value and sets clamped = true (no extrapolation).
    /// </summary>
    public sealed class Table2D
    {
        private readonly double[] _x;
        private readonly double[] _y;
        private readonly double[,] _z;

        public int XCount { get { return _x.Length; } }
        public int YCount { get { return _y.Length; } }

        public Table2D(double[] x, double[] y, double[,] z)
        {
            if (x == null) throw new ArgumentNullException("x");
            if (y == null) throw new ArgumentNullException("y");
            if (z == null) throw new ArgumentNullException("z");
            if (x.Length < 2 || y.Length < 2) throw new ArgumentException("need at least 2 points per axis");
            if (z.GetLength(0) != x.Length || z.GetLength(1) != y.Length)
                throw new ArgumentException("z dimensions must be [x.Length, y.Length]");
            for (int i = 1; i < x.Length; i++)
                if (!(x[i] > x[i - 1])) throw new ArgumentException("x must be strictly increasing");
            for (int j = 1; j < y.Length; j++)
                if (!(y[j] > y[j - 1])) throw new ArgumentException("y must be strictly increasing");
            _x = (double[])x.Clone();
            _y = (double[])y.Clone();
            _z = (double[,])z.Clone();
        }

        public double Eval(double x, double y, out bool clamped)
        {
            double tx, ty;
            bool cx, cy;
            int i = Table1D.Locate(_x, x, out tx, out cx);
            int j = Table1D.Locate(_y, y, out ty, out cy);
            clamped = cx || cy;
            double a = _z[i, j] + tx * (_z[i + 1, j] - _z[i, j]);
            double b = _z[i, j + 1] + tx * (_z[i + 1, j + 1] - _z[i, j + 1]);
            return a + ty * (b - a);
        }
    }
}
