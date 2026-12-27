using System;
namespace ApexLean.Core
{
    /// Manual two-bone IK (law of cosines) for arm->grip and leg->footpeg.
    /// Used until Animation Rigging + a properly skinned rider land; the
    /// current GLB rider has no skeleton, so contact targets are solved in
    /// bike-local space and applied to pivot nodes (measured, v4.1 laporan).
    public static class TwoBoneIk
    {
        public struct Vec { public float X, Y, Z;
            public Vec(float x, float y, float z) { X = x; Y = y; Z = z; }
            public static Vec operator +(Vec a, Vec b) { return new Vec(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
            public static Vec operator -(Vec a, Vec b) { return new Vec(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
            public static Vec operator *(Vec a, float s) { return new Vec(a.X * s, a.Y * s, a.Z * s); }
            public float Length { get { return (float)Math.Sqrt(X * X + Y * Y + Z * Z); } }
            public Vec Normalized { get { float l = Length; return l < 1e-6f ? new Vec(0, 0, 1) : this * (1f / l); } }
            public static float Dot(Vec a, Vec b) { return a.X * b.X + a.Y * b.Y + a.Z * b.Z; }
            public static Vec Cross(Vec a, Vec b) { return new Vec(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X); }
        }

        /// Returns the mid joint (elbow/knee) position for root->target with
        /// segment lengths l1/l2 and a pole direction (elbow down/back,
        /// knee out/forward). Target is clamped to reachable range so the
        /// hand/foot never detaches: contact wins over exact pose.
        public static Vec SolveMid(Vec root, Vec target, float l1, float l2, Vec poleDir)
        {
            Vec toTarget = target - root;
            float dist = Math.Max(0.01f, Math.Min(toTarget.Length, (l1 + l2) * 0.999f));
            Vec dir = toTarget.Normalized;
            float cosA = (l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist);
            cosA = Math.Max(-1f, Math.Min(1f, cosA));
            float proj = l1 * cosA;
            float height = (float)Math.Sqrt(Math.Max(l1 * l1 - proj * proj, 0f));
            Vec pole = poleDir - dir * Vec.Dot(poleDir, dir);
            if (pole.Length < 1e-5f) pole = Vec.Cross(dir, new Vec(0, 1, 0));
            return root + dir * proj + pole.Normalized * height;
        }
    }
}
