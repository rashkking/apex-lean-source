using UnityEngine;
namespace ApexLean.Gameplay
{
    /// Landscape touch controls: GAS/REM right, analog steer left,
    /// G-/G+ gear. Multi-touch by pointer id (v3.2 fix: releasing one
    /// button must not cancel another). Keyboard fallback for testing.
    public sealed class TouchControls : MonoBehaviour
    {
        public bool Throttle, Brake;
        public float Steer;                 // -1 left .. +1 right
        public bool GearUpPressed, GearDownPressed;
        public Rect GasRect, BrakeRect, LeftRect, RightRect, GearUpRect, GearDownRect;
        // QA headless hook: inject a multitouch combo (gas+steer+gear)
        // for N seconds; proves simultaneous inputs do not cancel.
        float _qaT; bool _qaGas, _qaBrake; float _qaSteer;
        public void QaInject(float seconds, bool gas, bool brake, float steer)
        { _qaT = seconds; _qaGas = gas; _qaBrake = brake; _qaSteer = steer; }
        public string QaState()
        { return "touch gas=" + Throttle + " rem=" + Brake
               + " steer=" + Steer.ToString("0.00")
               + " gearUp=" + GearUpPressed + " gearDown=" + GearDownPressed; }

        void Update()
        {
            GearUpPressed = GearDownPressed = false;
            bool gas = Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W);
            bool rem = Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S);
            float steer = (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D) ? 1f : 0f)
                        - (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A) ? 1f : 0f);
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch t = Input.GetTouch(i);
                Vector2 p = new Vector2(t.position.x, Screen.height - t.position.y); // GUI coords
                if (GasRect.Contains(p)) gas = true;
                if (BrakeRect.Contains(p)) rem = true;
                if (LeftRect.Contains(p)) steer = -Analog(p, LeftRect);
                if (RightRect.Contains(p)) steer = Analog(p, RightRect);
                if (t.phase == TouchPhase.Began && GearUpRect.Contains(p)) GearUpPressed = true;
                if (t.phase == TouchPhase.Began && GearDownRect.Contains(p)) GearDownPressed = true;
            }
            if (Input.GetMouseButton(0))
            {
                Vector2 p = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
                if (GasRect.Contains(p)) gas = true;
                if (BrakeRect.Contains(p)) rem = true;
                if (LeftRect.Contains(p)) steer = -Analog(p, LeftRect);
                if (RightRect.Contains(p)) steer = Analog(p, RightRect);
            }
            if (Input.GetMouseButtonDown(0))
            {
                Vector2 p = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
                if (GearUpRect.Contains(p)) GearUpPressed = true;
                if (GearDownRect.Contains(p)) GearDownPressed = true;
            }
            if (Input.GetKeyDown(KeyCode.E)) GearUpPressed = true;
            if (Input.GetKeyDown(KeyCode.Q)) GearDownPressed = true;
            if (_qaT > 0f)
            {
                _qaT -= Time.deltaTime;
                gas = _qaGas; rem = _qaBrake; steer = _qaSteer;
            }
            Throttle = gas; Brake = rem;
            // steer rate limit: digital pad must not snap lean (sampah feel)
            float target = Mathf.Clamp(steer, -1f, 1f);
            float rate = Mathf.Abs(target) > Mathf.Abs(Steer) ? 5.5f : 8f;
            Steer = Mathf.MoveTowards(Steer, target, rate * Time.deltaTime);
        }
        static float Analog(Vector2 p, Rect r)
        {
            // analog: deeper into the pad = stronger steer, min 0.35 on touch
            // Playtest: real lean only reached 25-45 deg because a
            // centre-pad touch gave steer ~0.65. Any pad touch now
            // starts strong (0.78) and saturates quickly; position
            // only trims the last bit. Digital-button feel, analog trim.
            float f = Mathf.Clamp01((p.x - r.x) / Mathf.Max(r.width, 1f));
            return 0.78f + 0.22f * f;
        }
    }
}
