using System;
using System.Text;
using FlightCore.Atmosphere;
using FlightCore.Dynamics;
using FlightCore.Scenarios;
using FlightCore.Session;
using UnityEngine;

namespace FlightSim
{
    /// <summary>
    /// What the manual runner (FlightSimRunner, FlightTest scene) and the autopilot runner (AutopilotRunner,
    /// AutopilotTest scene) share: the session built from the shared AircraftConfig, frame-time stepping
    /// (FlightSession.Advance), CSV recording, the two cameras and placing the aircraft. A derived runner sets the
    /// controls each frame in <see cref="ApplyControls"/> and adds its own lines and key help to the overlay.
    /// Recording is written to Application.persistentDataPath when stopped, on reset and on exit.
    /// </summary>
    public abstract class FlightRunnerBase : MonoBehaviour
    {
        [SerializeField] private Transform aircraft;
        [SerializeField] private Camera chaseCamera;
        [SerializeField] private Camera cockpitCamera;
        [Tooltip("Shared aircraft settings (cg, start condition, SAS gains); the same asset in both scenes")]
        [SerializeField] private AircraftConfig config;

        private readonly CsvRecorder _recorder = new CsvRecorder();

        public FlightSession Session { get; private set; }
        /// <summary>Outputs at the current state with the last applied command (display only).</summary>
        public FlightOutputs Outputs { get; private set; }
        public bool IsRecording { get { return _recorder.IsRecording; } }
        public double RecordedSeconds { get { return _recorder.Seconds; } }
        public string LastSavedPath { get; private set; }
        public bool CockpitView { get; private set; }
        public string StartError { get; private set; }
        /// <summary>The shared aircraft settings (valid once the session has started).</summary>
        protected AircraftConfig Config { get { return config; } }

        /// <summary>Key help line shown at the bottom of the overlay.</summary>
        public abstract string KeyHelp { get; }

        /// <summary>Text after the elevator angle in the overlay (e.g. the pitch trim in the manual scene).</summary>
        public virtual string ElevatorNote { get { return ""; } }

        /// <summary>How dark the overlay draws the screen, 0..1 (the manual scene's pilot G tolerance).</summary>
        public virtual double ScreenDimming { get { return 0.0; } }

        /// <summary>Extra overlay lines for this scene (each ends with a newline).</summary>
        public virtual void AppendStatusLines(StringBuilder sb)
        {
        }

        /// <summary>Called once after the session is built, before the first frame is stepped.</summary>
        protected abstract void OnSessionStarted();

        /// <summary>Called every frame before the simulation is advanced: read input and set Session.Controls.</summary>
        protected abstract void ApplyControls(double dt);

        private void Start()
        {
            try
            {
                if (config == null)
                    throw new InvalidOperationException("no AircraftConfig assigned (the FlightSim menu's scene "
                                                        + "builders create Assets/FlightSim/Config/F16.asset)");
                Session = new FlightSession(FlightDataLoader.LoadF16(), new Isa1976(), config.Xcg, config.StartTasMps,
                                            config.StartAltitudeM, config.SasKAlpha, config.SasKq, config.SasKp,
                                            config.SasKr);
            }
            catch (Exception e)
            {
                StartError = e.Message;
                Debug.LogError(GetType().Name + ": could not start: " + e);
                enabled = false;
                return;
            }
            Session.Recorder = _recorder;
            OnSessionStarted();
            SetCockpitView(false);
            Outputs = Session.Sim.Outputs(Session.Controls);
            PlaceAircraft();
        }

        private void Update()
        {
            if (Session == null) return;
            float dt = Time.deltaTime;
            ApplyControls(dt);
            Session.Advance(dt);
            Outputs = Session.Sim.Outputs();
            PlaceAircraft();
        }

        private void OnDisable()
        {
            StopRecording();
        }

        public void ToggleRecording()
        {
            if (_recorder.IsRecording) StopRecording();
            else
            {
                _recorder.Begin();
                Debug.Log(GetType().Name + ": recording started");
            }
        }

        /// <summary>Back to the trimmed start; a derived runner resets its own state after calling this.</summary>
        public virtual void ResetFlight()
        {
            StopRecording();
            Session.Reset();
        }

        protected void SetCockpitView(bool cockpit)
        {
            CockpitView = cockpit;
            if (chaseCamera != null) chaseCamera.enabled = !cockpit;
            if (cockpitCamera != null) cockpitCamera.enabled = cockpit;
        }

        private void StopRecording()
        {
            if (Session == null || !_recorder.IsRecording) return;
            string csv = _recorder.End(Session);
            try
            {
                LastSavedPath = CsvRecorder.Save(csv, Application.persistentDataPath);
                Debug.Log(GetType().Name + ": recording saved to " + LastSavedPath);
            }
            catch (Exception e)
            {
                LastSavedPath = "save failed: " + e.Message;
                Debug.LogError(GetType().Name + ": could not save the recording: " + e);
            }
        }

        private void PlaceAircraft()
        {
            if (aircraft == null) return;
            AircraftState s = Session.Sim.State;
            aircraft.SetPositionAndRotation(CoordinateBridge.NedToUnity(s.PositionNed),
                                            CoordinateBridge.AttitudeToUnity(s.Attitude));
        }
    }
}
