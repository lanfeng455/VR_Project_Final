using System;
using System.Collections;
using UnityEngine;

namespace Game.Tutorial
{
    /// <summary>
    /// 复盘配乐：开场到复盘 09 循环 mystery，复盘 10 起循环 tension，
    /// 复盘结束时淡出，把控制权交给职员表。
    /// </summary>
    public sealed class RecapMusic : MonoBehaviour
    {
        [Tooltip("Resources 下的资源路径（不含扩展名）。")]
        [SerializeField] private string mysteryResource = "Audio/mystery";
        [SerializeField] private string tensionResource = "Audio/tension";

        [SerializeField, Range(0f, 1f)] private float volume = 0.5f;

        [Tooltip("切换曲目时的交叉淡入淡出秒数。")]
        [SerializeField, Min(0.1f)] private float switchFade = 0.8f;

        [Tooltip("复盘结束时的淡出秒数。")]
        [SerializeField, Min(0.1f)] private float stopFade = 1.6f;

        private AudioSource source;
        private AudioClip mystery;
        private AudioClip tension;
        private Coroutine fadeRoutine;

        private void Awake()
        {
            mystery = Resources.Load<AudioClip>(mysteryResource);
            tension = Resources.Load<AudioClip>(tensionResource);

            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = 0f;

            if (mystery == null)
            {
                Debug.LogWarning(
                    "[RECAP MUSIC] 找不到 Resources/" + mysteryResource,
                    this
                );
            }

            if (tension == null)
            {
                Debug.LogWarning(
                    "[RECAP MUSIC] 找不到 Resources/" + tensionResource,
                    this
                );
            }
        }

        public void PlayMystery()
        {
            CrossfadeTo(mystery);
        }

        public void PlayTension()
        {
            CrossfadeTo(tension);
        }

        /// <summary>淡出并停止，结束后回调（用于接职员表）。</summary>
        public void FadeOutAndStop(Action onDone)
        {
            // source 还没就绪（Awake 前调用）或根本没在响，直接回调。
            if (source == null || source.volume <= 0.001f || !source.isPlaying)
            {
                if (fadeRoutine != null)
                {
                    StopCoroutine(fadeRoutine);
                    fadeRoutine = null;
                }

                onDone?.Invoke();
                return;
            }

            if (fadeRoutine != null)
                StopCoroutine(fadeRoutine);

            fadeRoutine = StartCoroutine(FadeOutRoutine(onDone));
        }

        public void StopImmediate()
        {
            if (fadeRoutine != null)
            {
                StopCoroutine(fadeRoutine);
                fadeRoutine = null;
            }

            if (source != null)
            {
                source.Stop();
                source.volume = 0f;
            }
        }

        private void CrossfadeTo(AudioClip clip)
        {
            if (clip == null || source == null)
                return;

            if (source.clip == clip && source.isPlaying)
            {
                if (fadeRoutine == null)
                {
                    fadeRoutine = StartCoroutine(
                        FadeVolume(volume, switchFade * 0.5f)
                    );
                }

                return;
            }

            if (fadeRoutine != null)
                StopCoroutine(fadeRoutine);

            fadeRoutine = StartCoroutine(SwitchRoutine(clip));
        }

        private IEnumerator SwitchRoutine(AudioClip clip)
        {
            if (source.isPlaying)
                yield return FadeVolume(0f, switchFade * 0.5f);

            source.clip = clip;
            source.loop = true;
            source.volume = 0f;
            source.Play();

            yield return FadeVolume(volume, switchFade * 0.5f);

            fadeRoutine = null;
        }

        private IEnumerator FadeOutRoutine(Action onDone)
        {
            yield return FadeVolume(0f, stopFade);

            if (source != null)
                source.Stop();

            fadeRoutine = null;
            onDone?.Invoke();
        }

        private IEnumerator FadeVolume(float target, float duration)
        {
            float from = source.volume;
            float t = 0f;

            duration = Mathf.Max(0.01f, duration);

            while (t < 1f)
            {
                t = Mathf.Clamp01(t + Time.unscaledDeltaTime / duration);
                source.volume = Mathf.Lerp(from, target, t);
                yield return null;
            }

            source.volume = target;
        }
    }
}
