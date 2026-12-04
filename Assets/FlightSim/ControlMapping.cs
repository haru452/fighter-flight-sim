using FlightCore.Dynamics;

namespace FlightSim
{
    /// <summary>
    /// Pilot axes to surface commands. Stick axes are -1..1 with + = nose up, right wing down, nose right; neutral
    /// stick holds the trim deflection. Signs follow the core (book convention): a negative elevator pitches the
    /// nose up, a negative aileron rolls right, a negative rudder yaws right. The stick range is mapped onto the
    /// actuator range (trim + stick, limited to the surface limits) so a full stick reaches the stop without
    /// asking for more; this is the cockpit mapping, not a correction of the flight physics.
    /// </summary>
    public static class ControlMapping
    {
        public static ControlInputs Map(ControlInputs trim, double pitch, double roll, double yaw, double throttle)
        {
            ControlInputs u;
            u.ElevatorRad = Clamp(trim.ElevatorRad - Clamp(pitch, -1.0, 1.0) * ControlInputs.MaxElevatorRad,
                                  -ControlInputs.MaxElevatorRad, ControlInputs.MaxElevatorRad);
            u.AileronRad = Clamp(trim.AileronRad - Clamp(roll, -1.0, 1.0) * ControlInputs.MaxAileronRad,
                                 -ControlInputs.MaxAileronRad, ControlInputs.MaxAileronRad);
            u.RudderRad = Clamp(trim.RudderRad - Clamp(yaw, -1.0, 1.0) * ControlInputs.MaxRudderRad,
                                -ControlInputs.MaxRudderRad, ControlInputs.MaxRudderRad);
            u.Throttle = Clamp(throttle, 0.0, 1.0);
            return u;
        }

        private static double Clamp(double v, double lo, double hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }
    }
}
