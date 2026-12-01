using UnityEngine;

namespace Eldoria.Gameplay
{
    /// <summary>
    /// Top-down follow camera with aim look-ahead, trauma-based screen shake and hit-stop (game feel).
    /// Put it on the Main Camera and assign the local player as target.
    /// </summary>
    [DisallowMultipleComponent]
    public class CameraRig2D : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [Tooltip("Camera Follow Smoothing (ESC settings). 0 = locked to target.")]
        [SerializeField, Range(0f, 0.5f)] private float followSmoothing = 0.12f;
        [Tooltip("How far (units) the camera leans toward the aim direction.")]
        [SerializeField, Min(0f)] private float aimLookAhead = 1.2f;

        [Header("Shake")]
        [SerializeField, Min(0f)] private float maxShakeOffset = 0.5f;
        [SerializeField, Min(0f)] private float maxShakeRoll = 2f;
        [SerializeField, Min(0f)] private float traumaDecay = 1.6f;
        [SerializeField, Min(0f)] private float shakeFrequency = 25f;

        private static CameraRig2D active;
        private Vector3 velocity;
        private Vector3 basePosition;
        private float trauma;
        private float seed;
        private float hitStopRemaining;
        private float timeScaleBeforeHitStop = 1f;

        public Transform Target { get => target; set => target = value; }
        public Vector2 AimDirection { get; set; }
        public float FollowSmoothing { get => followSmoothing; set => followSmoothing = Mathf.Clamp(value, 0f, 0.5f); }
        public float Trauma => trauma;

        private void OnEnable()
        {
            active = this;
            seed = Random.value * 100f;
            basePosition = transform.position;
        }

        private void OnDisable()
        {
            if (active == this) active = null;
            EndHitStop();
        }

        /// <summary>Adds screen-shake trauma in [0,1]; shake strength scales with trauma².</summary>
        public void AddTrauma(float amount)
        {
            trauma = Mathf.Clamp01(trauma + amount);
        }

        /// <summary>Freezes the simulation for a few frames on heavy impacts.</summary>
        public void HitStop(float duration)
        {
            if (!GameFeel.HitStopEnabled || duration <= 0f) return;
            if (hitStopRemaining <= 0f) timeScaleBeforeHitStop = Time.timeScale;
            hitStopRemaining = Mathf.Max(hitStopRemaining, duration);
            Time.timeScale = 0.02f;
        }

        public void SnapToTarget()
        {
            if (target == null) return;
            basePosition = new Vector3(target.position.x, target.position.y, transform.position.z);
            velocity = Vector3.zero;
            transform.position = basePosition;
        }

        private void Update()
        {
            if (hitStopRemaining > 0f)
            {
                hitStopRemaining -= Time.unscaledDeltaTime;
                if (hitStopRemaining <= 0f) EndHitStop();
            }
        }

        private void LateUpdate()
        {
            if (target != null)
            {
                Vector3 desired = target.position + (Vector3)(AimDirection * aimLookAhead);
                desired.z = transform.position.z;
                basePosition = followSmoothing <= 0f
                    ? desired
                    : Vector3.SmoothDamp(basePosition, desired, ref velocity, followSmoothing, Mathf.Infinity, Time.unscaledDeltaTime);
            }

            float shake = trauma * trauma;
            float t = Time.unscaledTime * shakeFrequency;
            Vector3 offset = new Vector3(
                (Mathf.PerlinNoise(seed, t) * 2f - 1f) * maxShakeOffset * shake,
                (Mathf.PerlinNoise(seed + 1f, t) * 2f - 1f) * maxShakeOffset * shake,
                0f);
            float roll = (Mathf.PerlinNoise(seed + 2f, t) * 2f - 1f) * maxShakeRoll * shake;

            transform.SetPositionAndRotation(basePosition + offset, Quaternion.Euler(0f, 0f, roll));
            trauma = Mathf.Max(0f, trauma - traumaDecay * Time.unscaledDeltaTime);
        }

        private void EndHitStop()
        {
            if (hitStopRemaining > 0f || Time.timeScale < 0.05f)
            {
                Time.timeScale = timeScaleBeforeHitStop <= 0.05f ? 1f : timeScaleBeforeHitStop;
            }
            hitStopRemaining = 0f;
        }

        internal static CameraRig2D Active => active;
    }

    /// <summary>Fire-and-forget game-feel hooks callable from any gameplay code.</summary>
    public static class GameFeel
    {
        /// <summary>
        /// Hit-stop scales global time. Disable it on a networked host/server so the authoritative
        /// simulation is never slowed by one client's impact feedback.
        /// </summary>
        public static bool HitStopEnabled = true;

        public static void Shake(float trauma)
        {
            if (trauma > 0f && CameraRig2D.Active != null) CameraRig2D.Active.AddTrauma(trauma);
        }

        public static void HitStop(float duration)
        {
            if (CameraRig2D.Active != null) CameraRig2D.Active.HitStop(duration);
        }
    }
}
