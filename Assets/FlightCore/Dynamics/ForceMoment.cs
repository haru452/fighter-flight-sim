using FlightCore.Math;

namespace FlightCore.Dynamics
{
    /// <summary>Force [N] and moment [N m] in body FRD axes.</summary>
    public struct ForceMoment
    {
        public Vec3 Force;
        public Vec3 Moment;
    }
}
