using System;
using FlightCore.Atmosphere;
using FlightCore.Dynamics;
using UnityEngine;

namespace FlightSim
{
    /// <summary>
    /// Flies the headless core in the scene. Starts trimmed (ISA, xcg 0.30, 150 m/s, 3000 m); every frame it reads the
    /// pilot, accumulates Time.deltaTime and runs Simulation.Step every Simulation.Dt (at most 10 steps per frame,
    /// see FlightSession), then places the aircraft through CoordinateBridge. No limiter or auto-level anywhere.
    /// Recording (CsvRecorder) is written to Application.persistentDataPath when stopped, on reset and on exit.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class FlightSimRunner : MonoBehaviour
    {
        /// <summary>Throttle change per second at full throttle-axis deflection.</summary>
        public const double ThrottleRatePerSecond = 0.5;

        [SerializeField] private PilotInput pilot;
        [SerializeField] private Transform aircraft;
        [SerializeField] private Camera chaseCamera;
        [SerializeField] private Camera cockpitCamera;
        [SerializeField] private double xcg = 0.30;
        [SerializeField] private double startTasMps = 150.0;
        [SerializeField] private double startAltitudeM = 3000.0;

        private readonly CsvRecorder _recorder = new CsvRecorder();
        private double _throttle;

        public FlightSession Session { get; private set; }
        /// <summary>Outputs at the current state with the last applied command (display only).</summary>
        public FlightOutputs Outputs { get; private set; }
        public bool IsRecording { get { return _recorder.IsRecording; } }
        public double RecordedSeconds { get { return _recorder.Seconds; } }
        public string LastSavedPath { get; private set; }
        public bool CockpitView { get; private set; }
        public string StartError { get; private set; }

        private void Start()
        {
            try
            {
                Session = new FlightSession(FlightDataLoader.LoadF16(), new Isa1976(), xcg, startTasMps, startAltitudeM);
            }
            catch (Exception e)
            {
                StartError = e.Message;
                Debug.LogError("FlightSimRunner: could not start: " + e);
                enabled = false;
                return;
            }
            Session.Recorder = _recorder;
            _throttle = Session.TrimControls.Throttle;
            SetCockpitView(false);
            Outputs = Session.Sim.Outputs(Session.Controls);
            PlaceAircraft();
        }

        private void Update()
        {
            if (Session == null) return;
            float dt = Time.deltaTime;
            if (pilot != null)
            {
                if (pilot.ResetPressed) ResetFlight();
                if (pilot.RecordTogglePressed) ToggleRecording();
                if (pilot.CameraSwitchPressed) SetCockpitView(!CockpitView);
                _throttle += pilot.ThrottleRate * ThrottleRatePerSecond * dt;
                _throttle = _throttle < 0.0 ? 0.0 : (_throttle > 1.0 ? 1.0 : _throttle);
                Session.Controls = ControlMapping.Map(Session.TrimControls, pilot.Pitch, pilot.Roll, pilot.Yaw, _throttle);
            }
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
                Debug.Log("FlightSimRunner: recording started");
            }
        }

        public void ResetFlight()
        {
            StopRecording();
            Session.Reset();
            _throttle = Session.TrimControls.Throttle;
        }

        private void StopRecording()
        {
            if (Session == null || !_recorder.IsRecording) return;
            string csv = _recorder.End(Session);
            try
            {
                LastSavedPath = CsvRecorder.Save(csv, Application.persistentDataPath);
                Debug.Log("FlightSimRunner: recording saved to " + LastSavedPath);
            }
            catch (Exception e)
            {
                LastSavedPath = "save failed: " + e.Message;
                Debug.LogError("FlightSimRunner: could not save the recording: " + e);
            }
        }

        private void SetCockpitView(bool cockpit)
        {
            CockpitView = cockpit;
            if (chaseCamera != null) chaseCamera.enabled = !cockpit;
            if (cockpitCamera != null) cockpitCamera.enabled = cockpit;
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
