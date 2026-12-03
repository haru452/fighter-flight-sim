using System.Globalization;
using System.Text;
using FlightCore.Dynamics;

namespace FlightCore.Scenarios
{
    /// <summary>
    /// CSV writer shared by headless and Unity comparisons. SI units, radians, NED/FRD.
    /// Columns: t [s], n e d [m] (NED position), u v w [m/s] (body velocity), p q r [rad/s], phi theta psi [rad],
    /// tas [m/s], mach, alpha beta [rad], nz [g, load factor], thrust [N], throttle [0..1],
    /// elevator aileron rudder [rad], power [0..100], flags [integer bitmask].
    /// flags: 1 = AeroOutOfRange, 2 = AtmosphereOutOfRange, 4 = ControlClamped, 8 = EngineOutOfRange.
    /// Row convention: row k = state at t_k = k*0.01 s plus the command for step k (throttle/elevator/aileron/rudder as
    /// commanded, before clamping); that command is applied by the step that produces row k+1, so the last row's command
    /// is never applied. nz and thrust are evaluated with that same command. flags on row k come from the step that
    /// produced the state (row 0: 0).
    /// Format: InvariantCulture, round-trippable doubles ("R"), "\n" line endings (also after the last row), and t
    /// printed from the integer step count with 2 decimals, so the text does not depend on the machine's culture.
    /// Repeated runs on the same OS give byte-identical files (tested); other OSes / CPUs have not been compared.
    /// </summary>
    public static class CsvLog
    {
        public const string Header = "t,n,e,d,u,v,w,p,q,r,phi,theta,psi,tas,mach,alpha,beta,nz,thrust,throttle,elevator,aileron,rudder,power,flags";

        public static int FlagsMask(FlightFlags f)
        {
            return (f.AeroOutOfRange ? 1 : 0) | (f.AtmosphereOutOfRange ? 2 : 0)
                 | (f.ControlClamped ? 4 : 0) | (f.EngineOutOfRange ? 8 : 0);
        }

        public static void AppendHeader(StringBuilder sb)
        {
            sb.Append(Header).Append('\n');
        }

        /// <param name="step">Integer step index; t = step * Simulation.Dt printed with 2 decimals.</param>
        /// <param name="controls">Commands logged on this row (as commanded, before clamping).</param>
        public static void AppendRow(StringBuilder sb, long step, AircraftState s, FlightOutputs o,
                                     ControlInputs controls, FlightFlags flags)
        {
            // step * 0.01 with 2 decimals, built from integer parts so there is no double rounding.
            sb.Append((step / 100).ToString(CultureInfo.InvariantCulture)).Append('.')
              .Append((step % 100).ToString("00", CultureInfo.InvariantCulture));
            D(sb, s.PositionNed.X); D(sb, s.PositionNed.Y); D(sb, s.PositionNed.Z);
            D(sb, s.VelocityBody.X); D(sb, s.VelocityBody.Y); D(sb, s.VelocityBody.Z);
            D(sb, s.OmegaBody.X); D(sb, s.OmegaBody.Y); D(sb, s.OmegaBody.Z);
            D(sb, o.Phi); D(sb, o.Theta); D(sb, o.Psi);
            D(sb, o.Tas); D(sb, o.Mach); D(sb, o.AlphaRad); D(sb, o.BetaRad);
            D(sb, o.LoadFactorG); D(sb, o.ThrustN);
            D(sb, controls.Throttle); D(sb, controls.ElevatorRad); D(sb, controls.AileronRad); D(sb, controls.RudderRad);
            D(sb, s.PowerLevel);
            sb.Append(',').Append(FlagsMask(flags).ToString(CultureInfo.InvariantCulture)).Append('\n');
        }

        private static void D(StringBuilder sb, double v)
        {
            sb.Append(',').Append(v.ToString("R", CultureInfo.InvariantCulture));
        }
    }
}
