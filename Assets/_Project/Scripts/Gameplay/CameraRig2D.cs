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

    /// <summary>
    /// Fire-and-forget game-feel hooks callable from any gameplay code. Shake goes to the active
    /// <see cref="CameraRig2D"/>; in scenes driven by Cinemachine (no rig) it becomes a Cinemachine impulse.
    /// </summary>
    public static class GameFeel
    {
        /// <summary>
        /// Hit-stop scales global time. Disable it on a networked host/server so the authoritative
        /// simulation is never slowed by one client's impact feedback.
        /// </summary>
        public static bool HitStopEnabled = true;

        /// <summary>Impulse strength (world units) for trauma = 1 when shaking a Cinemachine camera.</summary>
        public static float CinemachineShakeStrength = 0.6f;

        public static void Shake(float trauma)
        {
            if (trauma <= 0f) return;
            if (CameraRig2D.Active != null)
            {
                CameraRig2D.Active.AddTrauma(trauma);
                return;
            }
#if ELDORIA_CINEMACHINE
            CinemachineShakeBridge.Shake(Mathf.Clamp01(trauma) * CinemachineShakeStrength);
#endif
        }

        public static void HitStop(float duration)
        {
            if (CameraRig2D.Active != null) CameraRig2D.Active.HitStop(duration);
            else HitStopDriver.Run(duration);
        }

        /// <summary>Runs hit-stop when no CameraRig2D exists (e.g. Cinemachine scenes).</summary>
        private sealed class HitStopDriver : MonoBehaviour
        {
            private static HitStopDriver instance;
            private float remaining;
            private float previousScale = 1f;

            public static void Run(float duration)
            {
                if (!HitStopEnabled || duration <= 0f) return;
                if (instance == null)
                {
                    var go = new GameObject("GameFeel HitStop") { hideFlags = HideFlags.HideInHierarchy };
                    instance = go.AddComponent<HitStopDriver>();
                }
                if (instance.remaining <= 0f) instance.previousScale = Time.timeScale;
                instance.remaining = Mathf.Max(instance.remaining, duration);
                Time.timeScale = 0.02f;
            }

            private void Update()
            {
                if (remaining <= 0f) return;
                remaining -= Time.unscaledDeltaTime;
                if (remaining <= 0f) Restore();
            }

            private void OnDestroy()
            {
                if (remaining > 0f) Restore();
                if (instance == this) instance = null;
            }

            private void Restore()
            {
                remaining = 0f;
                Time.timeScale = previousScale <= 0.05f ? 1f : previousScale;
            }
        }
    }

#if ELDORIA_CINEMACHINE
    /// <summary>
    /// Turns GameFeel.Shake into a Cinemachine impulse. The listener is added at runtime to the scene's
    /// CinemachineCamera (scene files are not modified), with the defaults Cinemachine's own Reset() uses.
    /// </summary>
    internal static class CinemachineShakeBridge
    {
        private static Unity.Cinemachine.CinemachineImpulseSource source;

        public static void Shake(float force)
        {
            if (force <= 0f) return;
            if (source == null && !Setup()) return;
            source.GenerateImpulseWithVelocity(Random.insideUnitCircle.normalized * force);
        }

        private static bool Setup()
        {
            var cam = Object.FindAnyObjectByType<Unity.Cinemachine.CinemachineCamera>();
            if (cam == null) return false;

            if (cam.GetComponent<Unity.Cinemachine.CinemachineImpulseListener>() == null)
            {
                var listener = cam.gameObject.AddComponent<Unity.Cinemachine.CinemachineImpulseListener>();
                listener.ApplyAfter = Unity.Cinemachine.CinemachineCore.Stage.Noise;
                listener.ChannelMask = 1;
                listener.Gain = 1f;
                listener.Use2DDistance = true;
                listener.UseCameraSpace = true;
                listener.ReactionSettings = new Unity.Cinemachine.CinemachineImpulseListener.ImpulseReaction
                {
                    AmplitudeGain = 1f,
                    FrequencyGain = 1f,
                    Duration = 1f
                };
            }

            var go = new GameObject("GameFeel Impulse Source") { hideFlags = HideFlags.HideInHierarchy };
            source = go.AddComponent<Unity.Cinemachine.CinemachineImpulseSource>();
            source.ImpulseDefinition = new Unity.Cinemachine.CinemachineImpulseDefinition
            {
                ImpulseChannel = 1,
                ImpulseShape = Unity.Cinemachine.CinemachineImpulseDefinition.ImpulseShapes.Bump,
                CustomImpulseShape = new AnimationCurve(),
                ImpulseDuration = 0.2f,
                ImpulseType = Unity.Cinemachine.CinemachineImpulseDefinition.ImpulseTypes.Uniform,
                DissipationDistance = 100f,
                DissipationRate = 0.25f,
                PropagationSpeed = 343f
            };
            return true;
        }
    }
#endif
}
