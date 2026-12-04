using System.Text;
using UnityEngine;

namespace FlightSim
{
    /// <summary>
    /// Manual flight (FlightTest scene). Starts trimmed at the AircraftConfig condition; every frame it reads the pilot
    /// (stick shaping, pitch trim, throttle rate) and sets the controls, then the base class steps the core and places
    /// the aircraft. No limiter or auto-level anywhere; the SAS is off at the start unless sasOnAtStart, F toggles it.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class FlightSimRunner : FlightRunnerBase
    {
        /// <summary>Throttle change per second at full throttle-axis deflection.</summary>
        public const double ThrottleRatePerSecond = 0.5;

        [SerializeField] private PilotInput pilot;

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

        [Header("Pilot (human in the cockpit; not used for AI aircraft)")]
        [Tooltip("G the pilot tolerates (about 9 with a G-suit and straining manoeuvre). Above it the screen greys out, "
                 + "blacks out and the pilot loses consciousness (stick neutral) until recovery.")]
        [SerializeField] private double gToleranceG = 9.0;

        private StickShaping _pitchAxis, _rollAxis, _yawAxis;
        private PitchTrim _pitchTrim;
        private double _throttle;
        private GTolerance _gTolerance;

        public GTolerance PilotG { get { return _gTolerance; } }

        public override double ScreenDimming { get { return _gTolerance != null ? _gTolerance.Dimming : 0.0; } }

        public PitchTrim PitchTrim { get { return _pitchTrim; } }
        public PilotInput Pilot { get { return pilot; } }

        public override string KeyHelp
        {
            get { return "W/S pitch  A/D roll  Q/E yaw  Shift/Ctrl throttle  [ ] pitch trim  F SAS  R record  C camera  Backspace reset"; }
        }

        public override string ElevatorNote
        {
            get
            {
                double trimEl = _pitchTrim != null ? _pitchTrim.Apply(Session.TrimControls).ElevatorRad
                                                   : Session.TrimControls.ElevatorRad;
                return "  (trim " + OverlayText.Deg(trimEl) + ",  [ ] to trim)";
            }
        }

        public override void AppendStatusLines(StringBuilder sb)
        {
            if (pilot != null)
                OverlayText.Line(sb, "Stick raw P/R/Y/Thr", OverlayText.Fmt(pilot.Pitch, "F3") + " / "
                                 + OverlayText.Fmt(pilot.Roll, "F3") + " / " + OverlayText.Fmt(pilot.Yaw, "F3") + " / "
                                 + OverlayText.Fmt(pilot.ThrottleRate, "F3"));
            OverlayText.Line(sb, "Devices", DeviceNames());
            if (_gTolerance != null && _gTolerance.Stage != GStage.Normal)
                OverlayText.Line(sb, "Pilot", _gTolerance.Stage.ToString(), true);
        }

        protected override void OnSessionStarted()
        {
            _pitchAxis = new StickShaping(stickRampPerSecond, stickReturnPerSecond, stickExpo, pitchAuthority);
            _rollAxis = new StickShaping(stickRampPerSecond, stickReturnPerSecond, stickExpo, rollAuthority);
            _yawAxis = new StickShaping(stickRampPerSecond, stickReturnPerSecond, stickExpo, yawAuthority);
            _pitchTrim = new PitchTrim(pitchTrimDegPerSecond * System.Math.PI / 180.0);
            Session.Sas.Enabled = sasOnAtStart;
            _throttle = Session.TrimControls.Throttle;
            _gTolerance = new GTolerance(gToleranceG);
        }

        protected override void ApplyControls(double dt)
        {
            if (pilot == null) return;
            if (pilot.ResetPressed) ResetFlight();
            if (pilot.RecordTogglePressed) ToggleRecording();
            if (pilot.CameraSwitchPressed) SetCockpitView(!CockpitView);
            if (pilot.SasTogglePressed) Session.Sas.Enabled = !Session.Sas.Enabled;
            _throttle += pilot.ThrottleRate * ThrottleRatePerSecond * dt;
            _throttle = _throttle < 0.0 ? 0.0 : (_throttle > 1.0 ? 1.0 : _throttle);
            _pitchTrim.Update(pilot.PitchTrim, dt);
            _gTolerance.Update(Outputs.LoadFactorG, dt);
            // Unconscious pilot: the stick goes back to neutral (trim and throttle stay where they were).
            bool awake = _gTolerance.Stage != GStage.GLoc;
            Session.Controls = ControlMapping.Map(_pitchTrim.Apply(Session.TrimControls),
                                                  _pitchAxis.Update(awake ? pilot.Pitch : 0f, dt),
                                                  _rollAxis.Update(awake ? pilot.Roll : 0f, dt),
                                                  _yawAxis.Update(awake ? pilot.Yaw : 0f, dt), _throttle);
        }

        public override void ResetFlight()
        {
            base.ResetFlight();
            _throttle = Session.TrimControls.Throttle;
            _pitchAxis.Reset();
            _rollAxis.Reset();
            _yawAxis.Reset();
            _pitchTrim.Reset();
            _gTolerance.Reset();
        }

        private static string DeviceNames()
        {
            var sb = new StringBuilder();
            foreach (UnityEngine.InputSystem.InputDevice d in UnityEngine.InputSystem.InputSystem.devices)
            {
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(d.displayName ?? d.name);
            }
            return sb.ToString();
        }
    }
}
