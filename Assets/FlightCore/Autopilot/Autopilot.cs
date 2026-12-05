using FlightCore.Dynamics;
using FlightCore.Math;

namespace FlightCore.Control
{
    /// <summary>
    /// Two-layer autopilot (stage 2 design, approach B). The inner layer flies a load factor and a bank angle:
    /// load factor -> elevator (PI; the integrator is the automatic trim), bank -> aileron, sideslip -> rudder.
    /// The outer layer turns heading, altitude and speed targets into those inner commands and the throttle.
    /// The limits in <see cref="AutopilotLimits"/> are applied here, as the autopilot's specification; the flight
    /// physics is untouched. The output is the surface and throttle command before the SAS adds its terms.
    /// Book signs: a positive elevator pitches nose down, a positive aileron rolls left, a positive rudder yaws left.
    /// </summary>
    public sealed class Autopilot
    {
        private ControlInputs _trim;
        private Pid _nz;
        private Pid _speed;
        private Pid _climb;

        public Autopilot(AutopilotGains gains, AutopilotLimits limits, ControlInputs trim)
        {
            Gains = gains;
            Limits = limits;
            Reset(trim);
        }

        /// <summary>Read on every update, so a new or edited set takes effect on the next step (integrators are kept).</summary>
        public AutopilotGains Gains { get; set; }
        /// <summary>Read on every update, like <see cref="Gains"/>.</summary>
        public AutopilotLimits Limits { get; set; }
        public AutopilotStatus Status { get; private set; }

        /// <summary>Starts again from the given trim controls: integrators to zero, nothing carried over.</summary>
        public void Reset(ControlInputs trim)
        {
            _trim = trim;
            // The PI output is the nose-up elevator change from trim; elevator = trim - output stays in +-max.
            _nz = new Pid(Gains.NzKp, Gains.NzKi, 0.0,
                          trim.ElevatorRad - ControlInputs.MaxElevatorRad, trim.ElevatorRad + ControlInputs.MaxElevatorRad);
            // Climb-rate loop output is the load factor change from the 1 G (bank-compensated) base.
            _climb = new Pid(Gains.ClimbKp, Gains.ClimbKi, 0.0, -10.0, 10.0);
            // Throttle = trim + PI output, kept in 0..1.
            _speed = new Pid(Gains.SpeedKp, Gains.SpeedKi, 0.0, -trim.Throttle, 1.0 - trim.Throttle);
            Status = new AutopilotStatus();
        }

        public ControlInputs Update(in AutopilotCommand cmd, in AircraftState s, in FlightOutputs o, double dt)
        {
            var status = new AutopilotStatus();
            double nzCmd = cmd.Nz;
            double bankCmd = cmd.BankRad;
            if (cmd.Mode == AutopilotMode.Outer)
            {
                bankCmd = Gains.HeadingKp * HeadingError(cmd.HeadingRad, o.Psi);
                nzCmd = AltitudeLoop(cmd.AltitudeM, s, o, dt, ref status);
            }

            ControlInputs u = _trim;
            u.ElevatorRad = _trim.ElevatorRad - NzLoop(nzCmd, s, o, dt, ref status);
            u.AileronRad = _trim.AileronRad + BankLoop(bankCmd, s, o, ref status);
            u.RudderRad = _trim.RudderRad - Gains.BetaKp * o.BetaRad;
            u.Throttle = _trim.Throttle + SpeedLoop(cmd.TasMps, o, dt, ref status);
            Status = status;
            return u;
        }

        /// <summary>Load-factor loop with the G and alpha limits. Returns the nose-up elevator change from trim.</summary>
        private double NzLoop(double nzCmd, in AircraftState s, in FlightOutputs o, double dt, ref AutopilotStatus status)
        {
            double cmd = nzCmd;
            if (cmd > Limits.MaxNz) { cmd = Limits.MaxNz; status.NzLimited = true; }
            if (cmd < Limits.MinNz) { cmd = Limits.MinNz; status.NzLimited = true; }
            // Alpha protection: the load factor may rise only in proportion to the alpha left below the limit, so the
            // command settles where alpha sits at the limit (a ratio estimate nz (alphaMax - alpha0) / (alpha - alpha0)
            // went wild near the zero-lift alpha at high speed). The pitch rate beyond the steady turn's
            // g (nz - cos(theta) cos(phi)) / V is added to alpha as a lead, so a fast pull is caught before it
            // overshoots; the steady turn rate itself is not a coming alpha rise (counting it stopped 9 G turns at
            // alpha 20 deg instead of 25).
            double qSteady = EquationsOfMotion.StandardGravity * (o.LoadFactorG - System.Math.Cos(o.Theta) * System.Math.Cos(o.Phi))
                             / System.Math.Max(o.Tas, 1.0);
            double alphaLead = o.AlphaRad + Gains.AlphaLeadS * (s.OmegaBody.Y - qSteady) + Gains.AlphaSteadyLeadS * qSteady;
            double ceiling = o.LoadFactorG + Gains.AlphaLimitGPerRad * (Limits.MaxAlphaRad - alphaLead);
            if (ceiling < Limits.MinNz) ceiling = Limits.MinNz; // far above the limit: push, but not past -2 G
            if (cmd > ceiling) { cmd = ceiling; status.AlphaLimited = true; }
            status.NzCommand = cmd;
            _nz.Kp = Gains.NzKp;
            _nz.Ki = Gains.NzKi;
            _nz.Kd = Gains.NzKq;
            return _nz.Update(cmd - o.LoadFactorG, -s.OmegaBody.Y, dt);
        }

        /// <summary>
        /// Heading error target - current, wrapped to (-pi, pi]: the short way round; exactly 180 deg is +pi (turn right).
        /// </summary>
        public static double HeadingError(double targetRad, double currentRad)
        {
            double e = System.Math.IEEERemainder(targetRad - currentRad, 2.0 * System.Math.PI);
            if (e <= -System.Math.PI + 1e-12) e = System.Math.PI;
            return e;
        }

        /// <summary>
        /// Altitude -> climb rate (limited) -> load factor. The base is the body-axis load factor that holds altitude:
        /// cos(pitch) / cos(bank) (cos(pitch) because gravity is not all along the body z axis when the nose is up),
        /// with 1 / cos(bank) capped at 1 / cos(60 deg) = 2 so a steep or inverted attitude cannot blow it up.
        /// </summary>
        private double AltitudeLoop(double altitudeCmd, in AircraftState s, in FlightOutputs o, double dt,
                                    ref AutopilotStatus status)
        {
            double climbCmd = Gains.AltitudeKp * (altitudeCmd - o.AltitudeM);
            if (climbCmd > Limits.MaxClimbMps) { climbCmd = Limits.MaxClimbMps; status.ClimbLimited = true; }
            if (climbCmd < -Limits.MaxClimbMps) { climbCmd = -Limits.MaxClimbMps; status.ClimbLimited = true; }
            // Low-speed protection: climbing trades speed for height, so the allowed climb rate shrinks as CAS nears
            // a floor 10 kt under the minimum speed target and turns into a descent below it (otherwise a climb at
            // the slowest speed stalls). At the minimum target itself a modest climb is still allowed.
            double allowed = Gains.LowSpeedClimbPerMps * (o.Cas - (Limits.MinCasMps - Gains.LowSpeedMarginMps));
            if (climbCmd > allowed) { climbCmd = allowed; status.ClimbLimited = true; status.SpeedLimited = true; }
            status.ClimbCommandMps = climbCmd;
            double climb = -s.Attitude.RotateBodyToEarth(s.VelocityBody).Z;
            double cosPhi = System.Math.Cos(o.Phi);
            double baseNz = System.Math.Cos(o.Theta) * (cosPhi > 0.5 ? 1.0 / cosPhi : 2.0);
            _climb.Kp = Gains.ClimbKp;
            _climb.Ki = Gains.ClimbKi;
            return baseNz + _climb.Update(climbCmd - climb, dt);
        }

        /// <summary>Speed loop with the CAS and Mach limits on the target. Returns the throttle change from trim.</summary>
        private double SpeedLoop(double tasCmd, in FlightOutputs o, double dt, ref AutopilotStatus status)
        {
            double cmd = tasCmd;
            // TAS / CAS and TAS / Mach at the current altitude scale the limits into TAS.
            if (o.Cas > 1.0)
            {
                double minTas = Limits.MinCasMps * o.Tas / o.Cas;
                if (cmd < minTas) { cmd = minTas; status.SpeedLimited = true; }
            }
            if (o.Mach > 1e-6)
            {
                double maxTas = Limits.MaxMach * o.Tas / o.Mach;
                if (cmd > maxTas) { cmd = maxTas; status.SpeedLimited = true; }
            }
            status.TasCommandMps = cmd;
            _speed.Kp = Gains.SpeedKp;
            _speed.Ki = Gains.SpeedKi;
            return _speed.Update(cmd - o.Tas, dt);
        }

        /// <summary>Bank loop with the bank limit. Returns the aileron change from trim (+ = roll left).</summary>
        private double BankLoop(double bankCmd, in AircraftState s, in FlightOutputs o, ref AutopilotStatus status)
        {
            double cmd = bankCmd;
            if (cmd > Limits.MaxBankRad) { cmd = Limits.MaxBankRad; status.BankLimited = true; }
            if (cmd < -Limits.MaxBankRad) { cmd = -Limits.MaxBankRad; status.BankLimited = true; }
            status.BankCommandRad = cmd;
            double ail = Gains.BankKp * (o.Phi - cmd) + Gains.BankKd * s.OmegaBody.X;
            if (ail > ControlInputs.MaxAileronRad) ail = ControlInputs.MaxAileronRad;
            if (ail < -ControlInputs.MaxAileronRad) ail = -ControlInputs.MaxAileronRad;
            return ail;
        }
    }
}
