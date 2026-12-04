using FlightCore.Math;

namespace FlightCore.Combat
{
    /// <summary>Geometry for hits and fuzes. Positions are relative to the target, so the target is the origin.</summary>
    public static class HitTest
    {
        /// <summary>Shortest distance from the origin to the segment a -> b (|a| when a = b).</summary>
        public static double ClosestDistance(Vec3 a, Vec3 b)
        {
            Vec3 d = b - a;
            double dd = Vec3.Dot(d, d);
            if (dd <= 0.0) return a.Length;
            double t = -Vec3.Dot(a, d) / dd;
            if (t < 0.0) t = 0.0;
            else if (t > 1.0) t = 1.0;
            return (a + d * t).Length;
        }
    }
}
