using FlightCore.Dynamics;
using UnityEngine;

namespace FlightSim
{
    /// <summary>
    /// Aircraft settings shared by the manual scene (FlightTest) and the autopilot scene (AutopilotTest), so both fly
    /// the same aircraft: centre of gravity, start condition and SAS gains. Read once when a scene starts playing.
    /// Settings that belong to one scene only (stick feel, "SAS on at start" in the manual scene) stay on that
    /// scene's runner.
    /// </summary>
    [CreateAssetMenu(menuName = "FlightSim/Aircraft Config", fileName = "AircraftConfig")]
    public class AircraftConfig : ScriptableObject
    {
        [Tooltip("Centre of gravity as a fraction of the mean chord (0.35 = table reference, statically unstable)")]
        [SerializeField] private double xcg = 0.30;
        [SerializeField] private double startTasMps = 150.0;
        [SerializeField] private double startAltitudeM = 3000.0;
        [Header("SAS gains (rad per rad, rad per rad/s)")]
        [SerializeField] private double sasKAlpha = SimpleSas.DefaultKAlpha;
        [SerializeField] private double sasKq = SimpleSas.DefaultKq;
        [SerializeField] private double sasKp = SimpleSas.DefaultKp;
        [SerializeField] private double sasKr = SimpleSas.DefaultKr;

        public double Xcg { get { return xcg; } }
        public double StartTasMps { get { return startTasMps; } }
        public double StartAltitudeM { get { return startAltitudeM; } }
        public double SasKAlpha { get { return sasKAlpha; } }
        public double SasKq { get { return sasKq; } }
        public double SasKp { get { return sasKp; } }
        public double SasKr { get { return sasKr; } }
    }
}
