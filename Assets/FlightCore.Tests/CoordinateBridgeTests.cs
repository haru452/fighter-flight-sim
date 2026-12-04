using FlightCore;
using FlightCore.Math;
using NUnit.Framework;
using UnityEngine;

namespace FlightSim.Tests
{
    public class CoordinateBridgeTests
    {
        private const float Tol = 1e-5f;

        private static void AssertVec(Vector3 expected, Vector3 actual)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(Tol), "x of " + actual);
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(Tol), "y of " + actual);
            Assert.That(actual.z, Is.EqualTo(expected.z).Within(Tol), "z of " + actual);
        }

        [Test]
        public void North_maps_to_unity_forward()
        {
            AssertVec(Vector3.forward, CoordinateBridge.NedToUnity(new Vec3(1, 0, 0)));
        }

        [Test]
        public void East_maps_to_unity_right()
        {
            AssertVec(Vector3.right, CoordinateBridge.NedToUnity(new Vec3(0, 1, 0)));
        }

        [Test]
        public void Down_maps_to_unity_negative_y()
        {
            AssertVec(Vector3.down, CoordinateBridge.NedToUnity(new Vec3(0, 0, 1)));
        }

        [Test]
        public void Identity_attitude_is_unity_identity()
        {
            Quaternion r = CoordinateBridge.AttitudeToUnity(Quat.Identity);
            AssertVec(Vector3.forward, r * Vector3.forward);
            AssertVec(Vector3.up, r * Vector3.up);
        }

        [Test]
        public void Pitch_up_attitude_points_unity_forward_up()
        {
            double theta = 30.0 * Units.DegToRad;
            Quaternion r = CoordinateBridge.AttitudeToUnity(Quat.FromEuler(0.0, theta, 0.0));
            AssertVec(new Vector3(0f, 0.5f, Mathf.Sqrt(3f) / 2f), r * Vector3.forward);
        }

        [Test]
        public void Heading_east_points_unity_right()
        {
            Quaternion r = CoordinateBridge.AttitudeToUnity(Quat.FromEuler(0.0, 0.0, 90.0 * Units.DegToRad));
            AssertVec(Vector3.right, r * Vector3.forward);
        }

        [Test]
        public void Positive_roll_puts_right_wing_down()
        {
            Quaternion r = CoordinateBridge.AttitudeToUnity(Quat.FromEuler(30.0 * Units.DegToRad, 0.0, 0.0));
            AssertVec(new Vector3(Mathf.Sqrt(3f) / 2f, -0.5f, 0f), r * Vector3.right);
        }

        [Test]
        public void Attitude_rotates_body_vectors_like_the_core()
        {
            Quat q = Quat.FromEuler(0.4, -0.7, 2.1);
            var bodyVectors = new[] { new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1), new Vec3(0.3, -1.2, 2.5) };
            Quaternion r = CoordinateBridge.AttitudeToUnity(q);
            foreach (Vec3 b in bodyVectors)
            {
                Vector3 expected = CoordinateBridge.NedToUnity(q.RotateBodyToEarth(b));
                AssertVec(expected, r * CoordinateBridge.BodyToUnityLocal(b));
            }
        }
    }
}
