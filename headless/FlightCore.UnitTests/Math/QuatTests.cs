using FlightCore.Math;
using Xunit;

namespace FlightCore.UnitTests
{
    public class QuatTests
    {
        private const double Tol = 1e-12;

        private static void AssertVec(Vec3 expected, Vec3 actual)
        {
            Assert.InRange(actual.X - expected.X, -Tol, Tol);
            Assert.InRange(actual.Y - expected.Y, -Tol, Tol);
            Assert.InRange(actual.Z - expected.Z, -Tol, Tol);
        }

        [Fact]
        public void FromEuler_then_ToEuler_roundtrips()
        {
            var q = Quat.FromEuler(0.3, -0.2, 1.0);
            var (phi, theta, psi) = q.ToEuler();
            Assert.Equal(0.3, phi, 12);
            Assert.Equal(-0.2, theta, 12);
            Assert.Equal(1.0, psi, 12);
        }

        [Fact]
        public void Pitch_up_90deg_rotates_body_x_to_earth_up()
        {
            var q = Quat.FromEuler(0.0, System.Math.PI / 2, 0.0);
            AssertVec(new Vec3(0, 0, -1), q.RotateBodyToEarth(new Vec3(1, 0, 0)));
        }

        [Fact]
        public void Yaw_90deg_rotates_body_x_to_east()
        {
            var q = Quat.FromEuler(0.0, 0.0, System.Math.PI / 2);
            AssertVec(new Vec3(0, 1, 0), q.RotateBodyToEarth(new Vec3(1, 0, 0)));
        }

        [Fact]
        public void Earth_to_body_inverts_body_to_earth()
        {
            var q = Quat.FromEuler(0.3, -0.2, 1.0);
            var v = new Vec3(1.5, -2.0, 0.7);
            AssertVec(v, q.RotateEarthToBody(q.RotateBodyToEarth(v)));
        }

        [Fact]
        public void Vec3_basic_operations()
        {
            var a = new Vec3(1, 2, 3);
            var b = new Vec3(4, 5, 6);
            AssertVec(new Vec3(5, 7, 9), a + b);
            AssertVec(new Vec3(-3, -3, -3), a - b);
            AssertVec(new Vec3(2, 4, 6), a * 2.0);
            AssertVec(new Vec3(0.5, 1, 1.5), a / 2.0);
            Assert.Equal(32.0, Vec3.Dot(a, b), 12);
            AssertVec(new Vec3(-3, 6, -3), Vec3.Cross(a, b));
            Assert.Equal(5.0, new Vec3(3, 4, 0).Length, 12);
        }

        [Fact]
        public void Derivative_of_constant_roll_rate_matches_axis_angle()
        {
            const double dt = 1e-6;
            var q = new Quat(1, 0, 0, 0);
            var d = Quat.Derivative(q, new Vec3(1, 0, 0));
            var stepped = new Quat(q.W + d.W * dt, q.X + d.X * dt, q.Y + d.Y * dt, q.Z + d.Z * dt).Normalized();
            var expected = Quat.FromEuler(dt, 0, 0);
            Assert.InRange(stepped.W - expected.W, -Tol, Tol);
            Assert.InRange(stepped.X - expected.X, -Tol, Tol);
            Assert.InRange(stepped.Y - expected.Y, -Tol, Tol);
            Assert.InRange(stepped.Z - expected.Z, -Tol, Tol);
        }
    }
}
