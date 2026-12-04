using FlightCore.Math;
using UnityEngine;

namespace FlightSim
{
    /// <summary>
    /// The only place where core frames (NED earth, FRD body, SI, double) become Unity frames (float).
    /// Unity world: x = East, y = Up, z = North. Unity local (aircraft): x = right wing, y = up (body -Z), z = nose.
    /// Both maps are reflections (Unity is left-handed), so attitude maps by conjugation:
    /// R_unity = M R_core M^-1, i.e. quaternion (w, x, y, z)_core -> Unity (x = -y, y = z, z = -x, w = w).
    /// </summary>
    public static class CoordinateBridge
    {
        /// <summary>NED (north, east, down) to Unity world (east, up, north).</summary>
        public static Vector3 NedToUnity(Vec3 ned)
        {
            return new Vector3((float)ned.Y, (float)-ned.Z, (float)ned.X);
        }

        /// <summary>Body FRD (forward, right, down) to Unity local (right, up, forward).</summary>
        public static Vector3 BodyToUnityLocal(Vec3 frd)
        {
            return new Vector3((float)frd.Y, (float)-frd.Z, (float)frd.X);
        }

        /// <summary>Body-to-earth attitude to the Unity world rotation of the aircraft transform.</summary>
        public static Quaternion AttitudeToUnity(Quat q)
        {
            return new Quaternion((float)-q.Y, (float)q.Z, (float)-q.X, (float)q.W);
        }
    }
}
