using FlightCore.Aircraft;
using FlightCore.Atmosphere;
using FlightCore.Dynamics;
using FlightCore.Trim;

namespace FlightSim
{
    /// <summary>
    /// UnityEngine-free driver of one simulated F-16: trims at the start condition, then turns frame times into
    /// fixed Simulation.Dt steps (at most MaxStepsPerFrame per frame; time beyond that is dropped so a slow frame
    /// slows the simulation down instead of piling up work). Controls are applied as given (no limiter, no
    /// auto-level); the optional recorder logs one CSV row before every step.
    /// </summary>
    public sealed class FlightSession
    {
        public const int MaxStepsPerFrame = 10;

        private readonly F16Data _data;
        private readonly IAtmosphere _atm;
        private readonly double _xcg;
        private double _accumulated;

        public FlightSession(F16Data data, IAtmosphere atm, double xcg, double tasMps, double altitudeM)
        {
            _data = data;
            _atm = atm;
            _xcg = xcg;
            MassProperties mass = MassProperties.F16(xcg);
            var eom = new EquationsOfMotion(mass, atm, new F16Aero(data, mass), new F16Engine(data));
            Trim = TrimSolver.SteadyLevel(eom, tasMps, altitudeM);
            if (!Trim.Converged)
                throw new System.InvalidOperationException("trim did not converge at " + tasMps + " m/s, " + altitudeM
                                                           + " m, xcg " + xcg + " (cost " + Trim.Cost + ")");
            Reset();
        }

        public TrimResult Trim { get; private set; }
        public ControlInputs TrimControls { get { return Trim.Controls; } }
        public Simulation Sim { get; private set; }
        /// <summary>Command applied by the following steps (as commanded; the core clamps and flags it).</summary>
        public ControlInputs Controls { get; set; }
        /// <summary>Steps taken since the start (or the last Reset).</summary>
        public long StepCount { get; private set; }
        public CsvRecorder Recorder { get; set; }

        /// <summary>Back to the trimmed start state with the trim controls.</summary>
        public void Reset()
        {
            Sim = SimulationFactory.CreateF16(_data, _atm, _xcg, Trim.State);
            Controls = Trim.Controls;
            StepCount = 0;
            _accumulated = 0.0;
        }

        /// <summary>Adds the frame time and runs the due steps (max MaxStepsPerFrame). Returns the steps taken.</summary>
        public int Advance(double deltaTime)
        {
            if (deltaTime > 0.0) _accumulated += deltaTime;
            int n = 0;
            while (_accumulated >= Simulation.Dt - 1e-9 && n < MaxStepsPerFrame)
            {
                StepOnce();
                _accumulated -= Simulation.Dt;
                n++;
            }
            if (n == MaxStepsPerFrame && _accumulated >= Simulation.Dt - 1e-9) _accumulated = 0.0; // drop the backlog
            return n;
        }

        private void StepOnce()
        {
            ControlInputs u = Controls;
            if (Recorder != null && Recorder.IsRecording) Recorder.Record(Sim, u);
            Sim.Step(u);
            StepCount++;
        }
    }
}
