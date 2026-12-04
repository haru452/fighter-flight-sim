using FlightCore.Dynamics;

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

        public Autopilot(AutopilotGains gains, AutopilotLimits limits, ControlInputs trim)
        {
            Gains = gains;
            Limits = limits;
            Reset(trim);
        }

        public AutopilotGains Gains { get; }
        public AutopilotLimits Limits { get; }
        public AutopilotStatus Status { get; private set; }

        /// <summary>Starts again from the given trim controls: integrators to zero, nothing carried over.</summary>
        public void Reset(ControlInputs trim)
        {
            _trim = trim;
            // The PI output is the nose-up elevator change from trim; elevator = trim - output stays in +-max.
            _nz = new Pid(Gains.NzKp, Gains.NzKi, 0.0,
                          trim.ElevatorRad - ControlInputs.MaxElevatorRad, trim.ElevatorRad + ControlInputs.MaxElevatorRad);
            // Throttle = trim + PI output, kept in 0..1.
            _speed = new Pid(Gains.SpeedKp, Gains.SpeedKi, 0.0, -trim.Throttle, 1.0 - trim.Throttle);
            Status = new AutopilotStatus();
        }

        public ControlInputs Update(in AutopilotCommand cmd, in AircraftState s, in FlightOutputs o, double dt)
        {
            var status = new AutopilotStatus();
            double nzCmd = cmd.Nz;
            double bankCmd = cmd.BankRad;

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
            // Alpha protection: lift (and so load factor) grows about linearly with alpha above the zero-lift alpha,
            // so the load factor at the alpha limit is estimated as nz (alphaMax - alpha0) / (alpha - alpha0), and the
            // pitch rate is added to alpha as a lead so a fast pull is caught before it overshoots.
            double alphaLead = o.AlphaRad + Gains.AlphaLeadS * s.OmegaBody.Y;
            if (alphaLead > Gains.ZeroLiftAlphaRad + 0.02)
            {
                double ceiling = o.LoadFactorG * (Limits.MaxAlphaRad - Gains.ZeroLiftAlphaRad)
                                 / (alphaLead - Gains.ZeroLiftAlphaRad);
                if (cmd > ceiling) { cmd = ceiling; status.AlphaLimited = true; }
            }
            status.NzCommand = cmd;
            _nz.Kp = Gains.NzKp;
            _nz.Ki = Gains.NzKi;
            _nz.Kd = Gains.NzKq;
            return _nz.Update(cmd - o.LoadFactorG, -s.OmegaBody.Y, dt);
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
