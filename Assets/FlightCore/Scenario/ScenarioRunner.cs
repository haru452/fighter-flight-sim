using System;
using System.Text;
using FlightCore.Aircraft;
using FlightCore.Atmosphere;
using FlightCore.Dynamics;
using FlightCore.Trim;

namespace FlightCore.Scenarios
{
    /// <summary>Trims at the scenario condition, applies the step-wise input deltas and logs a CSV.</summary>
    public static class ScenarioRunner
    {
        /// <summary>
        /// Row k (k = 0..N, N = round(durationS / Dt)) is the state at t = k*Dt together with the command for step k
        /// (trim controls plus the deltas in force at t_k); that command is then applied by Step k.
        /// Flags on row 0 are empty; row k holds the flags of the step that produced the state.
        /// Throws InvalidOperationException if the trim does not converge (scenario error, not physics).
        /// </summary>
        public static string RunToCsv(Scenario sc, F16Data data)
        {
            IAtmosphere atm = sc.Atmosphere == "stevensLewis" ? (IAtmosphere)new StevensLewisAtmosphere() : new Isa1976();
            MassProperties mass = MassProperties.F16(sc.Xcg);
            var eom = new EquationsOfMotion(mass, atm, new F16Aero(data, mass), new F16Engine(data));
            TrimResult trim = TrimSolver.SteadyLevel(eom, sc.TrimTasMps, sc.TrimAltitudeM);
            if (!trim.Converged)
                throw new InvalidOperationException("trim did not converge at " + sc.TrimTasMps + " m/s, "
                    + sc.TrimAltitudeM + " m, xcg " + sc.Xcg + " (cost " + trim.Cost + ")");

            var sim = new Simulation(eom, trim.State);
            long steps = (long)System.Math.Round(sc.DurationS / Simulation.Dt);
            var sb = new StringBuilder(256 * (int)(steps + 2));
            CsvLog.AppendHeader(sb);

            int next = 0; // next input entry to apply
            double dEl = 0.0, dAil = 0.0, dRud = 0.0, dThr = 0.0; // deg, deg, deg, 0..1
            FlightFlags flags = new FlightFlags();
            for (long k = 0; k <= steps; k++)
            {
                double t = k * Simulation.Dt;
                while (next < sc.Inputs.Count && sc.Inputs[next].T <= t + 1e-9)
                {
                    ScenarioInput e = sc.Inputs[next++];
                    if (e.ElevatorDeg.HasValue) dEl = e.ElevatorDeg.Value;
                    if (e.AileronDeg.HasValue) dAil = e.AileronDeg.Value;
                    if (e.RudderDeg.HasValue) dRud = e.RudderDeg.Value;
                    if (e.Throttle.HasValue) dThr = e.Throttle.Value;
                }
                ControlInputs u = trim.Controls;
                u.Throttle += dThr;
                u.ElevatorRad += dEl * Units.DegToRad;
                u.AileronRad += dAil * Units.DegToRad;
                u.RudderRad += dRud * Units.DegToRad;

                CsvLog.AppendRow(sb, k, sim.State, sim.Outputs(u), u, k == 0 ? new FlightFlags() : flags);
                if (k < steps)
                {
                    sim.Step(u);
                    flags = sim.Flags;
                }
            }
            return sb.ToString();
        }
    }
}
