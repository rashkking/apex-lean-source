using UnityEngine;
namespace ApexLean.Gameplay
{
    /// Procedural bike animation (user 2026-12-26: "motornya dibikin
    /// beneran gerak jangan cuma 3d gerak" + "ban gerak pas mau ngerem").
    /// Wheels spin at true ground speed (omega = v/r), front assembly
    /// counter-steers then follows steer, fork dives / rear squats with
    /// suspension state, front tyre squashes under braking load, engine
    /// vibration grows with RPM. Visual layer only: physics untouched
    /// (game_feel_juice: juice never changes physics/collision).
    public sealed class BikeAnimator : MonoBehaviour
    {
        Transform _frontPivot, _rearPivot, _bikeVisual;
        Vector3 _bikeBasePos;
        float _spinF, _spinR, _radiusF = 0.30f, _radiusR = 0.31f, _time;
        public float WheelDegF { get { return _spinF * Mathf.Rad2Deg % 360f; } }
        public float WheelDegR { get { return _spinR * Mathf.Rad2Deg % 360f; } }
        public float WheelRadPerSecF, ForkYawDeg, DiveMeters;

        static Transform FindDeep(Transform t, string name)
        {
            if (t == null) return null;
            if (t.name == name) return t;
            foreach (Transform c in t) { Transform r = FindDeep(c, name); if (r != null) return r; }
            return null;
        }

        /// SuperGP wheel pivots sit at the model origin with baked-offset
        /// meshes, so spinning them directly would orbit the wheel.
        /// Re-pivot each wheel at its measured axle (renderer bounds
        /// centre in lean-group space), preserving world transform.
        Transform Repivot(Transform leanG, Transform wheel, out float radius)
        {
            radius = 0.30f;
            if (wheel == null) return null;
            var rends = wheel.GetComponentsInChildren<Renderer>(true);
            if (rends.Length == 0) return null;
            // Axle = TYRE bounds centre only. Whole-wheel bounds include
            // fork/brake meshes and offset the pivot, so the wheel
            // orbited (playtest "ban aneh" + bounce).
            Bounds b = rends[0].bounds; bool foundTyre = false;
            foreach (var r in rends)
            {
                string rn = r.gameObject.name.ToLowerInvariant();
                if (rn.Contains("tyre") || rn.Contains("tire"))
                { b = r.bounds; foundTyre = true; break; }
            }
            if (!foundTyre) foreach (var r in rends) b.Encapsulate(r.bounds);
            Vector3 centreLocal = leanG.InverseTransformPoint(b.center);
            radius = Mathf.Max(0.15f, b.size.y * 0.5f);
            var pivot = new GameObject(wheel.name + "_spin").transform;
            pivot.SetParent(leanG, false);
            pivot.localPosition = centreLocal;
            wheel.SetParent(pivot, true);
            return pivot;
        }

        public void Bind(Transform leanG, GameObject bike)
        {
            _bikeVisual = bike.transform;
            _bikeBasePos = _bikeVisual.localPosition;
            _frontPivot = Repivot(leanG, FindDeep(bike.transform, "front_wheel"), out _radiusF);
            _rearPivot = Repivot(leanG, FindDeep(bike.transform, "rear_wheel"), out _radiusR);
            // rival clones arrive with spin pivots already on lean
            if (_frontPivot == null) { _frontPivot = leanG.Find("front_wheel_spin"); _radiusF = 0.30f; }
            if (_rearPivot == null) { _rearPivot = leanG.Find("rear_wheel_spin"); _radiusR = 0.31f; }
            Debug.Log("[ApexLean] BikeAnimator bound front=" + (_frontPivot != null)
                + " rear=" + (_rearPivot != null) + " rF=" + _radiusF.ToString("0.00")
                + " rR=" + _radiusR.ToString("0.00"));
        }

        /// steer -1..1 (+right), brakeIn/throttleIn/rpm 0..1,
        /// suspF/suspR -1..1 (physics), loadF 0..1 front weight.
        public void Apply(float dt, float speedKmh, float steer, float brakeIn,
            float throttleIn, float rpm, float suspF, float suspR, float loadF, float lean)
        {
            _time += dt;
            float v = speedKmh / 3.6f;
            // True rolling: omega = v / r. Under braking the spin decays
            // exactly with ground speed (no fake constant rotation).
            WheelRadPerSecF = v / _radiusF;
            _spinF += WheelRadPerSecF * dt;
            _spinR += v / _radiusR * dt;
            // Steering visual: counter-steer flick opposite at speed,
            // then the fork follows into the turn; big angle at low speed.
            float speed01 = Mathf.Clamp01(speedKmh / 160f);
            ForkYawDeg = steer * Mathf.Lerp(16f, 5f, speed01)
                       - Mathf.Sign(steer) * Mathf.Min(Mathf.Abs(steer), 1f) * 3.5f * speed01
                           * Mathf.Clamp01(Mathf.Abs(lean) * 2f);
            if (_frontPivot != null)
            {
                _frontPivot.localRotation = Quaternion.Euler(0f, ForkYawDeg, 0f)
                    * Quaternion.Euler(_spinF * Mathf.Rad2Deg, 0f, 0f);
                // NO pivot scale squash: scale axes rotate with the spin,
                // making the tyre an oscillating ellipse (playtest
                // "ban aneh" + "naik turun" bounce ~26 mm peak-peak).
                // Load is shown by fork dive on the body instead.
                _frontPivot.localScale = Vector3.one;
            }
            if (_rearPivot != null)
            {
                _rearPivot.localRotation = Quaternion.Euler(_spinR * Mathf.Rad2Deg, 0f, 0f);
                _rearPivot.localScale = Vector3.one; // see front: no rotating squash
            }
            if (_bikeVisual != null)
            {
                // Fork dive / rear squat body motion + engine vibration
                // (tiny, RPM-scaled; camera never inherits it).
                DiveMeters = -0.020f * Mathf.Max(suspF, 0f) + 0.011f * Mathf.Max(suspR, 0f);
                float vib = Mathf.Sin(_time * (55f + rpm * 95f)) * 0.0007f * (0.25f + rpm)
                          + Mathf.Sin(_time * 23f) * 0.0005f * Mathf.Clamp01(speedKmh / 200f);
                _bikeVisual.localPosition = _bikeBasePos + new Vector3(0f, DiveMeters + vib, 0f);
                // body pitch: nose dive under braking, squat on drive
                float pitchDeg = brakeIn * 1.6f - throttleIn * Mathf.Clamp01(speedKmh / 180f) * 1.1f;
                _bikeVisual.localRotation = Quaternion.Euler(pitchDeg, 0f, 0f);
            }
        }
    }
}
