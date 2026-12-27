using UnityEngine;
namespace ApexLean.Gameplay
{
    /// Single chase camera behind the BIKE heading (never centerline),
    /// horizon stable: world does not roll, bike does. Roll is a whisper
    /// (0.045 x lean, v3.2 reference framing). No split camera.
    public sealed class ChaseCamera : MonoBehaviour
    {
        public float Distance = 3.85f, Height = 1.62f, LookAhead = 8.5f;
        // Zoom-fix 2026-12-27: FOV TETAP. Dulu FOV lerp 50->61 ikut
        // speed + lookAhead +5 ikut speed = kamera terasa zoom sendiri
        // tanpa input. Sekarang tidak ada FOV/jarak dinamis ikut speed.
        public const float FixedFov = 54f;
        float _distSm = -1f, _heightSm = -1f; // bike+rider ~40-50% screen height
        public float Trauma; // game_feel_juice: 0..1, decays, offset ~ trauma^2
        float _camHeading, _camLean, _camY; bool _yInit;
        Camera _cam;
        void Awake() { _cam = GetComponent<Camera>(); }

        public void Snap(float heading) { _camHeading = heading; _camLean = 0f; _yInit = false;
            _distSm = Distance; _heightSm = Height;
            if (_cam != null) _cam.fieldOfView = FixedFov; }

        public void Follow(Vector3 bikePos, float heading, float lean, float speedKmh, float dt)
        {
            float dh = Mathf.DeltaAngle(_camHeading * Mathf.Rad2Deg, heading * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            _camHeading += dh * (1f - Mathf.Exp(-dt * 7f));
            _camLean += (lean - _camLean) * (1f - Mathf.Exp(-dt * 5f));
            // Deep lean (58-60 deg): pull back + rise a touch so the whole
            // bike+rider stays in frame at 40-50% screen height, horizon
            // still stable (roll stays a whisper below).
            float leanN = Mathf.Clamp01(Mathf.Abs(_camLean) / 1.05f);
            // jarak/tinggi dihaluskan: ganti setting kamera tidak lompat zoom
            if (_distSm < 0f) { _distSm = Distance; _heightSm = Height; }
            float kSm = 1f - Mathf.Exp(-dt * 4f);
            _distSm += (Distance - _distSm) * kSm;
            _heightSm += (Height - _heightSm) * kSm;
            float back = _distSm + leanN * 0.70f;
            Vector3 fwd = new Vector3(Mathf.Sin(_camHeading), 0f, Mathf.Cos(_camHeading));
            // Vertical follow is damped hard: centreline elevation steps
            // must not bounce the camera (playtest "naik turun").
            if (!_yInit) { _camY = bikePos.y; _yInit = true; }
            _camY += (bikePos.y - _camY) * (1f - Mathf.Exp(-dt * 3.2f));
            Vector3 smoothPos = new Vector3(bikePos.x, _camY, bikePos.z);
            transform.position = smoothPos - fwd * back + Vector3.up * (_heightSm + leanN * 0.42f);
            float lookAhead = LookAhead; // tetap, tidak ikut speed (zoom-fix)
            Vector3 look = smoothPos + fwd * lookAhead + Vector3.up * 0.82f;
            Trauma = Mathf.Max(0f, Trauma - dt * 1.6f);
            if (Trauma > 0.01f)
                transform.position += new Vector3(
                    (Mathf.PerlinNoise(Time.time * 31f, 0f) - 0.5f),
                    (Mathf.PerlinNoise(0f, Time.time * 29f) - 0.5f), 0f) * Trauma * Trauma * 0.35f;
            transform.rotation = Quaternion.LookRotation(look - transform.position, Vector3.up)
                * Quaternion.Euler(0f, 0f, -_camLean * 0.045f * Mathf.Rad2Deg);
            if (_cam != null && _cam.fieldOfView != FixedFov)
                _cam.fieldOfView = FixedFov; // kunci, anti zoom sendiri
        }
    }
}
