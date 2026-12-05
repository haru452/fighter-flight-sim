using FlightCore.Aircraft;
using FlightCore.Atmosphere;
using FlightCore.Control;
using FlightCore.Dynamics;
using FlightCore.Math;
using FlightCore.Scenarios;
using FlightCore.Trim;

namespace FlightCore.Session
{
    /// <summary>
    /// UnityEngine-free driver of one simulated F-16: trims at the start condition, then turns frame times into
    /// fixed Simulation.Dt steps (at most MaxStepsPerFrame per frame; time beyond that is dropped so a slow frame
    /// slows the simulation down instead of piling up work). Controls are applied as given (no limiter, no
    /// auto-level), except that the stability augmentation (<see cref="Sas"/>, off by default) adds its terms at
    /// every step; the optional recorder logs one CSV row, with the command actually applied, before every step.
    /// </summary>
    public sealed class FlightSession
    {
        public const int MaxStepsPerFrame = 10;

        private readonly F16Data _data;
        private readonly IAtmosphere _atm;
        private readonly double _xcg;
        private double _accumulated;
        private ControlInputs _lastApplied; // the command of the last step (the outputs the autopilot reads use it)

        public FlightSession(F16Data data, IAtmosphere atm, double xcg, double tasMps, double altitudeM)
            : this(data, atm, xcg, tasMps, altitudeM,
                   SimpleSas.DefaultKAlpha, SimpleSas.DefaultKq, SimpleSas.DefaultKp, SimpleSas.DefaultKr)
        {
        }

        /// <summary>Same, with the SAS gains given (e.g. from an AircraftConfig asset).</summary>
        public FlightSession(F16Data data, IAtmosphere atm, double xcg, double tasMps, double altitudeM,
                             double sasKAlpha, double sasKq, double sasKp, double sasKr)
        {
            _data = data;
            _atm = atm;
            _xcg = xcg;
            // Same factory as Reset(): the trimmed model and the flown model are built identically.
            Trim = TrimSolver.SteadyLevel(SimulationFactory.CreateF16Model(data, atm, xcg), tasMps, altitudeM);
            if (!Trim.Converged)
                throw new System.InvalidOperationException("trim did not converge at " + tasMps + " m/s, " + altitudeM
                                                           + " m, xcg " + xcg + " (cost " + Trim.Cost + ")");
            Sas = new SimpleSas(sasKAlpha, sasKq, sasKp, sasKr)
            {
                Enabled = false,
                AlphaRefRad = System.Math.Atan2(Trim.State.VelocityBody.Z, Trim.State.VelocityBody.X)
            };
            Reset();
        }

        /// <summary>
        /// Autopilot, or null for manual flight. When set, every step it replaces <see cref="Controls"/> with its own
        /// command for <see cref="Command"/> (the SAS then adds its terms as usual).
        /// </summary>
        public Autopilot Autopilot { get; set; }
        /// <summary>What the autopilot is asked to do (used only when <see cref="Autopilot"/> is set).</summary>
        public AutopilotCommand Command { get; set; }

        /// <summary>Stability augmentation, applied at every step on top of <see cref="Controls"/>. Off by default.</summary>
        public SimpleSas Sas { get; }

        public TrimResult Trim { get; private set; }
        public ControlInputs TrimControls { get { return Trim.Controls; } }
        public Simulation Sim { get; private set; }
        /// <summary>Pilot command for the following steps (the SAS, if on, adds to it; the core clamps and flags it).</summary>
        public ControlInputs Controls { get; set; }
        /// <summary>Steps taken since the start (or the last Reset).</summary>
        public long StepCount { get; private set; }
        public CsvRecorder Recorder { get; set; }
        /// <summary>Raised after every fixed step (things that move with this aircraft, such as weapons, step here).</summary>
        public event System.Action Stepped;

        /// <summary>Back to the trimmed start state with the trim controls.</summary>
        public void Reset()
        {
            Sim = SimulationFactory.CreateF16(_data, _atm, _xcg, Trim.State);
            Controls = Trim.Controls;
            _lastApplied = Trim.Controls;
            if (Autopilot != null) Autopilot.Reset(Trim.Controls);
            StepCount = 0;
            _accumulated = 0.0;
        }

        /// <summary>
        /// Like <see cref="Reset"/>, but the trimmed state is put at the given position and turned to the given heading
        /// (psi, from north, clockwise). The trim was found at the start altitude; elsewhere it is only close.
        /// </summary>
        public void Restart(Vec3 positionNed, double headingRad)
        {
            Reset();
            AircraftState s = Trim.State;
            s.PositionNed = positionNed;
            // Turn about the earth's down axis: the yaw rotation applied after the trim attitude.
            double psi0 = Sim.Outputs(Trim.Controls).Psi;
            s.Attitude = (Quat.FromEuler(0.0, 0.0, headingRad - psi0) * s.Attitude).Normalized();
            Sim = SimulationFactory.CreateF16(_data, _atm, _xcg, s);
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
            if (Autopilot != null)
                Controls = Autopilot.Update(Command, Sim.State, Sim.Outputs(_lastApplied), Simulation.Dt);
            ControlInputs u = Sas.Apply(Controls, Sim.State);
            _lastApplied = u;
            if (Recorder != null && Recorder.IsRecording) Recorder.Record(Sim, u);
            Sim.Step(u);
            StepCount++;
            Stepped?.Invoke();
        }
    }
}
