namespace FlightCore.Control
{
    /// <summary>
    /// Autopilot gains, public fields so the Unity scene can edit them while flying (they take effect on the next
    /// update). Units: surfaces in rad, angles in rad, rates in rad/s, load factor in G, speeds in m/s.
    /// Tuned with the headless model at 150 m/s, 3000 m, xcg 0.30 and 0.35, SAS on (stage 2 plan Tasks 2-3).
    /// </summary>
    public sealed class AutopilotGains
    {
        // Load factor -> elevator (PI). The integrator is the automatic trim. Grid-searched on a 1 -> 3 G step
        // (with the speed loop on): worst |nz - 3| from 2 to 5 s after the step 0.11 G at xcg 0.30 and 0.35;
        // a 7 G command then peaks at alpha 23 deg. Kp 0.2 was slightly faster (0.10 G) but with less margin.
        public double NzKp = 0.15;
        public double NzKi = 0.3;
        /// <summary>Pitch-rate damping in the load-factor loop (rad elevator per rad/s).</summary>
        public double NzKq = 0.0;
        /// <summary>Alpha of zero lift in the F-16 tables (Cz crosses 0 at about -1.5 deg), for the alpha protection.</summary>
        public double ZeroLiftAlphaRad = -1.5 * Units.DegToRad;
        /// <summary>Alpha protection lead: alpha + this time x pitch rate is checked against the limit.</summary>
        public double AlphaLeadS = 0.25;

        // Bank angle -> aileron (P on the angle, D on the roll rate).
        public double BankKp = 0.5;
        public double BankKd = 0.1;

        // TAS -> throttle (PI), throttle units (0..1) per m/s. Without it a sustained pull bleeds speed and the
        // load factor sags (the 3 G step lost 0.3 G in 3 s with a fixed throttle).
        // Grid-searched on a +20 kt step: Kp 0.1, Ki 0.005 overshoots 2.3 kt and settles (+-0.5 m/s) in 9.5 s;
        // Ki 0.01 overshot 3.3 kt with Kp 0.1 and 8 kt with Kp 0.05 (the engine's power lag winds the integrator).
        public double SpeedKp = 0.1;
        public double SpeedKi = 0.005;

        // Outer loops: first values that met the stage 2 targets (Task 3 tests) at xcg 0.30 and 0.35.
        // Heading error -> bank command (rad per rad), limited to the bank limit.
        public double HeadingKp = 2.0;
        // Altitude error -> climb-rate command (m/s per m), limited to the climb limit.
        public double AltitudeKp = 0.1;
        // Climb-rate error -> load factor (PI, G per m/s).
        public double ClimbKp = 0.05;
        public double ClimbKi = 0.01;

        // Sideslip -> rudder (P).
        public double BetaKp = 1.0;
    }
}
