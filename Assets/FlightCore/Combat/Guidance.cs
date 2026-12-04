using FlightCore.Math;

namespace FlightCore.Combat
{
    /// <summary>Guidance laws and the fuze's kill probability (Zarchan, Tactical and Strategic Missile Guidance).</summary>
    public static class Guidance
    {
        /// <summary>
        /// Proportional navigation: a = N Vc (omega x r^), with r = target - missile, v = target velocity - missile
        /// velocity, line-of-sight rate omega = (r x v) / |r|^2 and closing speed Vc = -(r . v) / |r|. The command is
        /// perpendicular to the line of sight.
        /// </summary>
        public static Vec3 ProportionalNavigation(Vec3 relPos, Vec3 relVel, double navConstant)
        {
            double r2 = Vec3.Dot(relPos, relPos);
            if (r2 < 1e-12) return new Vec3(0.0, 0.0, 0.0);
            double r = System.Math.Sqrt(r2);
            Vec3 omega = Vec3.Cross(relPos, relVel) / r2;
            double vc = -Vec3.Dot(relPos, relVel) / r;
            return Vec3.Cross(omega, relPos / r) * (navConstant * vc);
        }

        /// <summary>Line-of-sight rate magnitude, rad/s.</summary>
        public static double LineOfSightRate(Vec3 relPos, Vec3 relVel)
        {
            double r2 = Vec3.Dot(relPos, relPos);
            return r2 < 1e-12 ? 0.0 : Vec3.Cross(relPos, relVel).Length / r2;
        }

        /// <summary>True if the target is within the seeker's gimbal angle of the missile's velocity.</summary>
        public static bool InSeekerCone(Vec3 missileVel, Vec3 relPos, double gimbalRad)
        {
            double vm = missileVel.Length, r = relPos.Length;
            if (vm < 1e-9 || r < 1e-9) return true;
            double cos = Vec3.Dot(missileVel, relPos) / (vm * r);
            return cos >= System.Math.Cos(gimbalRad);
        }

        /// <summary>Fuze kill probability against miss distance: inner Pk within FuzeInnerM, 0 at FuzeRadiusM, linear between.</summary>
        public static double KillProbability(MissileConfig c, double missM)
        {
            if (missM <= c.FuzeInnerM) return c.FuzeInnerPk;
            if (missM >= c.FuzeRadiusM) return 0.0;
            return c.FuzeInnerPk * (c.FuzeRadiusM - missM) / (c.FuzeRadiusM - c.FuzeInnerM);
        }
    }
}
