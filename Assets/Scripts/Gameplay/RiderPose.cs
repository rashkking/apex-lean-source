using UnityEngine;
namespace ApexLean.Gameplay
{
    /// Procedural rider animation. Hero rider_hero.glb meshes are flat
    /// under RiderRig (no skinning), so Bind() re-groups them at runtime
    /// into upper-body / legL / legR pivots measured from renderer
    /// bounds, then Apply() drives: progressive hang-off, inside knee
    /// out, head counter-roll toward apex, high-speed tuck, brake brace,
    /// exit climb-back, MotoGP foot-dab under braking (inside leg drops
    /// toward asphalt, rises again), breathing/micro-sway on straights.
    /// Rival rider.glb keeps its rider_upper/rider_legL/R pivots.
    /// Contact points (seat/grip/peg) are the v4.1 measured values;
    /// pivot angles stay small so hands/boots stay near grip/peg.
    public sealed class RiderPose : MonoBehaviour
    {
        Transform _upper, _legL, _legR;
        Vector3 _upperBase, _legLBase, _legRBase;
        bool _hero;
        float _exitS, _dab, _time, _leanS, _hangS, _phase;
        public float CrashAmt, LaunchAmt, WobbleAmt; // Stage D, set by bootstrap
        float _crashPhase;
        public float FootDab { get { return _dab; } }

        static readonly string[] UpperMeshes = {
            "back_plate","chest_mesh","chest_protector","elbow_padL","elbow_padR",
            "elbow_sliderL","elbow_sliderR","forearmL_mesh","forearmR_mesh",
            "gloveL","gloveR","helmet","helmet_spoiler","helmet_stripe",
            "neck_mesh","pelvis_mesh","shoulder_padL","shoulder_padR",
            "speed_hump","torso","upperArmL_mesh","upperArmR_mesh","visor" };
        static readonly string[] LegLMeshes = {
            "boot_cuffL","bootL","knee_sliderL","kneeL_mesh","shinL_mesh",
            "thighL_mesh","toe_sliderL" };
        static readonly string[] LegRMeshes = {
            "boot_cuffR","bootR","knee_sliderR","kneeR_mesh","shinR_mesh",
            "thighR_mesh","toe_sliderR" };

        static Transform FindDeep(Transform t, string name)
        {
            if (t == null) return null;
            if (t.name == name) return t;
            foreach (Transform c in t) { Transform r = FindDeep(c, name); if (r != null) return r; }
            return null;
        }

        Transform MakePivot(Transform root, string pivotName, string[] meshes, string anchorMesh)
        {
            Transform anchor = FindDeep(root, anchorMesh);
            if (anchor == null) return null;
            var rend = anchor.GetComponentInChildren<Renderer>(true);
            Vector3 centre = rend != null ? rend.bounds.center : anchor.position;
            var pivot = new GameObject(pivotName).transform;
            pivot.SetParent(root, false);
            pivot.position = centre;
            foreach (string m in meshes)
            {
                Transform t = FindDeep(root, m);
                if (t != null && t != pivot) t.SetParent(pivot, true);
            }
            return pivot;
        }

        public void Bind(Transform riderRoot)
        {
            _phase = (GetInstanceID() & 0xFF) * 0.37f; // per-rider alive offset
            if (FindDeep(riderRoot, "RiderRig") != null)
            {
                _hero = true;
                _upper = MakePivot(riderRoot, "rider_upper_anim", UpperMeshes, "pelvis_mesh");
                _legL = MakePivot(riderRoot, "rider_legL_anim", LegLMeshes, "thighL_mesh");
                _legR = MakePivot(riderRoot, "rider_legR_anim", LegRMeshes, "thighR_mesh");
                Debug.Log("[ApexLean] RiderPose hero groups upper=" + (_upper != null)
                    + " legL=" + (_legL != null) + " legR=" + (_legR != null));
            }
            else
            {
                _upper = FindDeep(riderRoot, "rider_upper");
                _legL = FindDeep(riderRoot, "rider_legL");
                _legR = FindDeep(riderRoot, "rider_legR");
            }
            if (_upper != null) _upperBase = _upper.localPosition;
            if (_legL != null) _legLBase = _legL.localPosition;
            if (_legR != null) _legRBase = _legR.localPosition;
        }

        /// lean + = right. drive/brakeIn 0..1, steer -1..1.
        public void Apply(float lean, float speedKmh, float drive, float brakeIn, float steer, float dt)
        {
            _time += dt;
            // Stage D smooth hang-off transitions: body follows lean with
            // a short lag so direction changes read as weight shift, not snap
            float kS = dt > 0f ? 1f - Mathf.Exp(-dt * 5.5f) : 1f;
            _leanS += (lean - _leanS) * kS;
            _crashPhase += dt * (4f + CrashAmt * 7f);
            float tuck = Mathf.Clamp01((speedKmh - 90f) / 190f);
            float leanAbs = Mathf.Min(Mathf.Abs(lean), 1.05f);
            float exit = drive * Mathf.Max(0f, 1f - leanAbs * 1.15f);
            _exitS += (exit - _exitS) * Mathf.Min(1f, dt * 3.5f);
            float hang = _leanS * (1f - 0.5f * _exitS);
            // Foot dab: hard braking before the corner, inside leg drops
            // (MotoGP style), rises as lean builds or brake releases.
            float dabTarget = (brakeIn > 0.32f && speedKmh > 55f && speedKmh < 240f
                               && leanAbs < 0.62f)
                ? Mathf.Clamp01((brakeIn - 0.32f) * 2.2f) * (1f - leanAbs * 1.1f) : 0f;
            _dab += (dabTarget - _dab) * Mathf.Min(1f, dt * 5f);
            float dabSide = Mathf.Abs(steer) > 0.15f ? Mathf.Sign(steer)
                          : Mathf.Abs(lean) > 0.12f ? Mathf.Sign(lean) : -1f; // default left
            // Breathing + micro-sway, strongest upright on straights.
            float calm = 1f - Mathf.Clamp01(leanAbs * 1.6f);
            float breath = Mathf.Sin(_time * 2.3f + _phase) * 0.006f * calm;
            float sway = Mathf.Sin(_time * 1.6f + _phase * 1.7f) * 0.012f * calm * Mathf.Clamp01(speedKmh / 120f);
            float look = Mathf.Sin(_time * 0.55f + _phase) * 0.05f * calm; // head scan on straights

            if (_upper != null)
            {
                float pitch = _hero
                    ? (tuck * 0.10f - brakeIn * 0.055f + drive * 0.025f - _exitS * 0.04f)
                    : (0.18f + tuck * 0.10f - brakeIn * 0.07f + drive * 0.03f - _exitS * 0.04f);
                // Stage D: launch crouch (head down, body forward over tank),
                // crash tumble (roll/pitch oscillation decaying with speed),
                // rival wobble shake after contact
                float tumble = CrashAmt * Mathf.Sin(_crashPhase * 2.1f) * 0.55f;
                float tumblePitch = CrashAmt * Mathf.Sin(_crashPhase * 1.7f + 1.2f) * 0.45f;
                float wob = WobbleAmt * Mathf.Sin(_time * 24f) * 0.10f;
                _upper.localRotation = Quaternion.Euler(
                    Mathf.Rad2Deg * (pitch + LaunchAmt * 0.16f + tumblePitch),
                    Mathf.Rad2Deg * (_leanS * 0.68f + wob + look),     // head/body toward apex + scan
                    Mathf.Rad2Deg * (hang * 0.28f + sway + tumble + wob)); // less counter-roll: torso stays inside
                Vector3 p = _upperBase;
                p.x += hang * (_hero ? 0.46f : 0.48f)                  // hang off inside, readable
                     + CrashAmt * Mathf.Sign(lean != 0f ? lean : 1f) * 0.30f; // rider separates
                p.y += (_hero ? 0f : 1f - _upperBase.y) - leanAbs * 0.045f + _exitS * 0.03f + breath
                     - LaunchAmt * 0.05f
                     + CrashAmt * Mathf.Abs(Mathf.Sin(_crashPhase * 1.9f)) * 0.16f; // tumble bounce
                p.z += (_hero ? 0f : -0.28f - _upperBase.z) + tuck * 0.07f + _exitS * 0.03f + brakeIn * 0.035f
                     + LaunchAmt * 0.10f;
                _upper.localPosition = p;
            }
            float knee = 0.14f + 0.68f * Mathf.Min(Mathf.Abs(_leanS) * 1.2f, 1f) * (1f - 0.55f * _exitS); // knee out/down
            float flail = CrashAmt * Mathf.Sin(_crashPhase * 2.6f) * 0.5f;
            ApplyLeg(_legL, _legLBase, -1f, _leanS, knee, dabSide < 0f ? _dab : 0f, flail);
            ApplyLeg(_legR, _legRBase, 1f, _leanS, knee, dabSide > 0f ? _dab : 0f, -flail);
        }

        void ApplyLeg(Transform leg, Vector3 basePos, float side, float lean, float knee, float dab, float flail = 0f)
        {
            if (leg == null) return;
            bool inside = Mathf.Sign(lean) == side && Mathf.Abs(lean) > 0.05f;
            float basePitch = _hero ? 0f : 0.28f;
            leg.localRotation = Quaternion.Euler(
                Mathf.Rad2Deg * (basePitch + dab * 0.45f + flail),     // dab/flail swing
                Mathf.Rad2Deg * (inside ? lean * 0.60f : 0f),
                Mathf.Rad2Deg * (side * 0.18f * (_hero ? 0f : 1f)
                    + (inside ? lean * knee : lean * 0.08f)
                    + side * dab * 0.22f + flail * 0.6f));
            Vector3 p = basePos;
            p.y -= dab * 0.24f;                                         // foot drops toward asphalt
            p.x += side * dab * 0.15f + CrashAmt * side * 0.12f;
            leg.localPosition = p;
        }
    }
}
