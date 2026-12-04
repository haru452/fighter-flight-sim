using FlightCore.Math;

namespace FlightCore.Combat
{
    /// <summary>Something hot the seeker can see: the target aircraft or a flare. Intensity in IrConfig units.</summary>
    public struct IrSource
    {
        public Vec3 PositionNed;
        public Vec3 VelocityNed;
        public double Intensity;
        public bool IsTarget;
        /// <summary>Identity for the seeker's memory of rejected sources (flares: their number); 0 = none.</summary>
        public int Id;
    }

    /// <summary>Brightness of the aircraft (by aspect) and of a flare (by age).</summary>
    public static class Infrared
    {
        /// <summary>
        /// Aircraft brightness seen from the missile: the angle between the aircraft's tail direction and the
        /// direction from the aircraft to the missile, looked up in the aspect table (linear, end values outside).
        /// </summary>
        public static double AircraftIntensity(IrConfig c, Vec3 tailDirNed, Vec3 targetToMissileNed)
        {
            double lt = tailDirNed.Length, lm = targetToMissileNed.Length;
            if (lt < 1e-12 || lm < 1e-12) return c.AspectIntensity[0];
            double cos = Vec3.Dot(tailDirNed, targetToMissileNed) / (lt * lm);
            if (cos > 1.0) cos = 1.0;
            else if (cos < -1.0) cos = -1.0;
            double deg = System.Math.Acos(cos) * 180.0 / System.Math.PI;
            double[] a = c.AspectDeg, v = c.AspectIntensity;
            if (deg <= a[0]) return v[0];
            for (int i = 1; i < a.Length; i++)
                if (deg <= a[i]) return v[i - 1] + (v[i] - v[i - 1]) * (deg - a[i - 1]) / (a[i] - a[i - 1]);
            return v[v.Length - 1];
        }

        /// <summary>Brightness of one flare: its own burn time (BurnScale) and brightness (IntensityScale).</summary>
        public static double FlareIntensity(IrConfig c, in Flare f)
        {
            double burn = f.BurnScale > 0.0 ? f.BurnScale : 1.0;
            double scale = f.IntensityScale > 0.0 ? f.IntensityScale : 1.0;
            return FlareIntensity(c, f.AgeS / burn) * scale;
        }

        /// <summary>Flare brightness: 0 -> peak over the rise time, peak to the hold end, down to 0 at burn-out.</summary>
        public static double FlareIntensity(IrConfig c, double ageS)
        {
            if (ageS <= 0.0 || ageS >= c.FlareBurnOutS) return 0.0;
            if (ageS < c.FlareRiseS) return c.FlarePeak * ageS / c.FlareRiseS;
            if (ageS <= c.FlareHoldEndS) return c.FlarePeak;
            return c.FlarePeak * (c.FlareBurnOutS - ageS) / (c.FlareBurnOutS - c.FlareHoldEndS);
        }
    }
}
