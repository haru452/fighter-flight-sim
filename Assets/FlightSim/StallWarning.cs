using FlightCore;

namespace FlightSim
{
    /// <summary>
    /// Stall warning for the HUD. On when alpha goes past <c>stallAlphaDeg</c>, off again only when alpha drops below
    /// <c>recoverAlphaDeg</c>, so it does not flicker at the edge. In the Stevens &amp; Lewis F-16 tables the lift
    /// coefficient (CL = -Cz cos a + Cx sin a, elevator 0) peaks at about 37 deg (1.83 at 35-40 deg), which is the
    /// default stall angle. Display only; the aerodynamics do not use this.
    /// </summary>
    public sealed class StallWarning
    {
        private readonly double _stallRad;
        private readonly double _recoverRad;

        public StallWarning(double stallAlphaDeg, double recoverAlphaDeg)
        {
            _stallRad = stallAlphaDeg * Units.DegToRad;
            _recoverRad = recoverAlphaDeg * Units.DegToRad;
        }

        public bool IsStalled { get; private set; }

        public void Update(double alphaRad)
        {
            if (alphaRad > _stallRad) IsStalled = true;
            else if (alphaRad < _recoverRad) IsStalled = false;
        }
    }
}
