using System.Globalization;
using System.IO;
using System.Text;
using FlightCore.Atmosphere;
using FlightCore.Combat;
using FlightCore.Math;

namespace FlightCore.Cli
{
    /// <summary>
    /// --weapons-report &lt;dir&gt;: CSVs for docs/validation/weapons.md (plotted by validation/weapons_plots.py).
    /// <list type="bullet">
    /// <item>missile_straight_3000.csv, missile_straight_9000.csv: launched level at 250 m/s, held level (the lift
    /// carries the weight), 30 s or until below the minimum speed. Columns t, x, alt, speed, mach, mass, thrust.</item>
    /// <item>missile_turn_20g.csv: from the same launch at 3000 m, after burnout (6 s) one missile pulls a steady 20 G
    /// level turn while the other flies straight. Columns t, speed_straight, speed_turn, g_turn.</item>
    /// <item>pn_example.csv: the proportional navigation example of the unit tests (Zarchan): textbook missile at
    /// 900 m/s against a 3 G turning target 6 km head-on, N 4, no lag. Columns t, accel_g, range; the last row is
    /// the closest approach.</item>
    /// <item>flare_timing.csv: EvasionDrill (4 km launch, 150 m/s target breaking at 4 G 1.5 s before impact, one
    /// flare press), the fraction of 200 seeds the target survives (the missile does not end in Hit) against the time
    /// before impact the flares are dropped (0.25 to 2 s every 0.25 s, then to 8 s every 0.5 s), from behind and
    /// head-on, with the break-only fraction for reference.</item>
    /// </list>
    /// </summary>
    public static class WeaponsReport
    {
        private const double G0 = MissileDynamics.G0;
        private static readonly IAtmosphere Atm = new Isa1976();

        public static void Write(string dir)
        {
            Directory.CreateDirectory(dir);
            Save(dir, "missile_straight_3000.csv", Straight(3000.0));
            Save(dir, "missile_straight_9000.csv", Straight(9000.0));
            Save(dir, "missile_turn_20g.csv", Turn(3000.0, 20.0));
            Save(dir, "pn_example.csv", PnExample());
            Save(dir, "flare_timing.csv", FlareTiming());
        }

        private static string Straight(double altitudeM)
        {
            var c = new MissileConfig();
            MissileState s = Launch(c, altitudeM);
            var sb = new StringBuilder("t,x,alt,speed,mach,mass,thrust\n");
            const double dt = 0.01;
            for (int i = 0; ; i++)
            {
                if (i % 10 == 0)
                {
                    double v = s.VelocityNed.Length;
                    Row(sb, s.TimeS, s.PositionNed.X, -s.PositionNed.Z, v, v / Atm.At(-s.PositionNed.Z).SpeedOfSound,
                        s.MassKg, MissileDynamics.Thrust(c, s.TimeS));
                }
                if (s.TimeS >= c.MaxFlightS - 1e-9 || s.VelocityNed.Length < c.MinSpeedMps) break;
                s = MissileDynamics.Step(s, new Vec3(0.0, 0.0, -G0), c, Atm, G0, dt);
            }
            return sb.ToString();
        }

        private static string Turn(double altitudeM, double g)
        {
            var c = new MissileConfig { LagTauS = 0.0 };
            MissileState straight = Launch(c, altitudeM), turn = straight;
            double burnout = c.ThrustTimeS[c.ThrustTimeS.Length - 1];
            var sb = new StringBuilder("t,speed_straight,speed_turn,g_turn\n");
            const double dt = 0.01;
            for (int i = 0; straight.TimeS < 20.0 - 1e-9; i++)
            {
                if (i % 10 == 0)
                {
                    // Achieved lateral G, without the part that holds up the weight.
                    Vec3 lat = turn.LateralAccelNed + new Vec3(0.0, 0.0, G0);
                    Row(sb, straight.TimeS, straight.VelocityNed.Length, turn.VelocityNed.Length,
                        System.Math.Sqrt(lat.X * lat.X + lat.Y * lat.Y) / G0);
                }
                Vec3 up = new Vec3(0.0, 0.0, -G0);
                Vec3 cmd = up;
                if (turn.TimeS >= burnout)
                {
                    Vec3 v = turn.VelocityNed;
                    Vec3 right = new Vec3(-v.Y, v.X, 0.0) / System.Math.Sqrt(v.X * v.X + v.Y * v.Y);
                    cmd = up + right * (g * G0);
                }
                straight = MissileDynamics.Step(straight, up, c, Atm, G0, dt);
                turn = MissileDynamics.Step(turn, cmd, c, Atm, G0, dt);
            }
            return sb.ToString();
        }

        private static string PnExample()
        {
            var c = new MissileConfig
            {
                LaunchMassKg = 60.0, BurnoutMassKg = 60.0, ThrustTimeS = new[] { 0.0, 1.0 }, ThrustN = new[] { 0.0, 0.0 },
                DragMach = new[] { 0.0, 10.0 }, DragCd0 = new[] { 0.0, 0.0 }, InducedDragK = 0.0,
                MaxLiftCoeff = 1e9, MaxG = 1e6, LagTauS = 0.0,
                SeekerGimbalRad = System.Math.PI, SeekerRateRadPerS = 1e6, MinSpeedMps = 0.0, SeekerNoiseRad = 0.0
            };
            var m = new Missile(c, new MissileState
            {
                PositionNed = new Vec3(0, 0, -3000), VelocityNed = new Vec3(900, 0, 0), MassKg = c.LaunchMassKg
            }, true, 1);
            Vec3 tp = new Vec3(6000, 0, -3000), tv = new Vec3(-300, 0, 0);
            var sb = new StringBuilder("t,accel_g,range\n");
            const double dt = 0.001;
            double t = 0.0;
            Row(sb, 0.0, 0.0, (tp - m.State.PositionNed).Length);
            while (m.Status == MissileStatus.Flying && t < 10.0)
            {
                Vec3 before = tp;
                tv = tv + Vec3.Cross(new Vec3(0, 0, 1), tv / tv.Length) * (3.0 * G0) * dt;
                tp = tp + tv * dt;
                m.Step(before, tp, tv, true, Atm, 0.0, dt);
                t += dt;
                double range = (tp - m.State.PositionNed).Length;
                if (m.ClosestM < 50.0 && range > m.ClosestM + 5.0) break;
                if ((int)System.Math.Round(t / dt) % 10 == 0) Row(sb, t, m.State.LateralAccelNed.Length / G0, range);
            }
            Row(sb, t, m.State.LateralAccelNed.Length / G0, m.ClosestM);
            return sb.ToString();
        }

        private static string FlareTiming()
        {
            const int seeds = 200;
            const double breakTgo = 1.5;
            double breakOnly = EvasionDrill.SurvivalFraction(false, breakTgo, -1.0, seeds);
            var sb = new StringBuilder("flare_tgo_s,survive_rear,survive_head,survive_rear_break_only\n");
            for (int k = 1; k <= 20; k++)
            {
                double tgo = k <= 8 ? 0.25 * k : 2.0 + 0.5 * (k - 8);
                Row(sb, tgo, EvasionDrill.SurvivalFraction(false, breakTgo, tgo, seeds),
                    EvasionDrill.SurvivalFraction(true, breakTgo, tgo, seeds), breakOnly);
            }
            return sb.ToString();
        }

        private static MissileState Launch(MissileConfig c, double altitudeM)
        {
            return new MissileState
            {
                PositionNed = new Vec3(0.0, 0.0, -altitudeM), VelocityNed = new Vec3(250.0, 0.0, 0.0),
                MassKg = c.LaunchMassKg
            };
        }

        private static void Row(StringBuilder sb, params double[] values)
        {
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(values[i].ToString("R", CultureInfo.InvariantCulture));
            }
            sb.Append('\n');
        }

        private static void Save(string dir, string name, string csv)
        {
            string path = Path.Combine(dir, name);
            File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(csv));
            System.Console.WriteLine("wrote " + path);
        }
    }
}
