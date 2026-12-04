using System.Text;
using FlightCore.Control;
using UnityEngine;

namespace FlightSim
{
    /// <summary>
    /// Autopilot flight (AutopilotTest scene). The autopilot flies all the time with the SAS on; there is no manual
    /// stick here (the manual scene is FlightTest). It starts by holding the start heading, altitude and speed.
    /// Targets change with the Inspector fields or the keys (left/right heading +-30 deg, down/up altitude +-300 m,
    /// Ctrl/Shift speed +-20 kt). Gains and limits are shown in the Inspector and take effect on the next step when
    /// edited while playing; the limits are the autopilot's specification, not part of the flight physics.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class AutopilotRunner : FlightRunnerBase
    {
        private const double Deg = System.Math.PI / 180.0;

        [SerializeField] private AutopilotInput input;

        [Header("Targets (editable while playing)")]
        [SerializeField] private float targetHeadingDeg;
        [SerializeField] private float targetAltitudeM = 3000f;
        [SerializeField] private float targetSpeedKt = 292f;

        [Header("Autopilot (radians, m/s, G; edits take effect on the next step)")]
        [SerializeField] private AutopilotGains gains = new AutopilotGains();
        [SerializeField] private AutopilotLimits limits = new AutopilotLimits();

        public override string KeyHelp
        {
            get { return "Left/Right heading 30 deg  Up/Down altitude 300 m  Shift/Ctrl speed 20 kt  R record  C camera  Backspace reset"; }
        }

        public override void AppendStatusLines(StringBuilder sb)
        {
            AutopilotStatus st = Session.Autopilot.Status;
            var o = Outputs;
            double psi = o.Psi < 0.0 ? o.Psi + 2.0 * System.Math.PI : o.Psi;
            sb.Append("<b>AP</b>  HDG ").Append(OverlayText.Fmt(psi / Deg, "000"))
              .Append(" → ").Append(Mark(OverlayText.Fmt(targetHeadingDeg, "000"), st.BankLimited))
              .Append("   ALT ").Append(OverlayText.Fmt(o.AltitudeM, "F0"))
              .Append(" → ").Append(Mark(OverlayText.Fmt(targetAltitudeM, "F0"), st.ClimbLimited))
              .Append("   SPD ").Append(OverlayText.Fmt(o.Tas * OverlayText.MpsToKt, "F0"))
              .Append(" → ").Append(Mark(OverlayText.Fmt(targetSpeedKt, "F0") + " kt", st.SpeedLimited)).Append('\n');
            sb.Append("AP G cmd ").Append(Mark(OverlayText.Fmt(st.NzCommand, "F2"), st.NzLimited || st.AlphaLimited))
              .Append("   bank cmd ").Append(OverlayText.Deg(st.BankCommandRad))
              .Append(st.AlphaLimited ? "   <color=orange>alpha limit</color>" : "")
              .Append(st.NzLimited ? "   <color=orange>G limit</color>" : "").Append('\n');
        }

        protected override void OnSessionStarted()
        {
            Session.Sas.Enabled = true;
            Session.Autopilot = new Autopilot(gains, limits, Session.TrimControls);
            TargetsToStart();
            Session.Command = Targets().ToCommand();
        }

        protected override void ApplyControls(double dt)
        {
            if (input != null)
            {
                if (input.ResetPressed) ResetFlight();
                if (input.RecordTogglePressed) ToggleRecording();
                if (input.CameraSwitchPressed) SetCockpitView(!CockpitView);
                AutopilotTargets t = Targets();
                t.StepHeading(input.HeadingStep);
                t.StepAltitude(input.AltitudeStep);
                t.StepSpeed(input.SpeedStep);
                targetHeadingDeg = (float)(t.HeadingRad / Deg);
                targetAltitudeM = (float)t.AltitudeM;
                targetSpeedKt = (float)(t.TasMps * OverlayText.MpsToKt);
            }
            Session.Command = Targets().ToCommand();
            // Inspector edits while playing may replace these objects; hand the current ones over every frame.
            Session.Autopilot.Gains = gains;
            Session.Autopilot.Limits = limits;
        }

        public override void ResetFlight()
        {
            base.ResetFlight(); // also resets the autopilot (FlightSession.Reset)
            TargetsToStart();
        }

        private AutopilotTargets Targets()
        {
            return new AutopilotTargets(targetHeadingDeg * Deg, targetAltitudeM, targetSpeedKt / OverlayText.MpsToKt);
        }

        private void TargetsToStart()
        {
            var o = Session.Sim.Outputs(Session.TrimControls);
            double psi = o.Psi < 0.0 ? o.Psi + 2.0 * System.Math.PI : o.Psi;
            targetHeadingDeg = (float)(psi / Deg);
            targetAltitudeM = (float)o.AltitudeM;
            targetSpeedKt = (float)(o.Tas * OverlayText.MpsToKt);
        }

        private static string Mark(string text, bool limited)
        {
            return limited ? "<color=orange>" + text + "</color>" : text;
        }
    }
}
