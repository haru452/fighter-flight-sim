using System;
using FlightCore.Aircraft;
using FlightCore.Atmosphere;
using FlightCore.Control;
using FlightCore.Dynamics;
using FlightCore.Trim;

namespace FlightCore.UnitTests
{
    /// <summary>
    /// Closed-loop test flights: trim at 150 m/s, 3000 m (ISA 1976), then fly with the autopilot and the default SAS
    /// underneath (autopilot output + SAS terms), one autopilot update per Simulation.Dt step.
    /// </summary>
    internal static class AutopilotHarness
    {
        public const double TasMps = 150.0;
        public const double AltitudeM = 3000.0;
        public const double RadToDeg = 180.0 / System.Math.PI;
        private static readonly F16Data Data = StevensLewisCheckCase.LoadData();
        private static readonly IAtmosphere Atm = new Isa1976();

        public static TrimResult Trim(double xcg)
        {
            TrimResult r = TrimSolver.SteadyLevel(SimulationFactory.CreateF16Model(Data, Atm, xcg), TasMps, AltitudeM);
            if (!r.Converged) throw new InvalidOperationException("trim failed, cost " + r.Cost);
            return r;
        }

        public static double Alpha(in AircraftState s)
        {
            return System.Math.Atan2(s.VelocityBody.Z, s.VelocityBody.X);
        }

        public static Autopilot NewAutopilot(TrimResult trim)
        {
            return new Autopilot(new AutopilotGains(), new AutopilotLimits(), trim.Controls);
        }

        /// <summary>Flies for seconds; commandAt(t) gives the command at each step. Returns the simulation.</summary>
        public static Simulation Fly(double xcg, Func<double, AutopilotCommand> commandAt, double seconds,
                                     Action<Simulation, Autopilot> eachStep = null, Autopilot ap = null)
        {
            TrimResult trim = Trim(xcg);
            Simulation sim = SimulationFactory.CreateF16(Data, Atm, xcg, trim.State);
            if (ap == null) ap = NewAutopilot(trim);
            var sas = new SimpleSas(SimpleSas.DefaultKAlpha, SimpleSas.DefaultKq, SimpleSas.DefaultKp, SimpleSas.DefaultKr)
            {
                AlphaRefRad = Alpha(trim.State)
            };
            int n = (int)System.Math.Round(seconds / Simulation.Dt);
            for (int i = 0; i < n; i++)
            {
                ControlInputs u = ap.Update(commandAt(sim.Time), sim.State, sim.Outputs(), Simulation.Dt);
                sim.Step(sas.Apply(u, sim.State));
                eachStep?.Invoke(sim, ap);
            }
            return sim;
        }
    }
}
