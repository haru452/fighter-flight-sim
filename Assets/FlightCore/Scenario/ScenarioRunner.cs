using System;
using System.Globalization;
using System.Text;
using FlightCore.Aircraft;
using FlightCore.Atmosphere;
using FlightCore.Control;
using FlightCore.Dynamics;
using FlightCore.Trim;

namespace FlightCore.Scenarios
{
    /// <summary>Trims at the scenario condition, applies the step-wise input deltas and logs a CSV.</summary>
    public static class ScenarioRunner
    {
        /// <summary>Steady level trim at the scenario condition (atmosphere, xcg, speed, altitude); never throws on non-convergence.</summary>
        public static TrimResult Trim(Scenario sc, F16Data data)
        {
            return TrimSolver.SteadyLevel(BuildModel(sc, data), sc.TrimTasMps, sc.TrimAltitudeM);
        }

        /// <summary>
        /// One-line JSON {"alphaRad","elevatorRad","throttle","cost","converged"} (InvariantCulture, round-trip "R").
        /// Used by the CLI's --trim-only for the JSBSim cross-check.
        /// </summary>
        public static string TrimJson(TrimResult r)
        {
            var ci = CultureInfo.InvariantCulture;
            double alpha = System.Math.Atan2(r.State.VelocityBody.Z, r.State.VelocityBody.X);
            return "{\"alphaRad\":" + alpha.ToString("R", ci)
                + ",\"elevatorRad\":" + r.Controls.ElevatorRad.ToString("R", ci)
                + ",\"throttle\":" + r.Controls.Throttle.ToString("R", ci)
                + ",\"cost\":" + r.Cost.ToString("R", ci)
                + ",\"converged\":" + (r.Converged ? "true" : "false") + "}";
        }

        private static EquationsOfMotion BuildModel(Scenario sc, F16Data data)
        {
            return SimulationFactory.CreateF16Model(data, AtmosphereFactory.FromName(sc.Atmosphere), sc.Xcg);
        }

        /// <summary>
        /// Row k (k = 0..N, N = round(durationS / Dt)) is the state at t = k*Dt together with the command for step k
        /// (trim controls plus the deltas in force at t_k); that command is then applied by Step k.
        /// Flags on row 0 are empty; row k holds the flags of the step that produced the state.
        /// Throws InvalidOperationException if the trim does not converge (scenario error, not physics).
        /// </summary>
        public static string RunToCsv(Scenario sc, F16Data data)
        {
            EquationsOfMotion eom = BuildModel(sc, data);
            TrimResult trim = TrimSolver.SteadyLevel(eom, sc.TrimTasMps, sc.TrimAltitudeM);
            if (!trim.Converged)
                throw new InvalidOperationException("trim did not converge at " + sc.TrimTasMps + " m/s, "
                    + sc.TrimAltitudeM + " m, xcg " + sc.Xcg + " (cost " + trim.Cost + ")");

            var sim = new Simulation(eom, trim.State);
            long steps = (long)System.Math.Round(sc.DurationS / Simulation.Dt);
            if (sc.Autopilot.Count > 0) return RunAutopilot(sc, trim, sim, steps);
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

        /// <summary>
        /// Autopilot run: each step the autopilot (default gains and limits) turns the current command into controls,
        /// the SAS adds its terms when the scenario asks for it, and the result is applied and logged. The command
        /// starts as holding the trimmed heading, altitude and speed. Same row convention as the manual runs.
        /// </summary>
        private static string RunAutopilot(Scenario sc, TrimResult trim, Simulation sim, long steps)
        {
            var ap = new Autopilot(new AutopilotGains(), new AutopilotLimits(), trim.Controls);
            double alphaTrim = System.Math.Atan2(trim.State.VelocityBody.Z, trim.State.VelocityBody.X);
            var sas = new SimpleSas(SimpleSas.DefaultKAlpha, SimpleSas.DefaultKq, SimpleSas.DefaultKp, SimpleSas.DefaultKr)
            {
                Enabled = sc.Sas, AlphaRefRad = alphaTrim
            };
            AutopilotCommand cmd = AutopilotCommand.Hold(trim.State.Attitude.ToEuler().psi, sc.TrimAltitudeM, sc.TrimTasMps);
            cmd.Nz = 1.0;
            var sb = new StringBuilder(320 * (int)(steps + 2));
            CsvLog.AppendAutopilotHeader(sb);

            int next = 0;
            ControlInputs last = trim.Controls; // outputs before the first step are evaluated with the trim controls
            FlightFlags flags = new FlightFlags();
            for (long k = 0; k <= steps; k++)
            {
                double t = k * Simulation.Dt;
                while (next < sc.Autopilot.Count && sc.Autopilot[next].T <= t + 1e-9)
                    Apply(sc.Autopilot[next++], ref cmd);
                ControlInputs u = sas.Apply(ap.Update(cmd, sim.State, sim.Outputs(last), Simulation.Dt), sim.State);
                CsvLog.AppendAutopilotRow(sb, k, sim.State, sim.Outputs(u), u, k == 0 ? new FlightFlags() : flags,
                                          cmd, ap.Status);
                if (k < steps)
                {
                    sim.Step(u);
                    flags = sim.Flags;
                    last = u;
                }
            }
            return sb.ToString();
        }

        private static void Apply(ScenarioAutopilot e, ref AutopilotCommand cmd)
        {
            if (e.HeadingDeg.HasValue || e.AltitudeM.HasValue) cmd.Mode = AutopilotMode.Outer;
            if (e.Nz.HasValue || e.BankDeg.HasValue) cmd.Mode = AutopilotMode.Inner;
            if (e.HeadingDeg.HasValue) cmd.HeadingRad = e.HeadingDeg.Value * Units.DegToRad;
            if (e.AltitudeM.HasValue) cmd.AltitudeM = e.AltitudeM.Value;
            if (e.TasMps.HasValue) cmd.TasMps = e.TasMps.Value;
            if (e.Nz.HasValue) cmd.Nz = e.Nz.Value;
            if (e.BankDeg.HasValue) cmd.BankRad = e.BankDeg.Value * Units.DegToRad;
        }
    }
}
