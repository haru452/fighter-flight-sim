namespace FlightCore.Dynamics
{
    /// <summary>Out-of-validity markers; set instead of throwing or returning NaN.</summary>
    public struct FlightFlags
    {
        public bool AeroOutOfRange;
        public bool AtmosphereOutOfRange;
    }
}
