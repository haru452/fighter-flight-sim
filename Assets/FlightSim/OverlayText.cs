using System.Globalization;
using System.Text;
using FlightCore;

namespace FlightSim
{
    /// <summary>Formatting shared by the overlay and the runners' extra overlay lines.</summary>
    public static class OverlayText
    {
        public const double MpsToKt = 1.0 / 0.514444;
        private const double RadToDeg = 1.0 / Units.DegToRad;

        public static void Line(StringBuilder sb, string label, string value, bool red = false)
        {
            sb.Append(label).Append(": ");
            if (red) sb.Append("<color=red>").Append(value).Append("</color>");
            else sb.Append(value);
            sb.Append('\n');
        }

        public static string Deg(double rad)
        {
            return Fmt(rad * RadToDeg, "F1") + " deg";
        }

        public static string Fmt(double v, string format)
        {
            return v.ToString(format, CultureInfo.InvariantCulture);
        }
    }
}
