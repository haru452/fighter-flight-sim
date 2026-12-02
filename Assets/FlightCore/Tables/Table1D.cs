using System;

namespace FlightCore.Tables
{
    /// <summary>
    /// 1D piecewise-linear table. Out of range returns the edge value and sets clamped = true.
    /// (The book's code extrapolates at the edges; we intentionally clamp instead.)
    /// </summary>
    public sealed class Table1D
    {
        private readonly double[] _x;
        private readonly double[] _y;

        public int Length { get { return _x.Length; } }

        public Table1D(double[] x, double[] y)
        {
            if (x == null) throw new ArgumentNullException("x");
            if (y == null) throw new ArgumentNullException("y");
            if (x.Length < 2) throw new ArgumentException("need at least 2 points");
            if (x.Length != y.Length) throw new ArgumentException("x and y length mismatch");
            for (int i = 1; i < x.Length; i++)
                if (!(x[i] > x[i - 1])) throw new ArgumentException("x must be strictly increasing");
            _x = (double[])x.Clone();
            _y = (double[])y.Clone();
        }

        /// <summary>Finds cell index i and fraction t in [0,1] for v; clamps outside the axis.</summary>
        internal static int Locate(double[] axis, double v, out double t, out bool clamped)
        {
            int n = axis.Length;
            clamped = false;
            if (double.IsNaN(v)) { v = axis[0]; clamped = true; }
            if (v <= axis[0])
            {
                clamped = clamped || v < axis[0];
                t = 0.0;
                return 0;
            }
            if (v >= axis[n - 1])
            {
                clamped = v > axis[n - 1];
                t = 1.0;
                return n - 2;
            }
            int lo = 0, hi = n - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (axis[mid] <= v) lo = mid; else hi = mid;
            }
            t = (v - axis[lo]) / (axis[lo + 1] - axis[lo]);
            return lo;
        }

        public double Eval(double x, out bool clamped)
        {
            double t;
            int i = Locate(_x, x, out t, out clamped);
            return _y[i] + t * (_y[i + 1] - _y[i]);
        }
    }
}
