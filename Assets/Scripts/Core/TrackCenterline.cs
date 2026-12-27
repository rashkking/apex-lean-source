using System;
using System.Collections.Generic;
namespace ApexLean.Core
{
    /// Centerline extracted from the Jerez GLB (centerline.json, step 8 m).
    /// Used ONLY for off-track, lap progress, minimap and rival rail;
    /// the player bike has its own heading/position (v3.2 rule).
    public sealed class TrackCenterline
    {
        public float Step = 8f;
        public readonly List<float[]> Points = new List<float[]>(); // x,y,z
        public float LapLength { get { return Points.Count * Step; } }

        public struct Nearest { public int Index; public float Along, Lat, Y, Heading; }

        public Nearest FindNearest(float x, float z, int hint)
        {
            int n = Points.Count;
            if (n == 0) return new Nearest();
            float bestD2 = float.MaxValue; Nearest best = new Nearest();
            for (int k = -36; k <= 36; k++)
            {
                int i = ((hint + k) % n + n) % n;
                float[] a = Points[i], b = Points[(i + 1) % n];
                float abx = b[0] - a[0], abz = b[2] - a[2];
                float len2 = abx * abx + abz * abz; if (len2 < 1e-6f) len2 = 1f;
                float t = ((x - a[0]) * abx + (z - a[2]) * abz) / len2;
                t = Math.Max(0f, Math.Min(1f, t));
                float cx = a[0] + abx * t, cz = a[2] + abz * t;
                float dx = x - cx, dz = z - cz, d2 = dx * dx + dz * dz;
                if (d2 < bestD2)
                {
                    float hs = (float)Math.Atan2(abx, abz);
                    bestD2 = d2;
                    best = new Nearest { Index = i, Along = (i + t) * Step, Heading = hs,
                        Lat = dx * (float)Math.Cos(hs) - dz * (float)Math.Sin(hs), // dot with Unity right (cos,-sin)
                        Y = a[1] + (b[1] - a[1]) * t };
                }
            }
            return best;
        }

        public float CurvatureAt(float dist)
        {
            int n = Points.Count;
            if (n == 0) return 0f;
            int i = (int)Math.Floor(Wrap(dist) / Step) % n;
            float[] a = Points[(i - 2 + n) % n], b = Points[i], c = Points[(i + 2) % n];
            float h1 = (float)Math.Atan2(b[0] - a[0], b[2] - a[2]);
            float h2 = (float)Math.Atan2(c[0] - b[0], c[2] - b[2]);
            float dh = h2 - h1;
            while (dh > Math.PI) dh -= 2f * (float)Math.PI;
            while (dh < -Math.PI) dh += 2f * (float)Math.PI;
            return dh / (4f * Step);
        }

        public void Sample(float dist, float lat, out float x, out float y, out float z, out float heading)
        {
            int n = Points.Count;
            if (n == 0) { x = y = z = heading = 0f; return; }
            float d = Wrap(dist);
            int i = (int)Math.Floor(d / Step) % n;
            float t = (d - i * Step) / Step;
            float[] a = Points[i], b = Points[(i + 1) % n];
            float px = a[0] + (b[0] - a[0]) * t, pz = a[2] + (b[2] - a[2]) * t;
            y = a[1] + (b[1] - a[1]) * t;
            heading = (float)Math.Atan2(b[0] - a[0], b[2] - a[2]);
            // lateral + = right of travel direction (matches v4.1 lat sign)
            x = px + (float)Math.Cos(heading) * lat;
            z = pz - (float)Math.Sin(heading) * lat;
        }

        float Wrap(float d)
        {
            float L = LapLength;
            if (L <= 0f) return 0f;
            d %= L; if (d < 0f) d += L;
            return d;
        }
    }
}
