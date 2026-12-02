using FlightCore.Atmosphere;

namespace FlightCore.Dynamics
{
    public interface IForceModel
    {
        ForceMoment Compute(in AircraftState s, in ControlInputs u, in AirData air, ref FlightFlags flags);
    }
}
