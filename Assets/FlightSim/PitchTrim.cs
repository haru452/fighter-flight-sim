using FlightCore.Dynamics;

namespace FlightSim
{
    /// <summary>
    /// The pilot's pitch trim: moves the elevator angle that a neutral stick holds. The start trim only fits
    /// 150 m/s at 3,000 m; after a dive (faster, lower) it holds too much nose-up elevator and the aircraft climbs by
    /// itself, as a real aircraft does. The pilot trims that out by hand. Input + = nose up, at
    /// <c>ratePerSecondRad</c> per second while held. Nothing is automatic; automatic trim (a G-command control law)
    /// is planned for later as an explicit, switchable control system.
    /// </summary>
    public sealed class PitchTrim
    {
        private readonly double _ratePerSecondRad;

        public PitchTrim(double ratePerSecondRad)
        {
            _ratePerSecondRad = ratePerSecondRad;
        }

        /// <summary>Offset added to the start trim elevator (rad). Negative = more nose up (core convention).</summary>
        public double OffsetRad { get; private set; }

        public void Update(double noseUpInput, double dt)
        {
            double x = noseUpInput < -1.0 ? -1.0 : (noseUpInput > 1.0 ? 1.0 : noseUpInput);
            double next = OffsetRad - x * _ratePerSecondRad * dt;
            // Keep the offset within twice the surface range so it cannot wind up far beyond the stop.
            double lim = 2.0 * ControlInputs.MaxElevatorRad;
            OffsetRad = next < -lim ? -lim : (next > lim ? lim : next);
        }

        /// <summary>The start trim with the pilot's elevator offset applied, limited to the elevator range.</summary>
        public ControlInputs Apply(ControlInputs startTrim)
        {
            ControlInputs u = startTrim;
            double e = startTrim.ElevatorRad + OffsetRad;
            double max = ControlInputs.MaxElevatorRad;
            u.ElevatorRad = e < -max ? -max : (e > max ? max : e);
            return u;
        }

        public void Reset()
        {
            OffsetRad = 0.0;
        }
    }
}
