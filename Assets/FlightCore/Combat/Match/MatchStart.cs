using FlightCore.Math;

namespace FlightCore.Combat.Matches
{
    /// <summary>Where an aircraft starts: position, heading (from north, clockwise) and true airspeed.</summary>
    public struct StartPose
    {
        public Vec3 PositionNed;
        public double HeadingRad;
        public double SpeedMps;
    }

    /// <summary>
    /// Start placement: the blue lead SeparationM / 2 south of the centre heading north, the red lead as far north
    /// heading south, wingmen in a V behind each lead. Each team draws one jitter (position, heading, altitude, speed,
    /// uniform within the config's bounds) from the match seed, so the formation stays intact.
    /// </summary>
    public static class MatchStart
    {
        public static StartPose[] Poses(MatchConfig c)
        {
            var rng = new SeededRandom(SeededRandom.Mix(c.Seed));
            var poses = new StartPose[2 * c.TeamSize];
            for (int team = 0; team < 2; team++)
            {
                double dx = Jitter(rng, c.PositionJitterM), dy = Jitter(rng, c.PositionJitterM);
                double psi = (team == 0 ? 0.0 : System.Math.PI) + Jitter(rng, c.HeadingJitterRad);
                double alt = c.AltitudeM + Jitter(rng, c.AltitudeJitterM);
                double speed = c.SpeedMps + Jitter(rng, c.SpeedJitterMps);
                double half = 0.5 * c.SeparationM;
                var lead = new Vec3((team == 0 ? -half : half) + dx, dy, -alt);
                var fwd = new Vec3(System.Math.Cos(psi), System.Math.Sin(psi), 0.0);
                var right = new Vec3(-System.Math.Sin(psi), System.Math.Cos(psi), 0.0);
                for (int slot = 0; slot < c.TeamSize; slot++)
                {
                    Vec3 p = lead;
                    if (slot > 0)
                    {
                        int row = (slot + 1) / 2;               // 1, 1, 2, 2 ...: further back for larger teams
                        double side = slot % 2 == 1 ? -1.0 : 1.0; // odd slots left, even slots right
                        p = lead - fwd * (c.FormationBackM * row) + right * (side * c.FormationSideM * row);
                    }
                    poses[team * c.TeamSize + slot] = new StartPose { PositionNed = p, HeadingRad = psi, SpeedMps = speed };
                }
            }
            return poses;
        }

        private static double Jitter(SeededRandom rng, double bound)
        {
            return (2.0 * rng.NextDouble() - 1.0) * bound;
        }
    }
}
