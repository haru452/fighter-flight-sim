using System.Text;
using FlightCore;
using FlightCore.Dynamics;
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

        private readonly StringBuilder _sb = new StringBuilder(1024);
        private GUIStyle _style;
        private GUIStyle _alert;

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
            Line("Alpha", Deg(o.AlphaRad), f.AeroOutOfRange);
            Line("Beta", Deg(o.BetaRad), f.AeroOutOfRange);
            Line("G (nz)", Fmt(o.LoadFactorG, "F2"));
            Line("Thrust", Fmt(o.ThrustN / 1000.0, "F1") + " kN", f.EngineOutOfRange);
            Line("Throttle", Fmt(u.Throttle * 100.0, "F0") + " %   power " + Fmt(session.Sim.State.PowerLevel, "F0") + " %");
            Line("Elevator", Deg(u.ElevatorRad));
            Line("Aileron", Deg(u.AileronRad));
            Line("Rudder", Deg(u.RudderRad));
            Line("Roll/Pitch/Yaw", Deg(o.Phi) + " / " + Deg(o.Theta) + " / " + Deg(o.Psi));
            _sb.Append('\n');
            _sb.Append(runner.IsRecording
                ? "<color=red>REC " + runner.RecordedSeconds.ToString("F1") + " s</color>"
                : "REC off").Append("   camera: ").Append(runner.CockpitView ? "cockpit" : "chase").Append('\n');
            if (runner.LastSavedPath != null) _sb.Append("saved: ").Append(runner.LastSavedPath).Append('\n');
            _sb.Append("<size=").Append(fontSize - 3).Append(">W/S pitch  A/D roll  Q/E yaw  Shift/Ctrl throttle  ")
               .Append("R record  C camera  Backspace reset</size>");

            GUI.Box(new Rect(6, 6, 470, 30 + 22 * 17), GUIContent.none);
            GUI.Label(new Rect(14, 10, 460, 22 * 17 + 20), _sb.ToString(), _style);

            string flags = FlagText(f);
            if (flags != null) GUI.Label(new Rect(490, 10, 700, 40), "DATA OUT OF RANGE: " + flags, _alert);
            if (f.ControlClamped)
                GUI.Label(new Rect(490, 40, 700, 30), "<color=orange>control command clamped to actuator limit</color>", _style);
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
