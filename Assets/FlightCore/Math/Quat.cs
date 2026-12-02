namespace FlightCore.Math
{
    /// <summary>
    /// Unit quaternion (W, X, Y, Z) giving body (FRD) orientation relative to earth (NED).
    /// Rotating a body vector by q yields its earth-frame components. Euler order is 3-2-1
    /// (yaw psi, pitch theta, roll phi).
    /// </summary>
    public readonly struct Quat
    {
        public double W { get; }
        public double X { get; }
        public double Y { get; }
        public double Z { get; }

        public Quat(double w, double x, double y, double z)
        {
            W = w;
            X = x;
            Y = y;
            Z = z;
        }

        public static Quat Identity => new Quat(1, 0, 0, 0);

        public static Quat FromEuler(double phi, double theta, double psi)
        {
            double cp = System.Math.Cos(phi * 0.5), sp = System.Math.Sin(phi * 0.5);
            double ct = System.Math.Cos(theta * 0.5), st = System.Math.Sin(theta * 0.5);
            double cy = System.Math.Cos(psi * 0.5), sy = System.Math.Sin(psi * 0.5);
            return new Quat(
                cp * ct * cy + sp * st * sy,
                sp * ct * cy - cp * st * sy,
                cp * st * cy + sp * ct * sy,
                cp * ct * sy - sp * st * cy);
        }

        public (double phi, double theta, double psi) ToEuler()
        {
            double sinTheta = 2.0 * (W * Y - Z * X);
            if (sinTheta > 1.0) sinTheta = 1.0;
            else if (sinTheta < -1.0) sinTheta = -1.0;
            double phi = System.Math.Atan2(2.0 * (W * X + Y * Z), 1.0 - 2.0 * (X * X + Y * Y));
            double theta = System.Math.Asin(sinTheta);
            double psi = System.Math.Atan2(2.0 * (W * Z + X * Y), 1.0 - 2.0 * (Y * Y + Z * Z));
            return (phi, theta, psi);
        }

        public Quat Conjugate() => new Quat(W, -X, -Y, -Z);

        public Quat Normalized()
        {
            double n = System.Math.Sqrt(W * W + X * X + Y * Y + Z * Z);
            return new Quat(W / n, X / n, Y / n, Z / n);
        }

        public static Quat operator *(Quat a, Quat b) => new Quat(
            a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z,
            a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
            a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
            a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W);

        public Vec3 RotateBodyToEarth(Vec3 v)
        {
            // v' = v + 2w(u x v) + 2 u x (u x v), u = (X, Y, Z)
            var u = new Vec3(X, Y, Z);
            var t = Vec3.Cross(u, v) * 2.0;
            return v + t * W + Vec3.Cross(u, t);
        }

        public Vec3 RotateEarthToBody(Vec3 v) => Conjugate().RotateBodyToEarth(v);

        /// <summary>q-dot = 1/2 q (x) (0, omegaBody).</summary>
        public static Quat Derivative(Quat q, Vec3 omegaBody)
        {
            var p = q * new Quat(0, omegaBody.X, omegaBody.Y, omegaBody.Z);
            return new Quat(0.5 * p.W, 0.5 * p.X, 0.5 * p.Y, 0.5 * p.Z);
        }
    }
}
