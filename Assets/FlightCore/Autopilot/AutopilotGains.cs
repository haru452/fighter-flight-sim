namespace FlightCore.Control
{
    /// <summary>
    /// Autopilot gains, public fields so the Unity scene can edit them while flying (they take effect on the next
    /// update). Units: surfaces in rad, angles in rad, rates in rad/s, load factor in G, speeds in m/s.
    /// Tuned with the headless model at 150 m/s, 3000 m, xcg 0.30 and 0.35, SAS on (stage 2 plan Tasks 2-3).
    /// </summary>
    [System.Serializable]
    public sealed class AutopilotGains
    {
        // Load factor -> elevator (PI). The integrator is the automatic trim. Grid-searched on a 1 -> 3 G step
        // (with the speed loop on): Kp 0.2 / Ki 0.3 gave the smallest error 2 to 5 s after the step (0.10 G) and a
        // 7 G command peaks at alpha 23 deg. Kp 0.15 settled the xcg 0.35 step in 2.01 s, just over the 2 s target.
        public double NzKp = 0.2;
        public double NzKi = 0.3;
        /// <summary>Pitch-rate damping in the load-factor loop (rad elevator per rad/s).</summary>
        public double NzKq = 0.0;
        // Alpha protection (stage 3): load factor allowed above the present one per rad of alpha left below the
        // limit, and the lead times on the pitch rate beyond the steady turn's rate and on the steady rate itself.
        // Grid-searched (lead 0.25-1.5 s, gain 10-80, steady lead 0-0.1 s): a 7 G wings-level pull at 150 m/s peaks
        // at alpha 25.0 deg (xcg 0.30) and 25.7 deg (xcg 0.35); a 9 G combat turn holds 9.0 G at 1000 m, 250 m/s
        // and reaches alpha 24 deg at 3000 m, 190 m/s. The full pitch rate as lead (0.25 s, stage 2) stopped such
        // turns at alpha 20 deg.
        /// <summary>Alpha protection: load factor allowed above the present one per rad of alpha left below the limit.</summary>
        public double AlphaLimitGPerRad = 40.0;
        /// <summary>Alpha protection lead on the pitch rate beyond the steady turn's rate (s).</summary>
        public double AlphaLeadS = 0.5;
        /// <summary>Alpha protection lead on the steady turn's pitch rate (s): a small margin for a steady pull.</summary>
        public double AlphaSteadyLeadS = 0.05;

        // Bank angle -> aileron (P on the angle, D on the roll rate).
        public double BankKp = 0.5;
        public double BankKd = 0.1;

        // TAS -> throttle (PI), throttle units (0..1) per m/s. Without it a sustained pull bleeds speed and the
        // load factor sags (the 3 G step lost 0.3 G in 3 s with a fixed throttle).
        // Grid-searched on a +20 kt step: Kp 0.1, Ki 0.005 overshoots 2.3 kt and settles (+-0.5 m/s) in 9.5 s;
        // Ki 0.01 overshot 3.3 kt with Kp 0.1 and 8 kt with Kp 0.05 (the engine's power lag winds the integrator).
        public double SpeedKp = 0.1;
        public double SpeedKi = 0.005;

        // Outer loops behave like first-order lags: time constant 1 / AltitudeKp for altitude and V / (g HeadingKp)
        // for heading (7.6 s at 150 m/s with 2.0). Raised from 0.1 and 2.0 to meet the settling targets
        // (altitude 31 -> 23 s, heading 23 -> 15 s, docs/validation/autopilot.md) without overshoot.
        // Heading error -> bank command (rad per rad), limited to the bank limit.
        public double HeadingKp = 3.0;
        // Altitude error -> climb-rate command (m/s per m), limited to the climb limit.
        public double AltitudeKp = 0.15;
        /// <summary>Low-speed protection: allowed climb rate per m/s of CAS above the floor (descent below it).</summary>
        public double LowSpeedClimbPerMps = 3.0;
        /// <summary>The low-speed protection floor sits this far under the minimum speed target (10 kt: 140 kt CAS).</summary>
        public double LowSpeedMarginMps = 10.0 * 0.514444;
        // Climb-rate error -> load factor (PI, G per m/s).
        public double ClimbKp = 0.05;
        public double ClimbKi = 0.01;

        // Sideslip -> rudder (P).
        public double BetaKp = 1.0;
    }
}
