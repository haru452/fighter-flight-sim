using FlightCore.Control;

namespace FlightSim
{
    /// <summary>
    /// The autopilot targets of the AutopilotTest scene and the key steps that change them: heading +-30 deg (kept in
    /// 0..360 deg), altitude +-300 m, speed +-20 kt (TAS). The autopilot applies its own limits to what it is given.
    /// </summary>
    public sealed class AutopilotTargets
    {
        public const double HeadingStepRad = 30.0 * System.Math.PI / 180.0;
        public const double AltitudeStepM = 300.0;
        public const double SpeedStepMps = 20.0 * 0.514444;

        public AutopilotTargets(double headingRad, double altitudeM, double tasMps)
        {
            HeadingRad = Wrap(headingRad);
            AltitudeM = altitudeM;
            TasMps = tasMps;
        }

        public double HeadingRad { get; set; }
        public double AltitudeM { get; set; }
        public double TasMps { get; set; }

        public void StepHeading(int sign) { HeadingRad = Wrap(HeadingRad + sign * HeadingStepRad); }
        public void StepAltitude(int sign) { AltitudeM += sign * AltitudeStepM; }
        public void StepSpeed(int sign) { TasMps += sign * SpeedStepMps; }

        public AutopilotCommand ToCommand()
        {
            return AutopilotCommand.Hold(HeadingRad, AltitudeM, TasMps);
        }

        private static double Wrap(double rad)
        {
            double twoPi = 2.0 * System.Math.PI;
            double r = rad % twoPi;
            if (r < 0.0) r += twoPi;
            if (r > twoPi - 1e-9) r = 0.0;
            return r;
        }
    }
}
