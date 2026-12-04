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
        [Tooltip("Shared aircraft settings (cg, start condition, SAS gains); the same asset as the autopilot scene")]
        [SerializeField] private AircraftConfig config;

        [Header("Stick feel (cockpit side only; see StickShaping)")]
        [Tooltip("Stick travel per second while a key/axis is pushed outward (2 = full in 0.5 s)")]
        [SerializeField] private double stickRampPerSecond = 2.0;
        [Tooltip("Stick travel per second back toward centre")]
        [SerializeField] private double stickReturnPerSecond = 4.0;
        [Tooltip("0 = linear, 1 = cubic: higher gives finer control near centre")]
        [SerializeField, Range(0f, 1f)] private float stickExpo = 0.5f;
        [SerializeField, Range(0f, 1f)] private float pitchAuthority = 0.5f;
        [SerializeField, Range(0f, 1f)] private float rollAuthority = 0.6f;
        [SerializeField, Range(0f, 1f)] private float yawAuthority = 0.4f;

        [Tooltip("Pitch trim speed while the trim key is held, deg/s")]
        [SerializeField] private double pitchTrimDegPerSecond = 0.5;
        [Tooltip("Stability augmentation (alpha + rate feedback) on at the start; F toggles it in flight")]
        [SerializeField] private bool sasOnAtStart = false;

        private StickShaping _pitchAxis, _rollAxis, _yawAxis;
        private PitchTrim _pitchTrim;
        public PitchTrim PitchTrim { get { return _pitchTrim; } }

        private readonly CsvRecorder _recorder = new CsvRecorder();
        private double _throttle;

        public FlightSession Session { get; private set; }
        public PilotInput Pilot { get { return pilot; } }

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
                if (config == null)
                    throw new InvalidOperationException("no AircraftConfig assigned (FlightSim > Build FlightTest Scene "
                                                        + "creates Assets/FlightSim/Config/F16.asset)");
                Session = new FlightSession(FlightDataLoader.LoadF16(), new Isa1976(), config.Xcg, config.StartTasMps,
                                            config.StartAltitudeM, config.SasKAlpha, config.SasKq, config.SasKp,
                                            config.SasKr);
            }
            catch (Exception e)
            {
                StartError = e.Message;
                Debug.LogError("FlightSimRunner: could not start: " + e);
                enabled = false;
                return;
            }
            _pitchAxis = new StickShaping(stickRampPerSecond, stickReturnPerSecond, stickExpo, pitchAuthority);
            _rollAxis = new StickShaping(stickRampPerSecond, stickReturnPerSecond, stickExpo, rollAuthority);
            _yawAxis = new StickShaping(stickRampPerSecond, stickReturnPerSecond, stickExpo, yawAuthority);
            _pitchTrim = new PitchTrim(pitchTrimDegPerSecond * System.Math.PI / 180.0);
            Session.Recorder = _recorder;
            Session.Sas.Enabled = sasOnAtStart;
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
                if (pilot.SasTogglePressed) Session.Sas.Enabled = !Session.Sas.Enabled;
                _throttle += pilot.ThrottleRate * ThrottleRatePerSecond * dt;
                _throttle = _throttle < 0.0 ? 0.0 : (_throttle > 1.0 ? 1.0 : _throttle);
                _pitchTrim.Update(pilot.PitchTrim, dt);
                Session.Controls = ControlMapping.Map(_pitchTrim.Apply(Session.TrimControls), _pitchAxis.Update(pilot.Pitch, dt),
                                                      _rollAxis.Update(pilot.Roll, dt), _yawAxis.Update(pilot.Yaw, dt),
                                                      _throttle);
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
            _pitchAxis.Reset();
            _rollAxis.Reset();
            _yawAxis.Reset();
            _pitchTrim.Reset();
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
