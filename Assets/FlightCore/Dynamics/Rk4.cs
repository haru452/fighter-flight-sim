using FlightCore.Math;

namespace FlightCore.Dynamics
{
    /// <summary>
    /// Classic fourth-order Runge-Kutta on the full state (position, quaternion components, body velocity,
    /// body rates, power level). The quaternion is normalised once, after the final combination.
    /// The returned flags are the logical OR of the four stage evaluations' flags.
    /// </summary>
    public static class Rk4
    {
        public static AircraftState Step(EquationsOfMotion eom, in AircraftState s, in ControlInputs u,
                                         double dt, out FlightFlags flags)
        {
            FlightFlags f1, f2, f3, f4;
            StateDerivative k1 = eom.Evaluate(s, u, out f1);
            AircraftState s2 = Advance(s, k1, 0.5 * dt);
            StateDerivative k2 = eom.Evaluate(s2, u, out f2);
            AircraftState s3 = Advance(s, k2, 0.5 * dt);
            StateDerivative k3 = eom.Evaluate(s3, u, out f3);
            AircraftState s4 = Advance(s, k3, dt);
            StateDerivative k4 = eom.Evaluate(s4, u, out f4);

            double h = dt / 6.0;
            AircraftState r;
            r.PositionNed = s.PositionNed + (k1.PositionNedDot + 2.0 * k2.PositionNedDot + 2.0 * k3.PositionNedDot + k4.PositionNedDot) * h;
            r.VelocityBody = s.VelocityBody + (k1.VelocityBodyDot + 2.0 * k2.VelocityBodyDot + 2.0 * k3.VelocityBodyDot + k4.VelocityBodyDot) * h;
            r.OmegaBody = s.OmegaBody + (k1.OmegaBodyDot + 2.0 * k2.OmegaBodyDot + 2.0 * k3.OmegaBodyDot + k4.OmegaBodyDot) * h;
            r.PowerLevel = s.PowerLevel + (k1.PowerLevelDot + 2.0 * k2.PowerLevelDot + 2.0 * k3.PowerLevelDot + k4.PowerLevelDot) * h;
            Quat q = s.Attitude;
            r.Attitude = new Quat(
                q.W + (k1.AttitudeDot.W + 2.0 * k2.AttitudeDot.W + 2.0 * k3.AttitudeDot.W + k4.AttitudeDot.W) * h,
                q.X + (k1.AttitudeDot.X + 2.0 * k2.AttitudeDot.X + 2.0 * k3.AttitudeDot.X + k4.AttitudeDot.X) * h,
                q.Y + (k1.AttitudeDot.Y + 2.0 * k2.AttitudeDot.Y + 2.0 * k3.AttitudeDot.Y + k4.AttitudeDot.Y) * h,
                q.Z + (k1.AttitudeDot.Z + 2.0 * k2.AttitudeDot.Z + 2.0 * k3.AttitudeDot.Z + k4.AttitudeDot.Z) * h).Normalized();

            flags = new FlightFlags
            {
                AeroOutOfRange = f1.AeroOutOfRange || f2.AeroOutOfRange || f3.AeroOutOfRange || f4.AeroOutOfRange,
                AtmosphereOutOfRange = f1.AtmosphereOutOfRange || f2.AtmosphereOutOfRange || f3.AtmosphereOutOfRange || f4.AtmosphereOutOfRange,
                ControlClamped = f1.ControlClamped || f2.ControlClamped || f3.ControlClamped || f4.ControlClamped,
                EngineOutOfRange = f1.EngineOutOfRange || f2.EngineOutOfRange || f3.EngineOutOfRange || f4.EngineOutOfRange,
            };
            return r;
        }

        // Intermediate stage state s + d * h. The quaternion is left un-normalised on purpose.
        private static AircraftState Advance(in AircraftState s, in StateDerivative d, double h)
        {
            AircraftState r;
            r.PositionNed = s.PositionNed + d.PositionNedDot * h;
            r.VelocityBody = s.VelocityBody + d.VelocityBodyDot * h;
            r.OmegaBody = s.OmegaBody + d.OmegaBodyDot * h;
            r.PowerLevel = s.PowerLevel + d.PowerLevelDot * h;
            r.Attitude = new Quat(s.Attitude.W + d.AttitudeDot.W * h, s.Attitude.X + d.AttitudeDot.X * h,
                                  s.Attitude.Y + d.AttitudeDot.Y * h, s.Attitude.Z + d.AttitudeDot.Z * h);
            return r;
        }
    }
}
