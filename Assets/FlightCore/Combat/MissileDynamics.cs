using FlightCore.Atmosphere;
using FlightCore.Math;

namespace FlightCore.Combat
{
    /// <summary>State of a point-mass (3-DOF) missile. The body is taken to point along the velocity.</summary>
    public struct MissileState
    {
        public Vec3 PositionNed;
        public Vec3 VelocityNed;
        /// <summary>Achieved lateral acceleration (after the flight-control lag), perpendicular to the velocity.</summary>
        public Vec3 LateralAccelNed;
        public double MassKg;
        public double TimeS;
    }

    /// <summary>
    /// 3-DOF missile physics: thrust along the velocity, zero-lift drag from the Mach table plus induced drag from the
    /// lift that the lateral acceleration needs (CL = m a / (q S), Cd_i = K CL^2), and gravity. The lateral
    /// acceleration is the command made perpendicular to the velocity, limited by min(q S CLmax / m, MaxG g0), then
    /// passed through a first-order lag. Integrated with a semi-implicit Euler step (velocity first, then position
    /// with the mean velocity), adequate at 0.01 s for a point mass; the tests check the physical trends.
    /// </summary>
    public static class MissileDynamics
    {
        public const double G0 = 9.80665;

        public static double Thrust(MissileConfig c, double t)
        {
            double[] ts = c.ThrustTimeS, f = c.ThrustN;
            if (t < ts[0] || t > ts[ts.Length - 1]) return 0.0;
            for (int i = 1; i < ts.Length; i++)
            {
                if (t <= ts[i])
                {
                    double span = ts[i] - ts[i - 1];
                    if (span <= 0.0) continue;
                    return f[i - 1] + (f[i] - f[i - 1]) * (t - ts[i - 1]) / span;
                }
            }
            return 0.0;
        }

        /// <summary>Mass falls in proportion to the impulse delivered so far.</summary>
        public static double Mass(MissileConfig c, double t)
        {
            double total = Impulse(c, double.MaxValue);
            double frac = total > 0.0 ? Impulse(c, t) / total : 1.0;
            return c.LaunchMassKg - (c.LaunchMassKg - c.BurnoutMassKg) * frac;
        }

        public static double ZeroLiftDrag(MissileConfig c, double mach)
        {
            double[] m = c.DragMach, cd = c.DragCd0;
            if (mach <= m[0]) return cd[0];
            for (int i = 1; i < m.Length; i++)
                if (mach <= m[i]) return cd[i - 1] + (cd[i] - cd[i - 1]) * (mach - m[i - 1]) / (m[i] - m[i - 1]);
            return cd[cd.Length - 1];
        }

        public static double MaxLateralAccel(in MissileState s, MissileConfig c, IAtmosphere atm)
        {
            AirData air = atm.At(-s.PositionNed.Z);
            double v = s.VelocityNed.Length;
            double aero = 0.5 * air.Density * v * v * c.ReferenceAreaM2 * c.MaxLiftCoeff / s.MassKg;
            double structural = c.MaxG * G0;
            return aero < structural ? aero : structural;
        }

        public static MissileState Step(in MissileState s, Vec3 lateralAccelCmdNed, MissileConfig c, IAtmosphere atm,
                                        double gravity, double dt)
        {
            double v = s.VelocityNed.Length;
            Vec3 dir = v > 1e-9 ? s.VelocityNed / v : new Vec3(1.0, 0.0, 0.0);

            // Command: perpendicular to the velocity, limited, then lagged.
            Vec3 cmd = lateralAccelCmdNed - dir * Vec3.Dot(lateralAccelCmdNed, dir);
            double max = MaxLateralAccel(s, c, atm);
            double cmdMag = cmd.Length;
            if (cmdMag > max) cmd = cmd * (max / cmdMag);
            Vec3 lat = s.LateralAccelNed - dir * Vec3.Dot(s.LateralAccelNed, dir);
            lat = c.LagTauS > 0.0 ? lat + (cmd - lat) * (1.0 - System.Math.Exp(-dt / c.LagTauS)) : cmd;

            AirData air = atm.At(-s.PositionNed.Z);
            double q = 0.5 * air.Density * v * v;
            double mach = air.SpeedOfSound > 0.0 ? v / air.SpeedOfSound : 0.0;
            double cl = q > 1e-9 ? s.MassKg * lat.Length / (q * c.ReferenceAreaM2) : 0.0;
            double drag = q * c.ReferenceAreaM2 * (ZeroLiftDrag(c, mach) + c.InducedDragK * cl * cl);
            double axial = (Thrust(c, s.TimeS) - drag) / s.MassKg;

            Vec3 accel = dir * axial + lat + new Vec3(0.0, 0.0, gravity);
            MissileState n = s;
            n.VelocityNed = s.VelocityNed + accel * dt;
            n.PositionNed = s.PositionNed + (s.VelocityNed + n.VelocityNed) * (0.5 * dt);
            n.LateralAccelNed = lat;
            n.TimeS = s.TimeS + dt;
            n.MassKg = Mass(c, n.TimeS);
            return n;
        }

        // Impulse delivered from 0 to t (trapezoid over the piecewise-linear table).
        private static double Impulse(MissileConfig c, double t)
        {
            double[] ts = c.ThrustTimeS, f = c.ThrustN;
            double sum = 0.0;
            for (int i = 1; i < ts.Length; i++)
            {
                double a = ts[i - 1], b = ts[i];
                if (b <= a || t <= a) continue;
                double hi = t < b ? t : b;
                double fa = f[i - 1], fb = f[i - 1] + (f[i] - f[i - 1]) * (hi - a) / (b - a);
                sum += 0.5 * (fa + fb) * (hi - a);
            }
            return sum;
        }
    }
}
