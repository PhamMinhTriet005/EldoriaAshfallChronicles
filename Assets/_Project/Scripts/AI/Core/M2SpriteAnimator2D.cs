using System;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Shared flipbook helper and Craftpix spike-cycle frame mapper.
    /// </summary>
    public class M2SpriteAnimator2D : MonoBehaviour
    {
        private SpriteRenderer targetRenderer;
        private Sprite[] currentFrames;
        private float fps = 8f;
        private float elapsed;
        private bool loop = true;
        private bool playing;
        private Action onComplete;

        public void Bind(SpriteRenderer sr)
        {
            targetRenderer = sr;
        }

        public void PlayLoop(Sprite[] frames, float frameRate = 8f)
        {
            if (frames == null || frames.Length == 0) return;
            if (playing && loop && ReferenceEquals(currentFrames, frames))
            {
                fps = Mathf.Max(1f, frameRate);
                return;
            }
            currentFrames = frames;
            fps = Mathf.Max(1f, frameRate);
            loop = true;
            elapsed = 0f;
            playing = true;
            onComplete = null;
            ApplyFrame(0);
        }

        public void PlayOnce(Sprite[] frames, float frameRate = 10f, Action completeCb = null)
        {
            if (frames == null || frames.Length == 0)
            {
                completeCb?.Invoke();
                return;
            }
            currentFrames = frames;
            fps = Mathf.Max(1f, frameRate);
            loop = false;
            elapsed = 0f;
            playing = true;
            onComplete = completeCb;
            ApplyFrame(0);
        }

        public void SetFrame(Sprite[] frames, int index)
        {
            playing = false;
            if (frames == null || frames.Length == 0) return;
            currentFrames = frames;
            ApplyFrame(Mathf.Clamp(index, 0, frames.Length - 1));
        }

        private void Update()
        {
            if (!playing || currentFrames == null || currentFrames.Length == 0) return;

            elapsed += Time.deltaTime;
            int idx = (int)(elapsed * fps);
            if (loop)
            {
                idx %= currentFrames.Length;
                ApplyFrame(idx);
            }
            else if (idx >= currentFrames.Length)
            {
                ApplyFrame(currentFrames.Length - 1);
                playing = false;
                Action cb = onComplete;
                onComplete = null;
                cb?.Invoke();
            }
            else
            {
                ApplyFrame(idx);
            }
        }

        private void ApplyFrame(int index)
        {
            if (targetRenderer != null && currentFrames != null && index >= 0 && index < currentFrames.Length && currentFrames[index] != null)
            {
                targetRenderer.sprite = currentFrames[index];
            }
        }

        /// <summary>
        /// Maps DungeonTrapHazard state to Craftpix Spike Trap frame 0..4:
        /// 0 = retracted holes, 1 = tips peeking, 2 = half extended, 3 = rising spikes, 4 = full extended spikes.
        /// </summary>
        public static int ComputeSpikeFrameIndex(bool telegraphActive, float telegraphProgress01, float activeElapsed, float activeHoldDuration, float retractDuration)
        {
            if (telegraphActive)
            {
                float p = Mathf.Clamp01(telegraphProgress01);
                return p < 0.55f ? 1 : 2;
            }

            if (activeElapsed >= 0f && activeElapsed < activeHoldDuration + retractDuration)
            {
                if (activeElapsed < activeHoldDuration)
                {
                    return activeElapsed < 0.08f ? 3 : 4;
                }

                float rt = (activeElapsed - activeHoldDuration) / Mathf.Max(0.01f, retractDuration);
                if (rt < 0.35f) return 2;
                if (rt < 0.70f) return 1;
                return 0;
            }

            return 0;
        }
    }
}
