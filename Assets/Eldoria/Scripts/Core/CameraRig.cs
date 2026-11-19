using UnityEngine;

namespace Eldoria
{
    /// <summary>
    /// Smoothed follow camera with screen shake and hit-stop. Orthographic size targets the 480×270 reference resolution
    /// at 16 PPU (GDD 6.1: 4× integer scaling to 1920×1080).
    /// </summary>
    public class CameraRig : MonoBehaviour
    {
        public static CameraRig I;
        public Camera cam;
        public Transform target;
        static float shakeTime, shakeAmp;
        static float hitStop;
        Vector3 vel;

        public static CameraRig Create()
        {
            var cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera");
                go.tag = "MainCamera";
                cam = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
            }
            if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
            cam.orthographic = true;
            cam.orthographicSize = 270f / Art.PPU / 2f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Pal.Void;
            cam.transform.position = new Vector3(0, 0, -10);
            var rig = cam.gameObject.GetComponent<CameraRig>();
            if (rig == null) rig = cam.gameObject.AddComponent<CameraRig>();
            rig.cam = cam;
            I = rig;
            Object.DontDestroyOnLoad(cam.gameObject);
            return rig;
        }

        public static void Shake(float time, float amp)
        {
            if (Game.I != null && !Game.I.settings.screenShake) return;
            shakeTime = Mathf.Max(shakeTime, time);
            shakeAmp = Mathf.Max(shakeAmp, amp);
        }

        /// <summary>Brief hit-stop freeze for heavy impacts (game feel).</summary>
        public static void HitStop(float seconds) { hitStop = Mathf.Max(hitStop, seconds); }

        public void Snap()
        {
            if (target == null) return;
            transform.position = new Vector3(target.position.x, target.position.y + 0.5f, -10);
            vel = Vector3.zero;
        }

        void Update()
        {
            if (hitStop > 0f)
            {
                hitStop -= Time.unscaledDeltaTime;
                Time.timeScale = hitStop > 0f ? 0.05f : 1f;
            }
        }

        void LateUpdate()
        {
            if (target != null)
            {
                float smooth = Game.I != null ? Game.I.settings.cameraSmoothing : 0.6f;
                Vector3 desired = new Vector3(target.position.x, target.position.y + 0.5f, -10);
                // slight look-ahead toward the mouse aim for skill-shot readability
                if (Game.I != null && Game.I.player != null && Game.I.player.transform == target)
                {
                    Vector2 look = Game.I.player.aimPoint - (Vector2)target.position;
                    desired += (Vector3)Vector2.ClampMagnitude(look * 0.12f, 1.5f);
                }
                float smoothTime = Mathf.Lerp(0.01f, 0.35f, smooth);
                Vector3 p = Vector3.SmoothDamp(transform.position, desired, ref vel, smoothTime, Mathf.Infinity, Time.unscaledDeltaTime);
                p.z = -10;
                transform.position = p;
            }
            if (shakeTime > 0f)
            {
                shakeTime -= Time.unscaledDeltaTime;
                transform.position += (Vector3)(Random.insideUnitCircle * shakeAmp);
                if (shakeTime <= 0f) shakeAmp = 0f;
            }
        }

        public Vector2 ScreenToWorld(Vector2 screen)
        {
            var w = cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, 10f));
            return new Vector2(w.x, w.y);
        }
    }
}
