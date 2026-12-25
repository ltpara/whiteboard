using System;

namespace SolidGeometry.Core.Math3D
{
    public struct Vec2
    {
        public double X;
        public double Y;

        public Vec2(double x, double y)
        {
            X = x;
            Y = y;
        }

        public double LengthSquared => X * X + Y * Y;
        public double Length => Math.Sqrt(LengthSquared);

        public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Y + b.Y);
        public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Y - b.Y);
        public static Vec2 operator *(Vec2 a, double s) => new Vec2(a.X * s, a.Y * s);
        public static Vec2 operator /(Vec2 a, double s) => new Vec2(a.X / s, a.Y / s);

        public static double Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Y * b.Y;
        public static double Cross(Vec2 a, Vec2 b) => a.X * b.Y - a.Y * b.X;
        public static double Distance(Vec2 a, Vec2 b) => (a - b).Length;
        public static double DistanceSquared(Vec2 a, Vec2 b) => (a - b).LengthSquared;

        public Vec2 Normalized()
        {
            double len = Length;
            return len > 1e-12 ? new Vec2(X / len, Y / len) : new Vec2(0, 0);
        }
    }

    public struct Vec3
    {
        public double X;
        public double Y;
        public double Z;

        public Vec3(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public double LengthSquared => X * X + Y * Y + Z * Z;
        public double Length => Math.Sqrt(LengthSquared);

        public static Vec3 Zero => new Vec3(0, 0, 0);
        public static Vec3 UnitX => new Vec3(1, 0, 0);
        public static Vec3 UnitY => new Vec3(0, 1, 0);
        public static Vec3 UnitZ => new Vec3(0, 0, 1);

        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec3 operator -(Vec3 a) => new Vec3(-a.X, -a.Y, -a.Z);
        public static Vec3 operator *(Vec3 a, double s) => new Vec3(a.X * s, a.Y * s, a.Z * s);
        public static Vec3 operator *(double s, Vec3 a) => new Vec3(a.X * s, a.Y * s, a.Z * s);
        public static Vec3 operator /(Vec3 a, double s) => new Vec3(a.X / s, a.Y / s, a.Z / s);

        public static double Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        public static Vec3 Cross(Vec3 a, Vec3 b) => new Vec3(
            a.Y * b.Z - a.Z * b.Y,
            a.Z * b.X - a.X * b.Z,
            a.X * b.Y - a.Y * b.X);

        public static double Distance(Vec3 a, Vec3 b) => (a - b).Length;
        public static double DistanceSquared(Vec3 a, Vec3 b) => (a - b).LengthSquared;
        public static Vec3 Lerp(Vec3 a, Vec3 b, double t) => a + (b - a) * t;

        public Vec3 Normalized()
        {
            if (double.IsNaN(X) || double.IsInfinity(X) ||
                double.IsNaN(Y) || double.IsInfinity(Y) ||
                double.IsNaN(Z) || double.IsInfinity(Z))
                return Zero;

            double scale = Math.Max(Math.Abs(X), Math.Max(Math.Abs(Y), Math.Abs(Z)));
            if (scale == 0) return Zero;
            double x = X / scale;
            double y = Y / scale;
            double z = Z / scale;
            double scaledLength = Math.Sqrt(x * x + y * y + z * z);
            if (scale < 1e-12 && scale * scaledLength < 1e-12) return Zero;
            return new Vec3(x / scaledLength, y / scaledLength, z / scaledLength);
        }

        /// <summary>
        /// Rotate this point around an axis passing through <paramref name="origin"/> with direction <paramref name="axis"/> by <paramref name="angleRadians"/>.
        /// Uses Rodrigues' rotation formula.
        /// </summary>
        public Vec3 RotateAroundAxis(Vec3 origin, Vec3 axis, double angleRadians)
        {
            Vec3 k = axis.Normalized();
            if (k.LengthSquared < 1e-12) return this;
            Vec3 v = this - origin;
            double cos = Math.Cos(angleRadians);
            double sin = Math.Sin(angleRadians);
            Vec3 rotated = v * cos + Cross(k, v) * sin + k * (Dot(k, v) * (1.0 - cos));
            return origin + rotated;
        }
    }

    public struct Quat
    {
        public double W;
        public double X;
        public double Y;
        public double Z;

        public Quat(double w, double x, double y, double z)
        {
            W = w;
            X = x;
            Y = y;
            Z = z;
        }

        public static Quat Identity => new Quat(1, 0, 0, 0);

        public Quat Normalized()
        {
            if (double.IsNaN(W) || double.IsInfinity(W) ||
                double.IsNaN(X) || double.IsInfinity(X) ||
                double.IsNaN(Y) || double.IsInfinity(Y) ||
                double.IsNaN(Z) || double.IsInfinity(Z))
                return Identity;

            double scale = Math.Max(Math.Max(Math.Abs(W), Math.Abs(X)), Math.Max(Math.Abs(Y), Math.Abs(Z)));
            if (scale == 0) return Identity;

            double w = W / scale;
            double x = X / scale;
            double y = Y / scale;
            double z = Z / scale;
            double scaledLength = Math.Sqrt(w * w + x * x + y * y + z * z);
            if (scale < 1e-12 && scale * scaledLength < 1e-12) return Identity;
            return new Quat(w / scaledLength, x / scaledLength, y / scaledLength, z / scaledLength);
        }

        public Quat Conjugate() => new Quat(W, -X, -Y, -Z);

        public static Quat FromAxisAngle(Vec3 axis, double angleRadians)
        {
            Vec3 n = axis.Normalized();
            if (n.LengthSquared < 1e-12) return Identity;
            double half = angleRadians * 0.5;
            double s = Math.Sin(half);
            return new Quat(Math.Cos(half), n.X * s, n.Y * s, n.Z * s).Normalized();
        }

        public static Quat operator *(Quat a, Quat b) => new Quat(
            a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z,
            a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
            a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
            a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W);

        public Vec3 Rotate(Vec3 v)
        {
            Vec3 u = new Vec3(X, Y, Z);
            Vec3 t = 2.0 * Vec3.Cross(u, v);
            return v + W * t + Vec3.Cross(u, t);
        }

        public static Quat Slerp(Quat a, Quat b, double t)
        {
            a = a.Normalized();
            b = b.Normalized();
            double dot = a.W * b.W + a.X * b.X + a.Y * b.Y + a.Z * b.Z;
            if (dot < 0)
            {
                b = new Quat(-b.W, -b.X, -b.Y, -b.Z);
                dot = -dot;
            }
            if (dot > 0.9995)
            {
                return new Quat(
                    a.W + (b.W - a.W) * t,
                    a.X + (b.X - a.X) * t,
                    a.Y + (b.Y - a.Y) * t,
                    a.Z + (b.Z - a.Z) * t).Normalized();
            }
            double theta0 = Math.Acos(Math.Max(-1.0, Math.Min(1.0, dot)));
            double theta = theta0 * t;
            double sinTheta = Math.Sin(theta);
            double sinTheta0 = Math.Sin(theta0);
            double s0 = Math.Cos(theta) - dot * sinTheta / sinTheta0;
            double s1 = sinTheta / sinTheta0;
            return new Quat(
                s0 * a.W + s1 * b.W,
                s0 * a.X + s1 * b.X,
                s0 * a.Y + s1 * b.Y,
                s0 * a.Z + s1 * b.Z).Normalized();
        }
    }

    public struct Rect2D
    {
        public double X;
        public double Y;
        public double Width;
        public double Height;

        public Rect2D(double x, double y, double width, double height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public double Left => X;
        public double Top => Y;
        public double Right => X + Width;
        public double Bottom => Y + Height;
        public double CenterX => X + Width * 0.5;
        public double CenterY => Y + Height * 0.5;
    }
}
