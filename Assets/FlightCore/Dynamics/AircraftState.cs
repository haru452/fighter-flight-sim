using FlightCore.Math;

namespace FlightCore.Dynamics
{
    /// <summary>Rigid-body state. NED earth axes, FRD body axes, SI, radians.</summary>
    public struct AircraftState
    {
        public Vec3 PositionNed;    // m
        public Quat Attitude;       // body to earth
        public Vec3 VelocityBody;   // u, v, w in m/s
        public Vec3 OmegaBody;      // p, q, r in rad/s
        public double PowerLevel;   // 0..100, as in the book
    }
}
