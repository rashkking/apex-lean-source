using System;
namespace ApexLean.Core
{
    /// Bike setup + rider aids. Ported 1:1 from Apex Lean v4.1 (Three.js)
    /// SETUP/PWR_MAP/EBS_MAP/GEARING_* so handling feel does not regress.
    [Serializable]
    public sealed class BikeSetup
    {
        public int Tcs = 2, Aw = 2, Ebs = 2, Pwr = 3;      // levels 0..3
        public float BrakeBalance = 0.65f;                  // front share
        public int Gearing = 1;                             // 0 short,1 std,2 long
        public float SteerSensitivity = 1.0f;
        public bool AutoGear = true;
        public bool GyroSteer = false;

        public static readonly float[] PwrMap = { 0.72f, 0.85f, 0.93f, 1.0f };
        public static readonly float[] EbsMap = { 1.25f, 1.0f, 0.7f, 0.4f };
        public static readonly float[] GearingTop = { 0.93f, 1.0f, 1.06f };
        public static readonly float[] GearingAcc = { 1.09f, 1.0f, 0.94f };
        public static readonly float[] TcsAuthority = { 0f, 0.35f, 0.6f, 0.82f };
        public static readonly float[] AwCapKmh2 = { 30f, 25f, 21f, 17f };

        public void ClampAll()
        {
            Tcs = Clamp(Tcs, 0, 3); Aw = Clamp(Aw, 0, 3);
            Ebs = Clamp(Ebs, 0, 3); Pwr = Clamp(Pwr, 0, 3);
            Gearing = Clamp(Gearing, 0, 2);
            BrakeBalance = Math.Max(0.45f, Math.Min(0.85f, BrakeBalance));
            SteerSensitivity = Math.Max(0.5f, Math.Min(1.8f, SteerSensitivity));
        }
        static int Clamp(int v, int a, int b) { return Math.Max(a, Math.Min(b, v)); }
    }
}
