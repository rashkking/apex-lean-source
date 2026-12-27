using UnityEngine;
namespace ApexLean.Gameplay
{
    /// unity_scriptableobjects: shared bike tuning asset. Reference, do
    /// not copy; runtime state (speed/lap) never lives here.
    [CreateAssetMenu(menuName = "ApexLean/Bike Tuning", fileName = "BikeTuning")]
    public sealed class BikeTuningSO : ScriptableObject
    {
        [Range(0.5f, 1.8f)] public float SteerSensitivity = 1f;
        [Range(0f, 1f)] public float BrakeBalance = 0.65f;
        public float CameraDistance = 5.4f;
        public float CameraHeight = 1.9f;
        public float RiderScale = 1.08f;
    }
}
