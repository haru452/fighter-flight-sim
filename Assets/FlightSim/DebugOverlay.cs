using System.Text;
using FlightCore;
using FlightCore.Dynamics;
using FlightCore.Math;
using UnityEngine;

namespace FlightSim
{
    /// <summary>
    /// IMGUI read-out of the core's outputs: TAS, CAS, Mach, altitude, alpha, beta, G, thrust, throttle, surfaces,
    /// attitude and the out-of-range flags (red). Display only; nothing here feeds back into the simulation.
    /// </summary>
    public class DebugOverlay : MonoBehaviour
    {
        private const double MpsToKt = 1.0 / 0.514444;
        private const double MToFt = 1.0 / 0.3048;
        private const double RadToDeg = 1.0 / Units.DegToRad;

        [SerializeField] private FlightSimRunner runner;
        [SerializeField] private int fontSize = 16;
        [Tooltip("STALL shows above this alpha [deg]. 37 = peak lift of the F-16 tables.")]
        [SerializeField] private float stallAlphaDeg = 37f;
        [Tooltip("STALL goes away below this alpha [deg].")]
        [SerializeField] private float stallRecoverAlphaDeg = 35f;
        [Tooltip("LOW SPEED shows below this CAS [kt]. 140 = about 1.3 x the 1 G stall speed (105 kt).")]
        [SerializeField] private float lowSpeedCasKt = 140f;
        [Tooltip("LOW SPEED goes away above this CAS [kt].")]
        [SerializeField] private float lowSpeedClearCasKt = 150f;

        private readonly StringBuilder _sb = new StringBuilder(1024);
        private GUIStyle _style;
        private GUIStyle _alert;
        private GUIStyle _hud;
        private GUIStyle _hudSmall;
        private GUIStyle _stall;
        private StallWarning _stallWarning;
        private GUIStyle _caution;
        private LowSpeedWarning _lowSpeedWarning;

        private void OnGUI()
        {
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { fontSize = fontSize, richText = true };
                _style.normal.textColor = Color.white;
                _alert = new GUIStyle(_style) { fontStyle = FontStyle.Bold, fontSize = fontSize + 4 };
                _alert.normal.textColor = Color.red;
            }
            if (runner == null) return;
            if (runner.StartError != null)
            {
                GUI.Label(new Rect(10, 10, 900, 60), "Start failed: " + runner.StartError, _alert);
                return;
            }
            FlightSession session = runner.Session;
            if (session == null) return;

            FlightOutputs o = runner.Outputs;
            ControlInputs u = session.Controls;
            FlightFlags f = session.Sim.Flags;
            _sb.Length = 0;
            Line("t", session.Sim.Time.ToString("F2") + " s");
            Line("TAS", Fmt(o.Tas, "F1") + " m/s  (" + Fmt(o.Tas * MpsToKt, "F0") + " kt)");
            Line("CAS", Fmt(o.Cas * MpsToKt, "F0") + " kt");
            Line("Mach", Fmt(o.Mach, "F3"));
            Line("Altitude", Fmt(o.AltitudeM, "F0") + " m  (" + Fmt(o.AltitudeM * MToFt, "F0") + " ft)");
            Vec3 ned = session.Sim.State.PositionNed;
            Line("North/East", Fmt(ned.X / 1000.0, "F2") + " / " + Fmt(ned.Y / 1000.0, "F2") + " km");
            Line("Alpha", Deg(o.AlphaRad), f.AeroOutOfRange);
            Line("Beta", Deg(o.BetaRad), f.AeroOutOfRange);
            Line("G (nz)", Fmt(o.LoadFactorG, "F2"));
            Line("Thrust", Fmt(o.ThrustN / 1000.0, "F1") + " kN", f.EngineOutOfRange);
            Line("Throttle", Fmt(u.Throttle * 100.0, "F0") + " %   power " + Fmt(session.Sim.State.PowerLevel, "F0") + " %");
            double trimEl = runner.PitchTrim != null ? runner.PitchTrim.Apply(session.TrimControls).ElevatorRad
                                                     : session.TrimControls.ElevatorRad;
            Line("Elevator", Deg(u.ElevatorRad) + "  (trim " + Deg(trimEl) + ",  [ ] to trim)");
            PilotInput p = runner.Pilot;
            if (p != null)
                Line("Stick raw P/R/Y/Thr", Fmt(p.Pitch, "F3") + " / " + Fmt(p.Roll, "F3") + " / " + Fmt(p.Yaw, "F3")
                     + " / " + Fmt(p.ThrottleRate, "F3"));
            Line("Devices", DeviceNames());
            Line("Aileron", Deg(u.AileronRad));
            Line("Rudder", Deg(u.RudderRad));
            Line("Roll/Pitch/Yaw", Deg(o.Phi) + " / " + Deg(o.Theta) + " / " + Deg(o.Psi));
            _sb.Append('\n');
            _sb.Append(runner.IsRecording
                ? "<color=red>REC " + runner.RecordedSeconds.ToString("F1") + " s</color>"
                : "REC off").Append("   camera: ").Append(runner.CockpitView ? "cockpit" : "chase")
               .Append("   SAS: ").Append(session.Sas.Enabled ? "<color=lime>ON</color>" : "off").Append('\n');
            if (runner.LastSavedPath != null) _sb.Append("saved: ").Append(runner.LastSavedPath).Append('\n');
            _sb.Append("<size=").Append(fontSize - 3).Append(">W/S pitch  A/D roll  Q/E yaw  Shift/Ctrl throttle  ")
               .Append("[ ] pitch trim  F SAS  R record  C camera  Backspace reset</size>");

            GUI.Box(new Rect(6, 6, 470, 30 + 22 * 20), GUIContent.none);
            GUI.Label(new Rect(14, 10, 460, 22 * 20 + 20), _sb.ToString(), _style);

            string flags = FlagText(f);
            DrawHud(o);
            DrawWarnings(o);
            if (flags != null) GUI.Label(new Rect(490, 10, 700, 40), "DATA OUT OF RANGE: " + flags, _alert);
            if (f.ControlClamped)
                GUI.Label(new Rect(490, 40, 700, 30), "<color=orange>control command clamped to actuator limit</color>", _style);
        }

        /// <summary>
        /// Large HUD-style read-outs either side of the screen centre: airspeed (left) and altitude (right), so they can
        /// be read at a glance in both camera views without the debug list.
        /// </summary>
        private void DrawHud(FlightOutputs o)
        {
            if (_hud == null)
            {
                _hud = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, richText = true };
                _hud.normal.textColor = new Color(0.55f, 1f, 0.55f);
                _hudSmall = new GUIStyle(_hud) { fontSize = 18, fontStyle = FontStyle.Normal };
            }
            float cy = Screen.height * 0.5f;
            float left = Screen.width * 0.5f - 360f;
            float right = Screen.width * 0.5f + 200f;

            _hud.alignment = TextAnchor.MiddleRight;
            _hudSmall.alignment = TextAnchor.UpperRight;
            GUI.Label(new Rect(left, cy - 25, 160, 50), Fmt(o.Tas * MpsToKt, "F0"), _hud);
            GUI.Label(new Rect(left, cy + 22, 160, 60),
                      "kt TAS\n" + Fmt(o.Tas, "F0") + " m/s   M " + Fmt(o.Mach, "F2"), _hudSmall);

            _hud.alignment = TextAnchor.MiddleLeft;
            _hudSmall.alignment = TextAnchor.UpperLeft;
            GUI.Label(new Rect(right, cy - 25, 200, 50), Fmt(o.AltitudeM, "F0"), _hud);
            GUI.Label(new Rect(right, cy + 22, 200, 60), "m ALT\nG " + Fmt(o.LoadFactorG, "F1"), _hudSmall);
        }

        /// <summary>
        /// Big blinking red "STALL" in the middle of the screen while alpha is past the stall angle; otherwise a
        /// steady yellow "LOW SPEED" in the same place while CAS is below the low-speed caution.
        /// </summary>
        private void DrawWarnings(FlightOutputs o)
        {
            if (_stallWarning == null) _stallWarning = new StallWarning(stallAlphaDeg, stallRecoverAlphaDeg);
            if (_lowSpeedWarning == null) _lowSpeedWarning = new LowSpeedWarning(lowSpeedCasKt, lowSpeedClearCasKt);
            _stallWarning.Update(o.AlphaRad);
            _lowSpeedWarning.Update(o.Cas);
            if (!_stallWarning.IsStalled)
            {
                if (_lowSpeedWarning.IsLow) DrawLowSpeed();
                return;
            }
            if (_stall == null)
            {
                _stall = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 64, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter
                };
                _stall.normal.textColor = Color.red;
            }
            if (Mathf.Repeat(Time.unscaledTime, 0.6f) > 0.4f) return; // blink: 0.4 s on, 0.2 s off
            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;
            GUI.Label(new Rect(cx - 200f, cy - 140f, 400f, 80f), "STALL", _stall);
        }

        private void DrawLowSpeed()
        {
            if (_caution == null)
            {
                _caution = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 44, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter
                };
                _caution.normal.textColor = new Color(1f, 0.85f, 0.1f);
            }
            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;
            GUI.Label(new Rect(cx - 200f, cy - 140f, 400f, 80f), "LOW SPEED", _caution);
        }

        private void Line(string label, string value, bool red = false)
        {
            _sb.Append(label).Append(": ");
            if (red) _sb.Append("<color=red>").Append(value).Append("</color>");
            else _sb.Append(value);
            _sb.Append('\n');
        }

        private static string FlagText(FlightFlags f)
        {
            if (!f.AeroOutOfRange && !f.AtmosphereOutOfRange && !f.EngineOutOfRange) return null;
            var parts = new StringBuilder();
            if (f.AeroOutOfRange) parts.Append("aero (alpha -10..45 deg / |beta| 30 deg) ");
            if (f.AtmosphereOutOfRange) parts.Append("atmosphere ");
            if (f.EngineOutOfRange) parts.Append("engine table ");
            return parts.ToString().TrimEnd();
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

        private static string Deg(double rad)
        {
            return Fmt(rad * RadToDeg, "F1") + " deg";
        }

        private static string Fmt(double v, string format)
        {
            return v.ToString(format, System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
