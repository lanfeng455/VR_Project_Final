using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Game.Tutorial
{
    /// <summary>
    /// 复盘结束后的职员表：把玩家传送到空场，六块屏幕同时显示同一段文案，
    /// 一起渐入、停留、渐出，然后整体切换到下一段。
    /// 文案统一在 Inspector 的 Lines 列表里编辑，不需要逐块屏幕改 TMP。
    /// </summary>
    public class RecapCredits : MonoBehaviour
    {
        [Serializable]
        public class CreditLine
        {
            [TextArea(2, 5)]
            public string text;

            [Tooltip("本段停留秒数；0 表示使用 Hold Seconds。")]
            public float hold;
        }

        [Header("场景引用（留空会按名字自动找回）")]
        [SerializeField] private GameObject stageRoot;
        [SerializeField] private Transform playerAnchor;

        [Tooltip("每块屏幕根上的 CanvasGroup，顺序即播放顺序。")]
        [SerializeField] private List<CanvasGroup> screens = new List<CanvasGroup>();

        [Tooltip("每块屏幕里实际显示的 TMP 文本。")]
        [SerializeField] private List<TMP_Text> screenTexts = new List<TMP_Text>();

        [Header("文案（所有屏幕同时显示，逐段切换）")]
        [SerializeField] private List<CreditLine> lines = new List<CreditLine>();

        [SerializeField, HideInInspector] private int defaultsVersion;

        [Header("节奏")]
        [SerializeField] private float fadeDuration = 0.8f;

        [Tooltip("Lines 里 hold 为 0 时使用的停留时间。")]
        [SerializeField] private float holdSeconds = 3.2f;

        [Tooltip("两段文案之间的黑场间隔。")]
        [SerializeField] private float gap = 0.35f;

        [Header("配乐")]
        [SerializeField] private AudioSource musicSource;
        [SerializeField] private string musicResource = "Audio/mystery";
        [SerializeField, Range(0f, 1f)] private float musicVolume = 0.6f;

        private TutorialDirector director;
        private Coroutine routine;
        private bool running;

        private void Reset()
        {
            FillDefaultLines(true);
        }

        private void OnValidate()
        {
            // 只在第一次升级脚本时兜底填一次，之后允许用户自行清空列表。
            if (defaultsVersion >= 1)
                return;

            defaultsVersion = 1;

            if (lines == null || lines.Count == 0)
                FillDefaultLines(false);
        }

        [ContextMenu("填入占位文案")]
        private void FillDefaultLinesFromMenu()
        {
            FillDefaultLines(true);
        }

        private void FillDefaultLines(bool force)
        {
            if (!force && lines != null && lines.Count > 0)
                return;

            lines = BuildDefaultLines();
            defaultsVersion = 1;

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
#endif
        }

        /// <summary>复盘结束（或测试跳转）后调用。</summary>
        public void Begin(TutorialDirector owner)
        {            if (running)
                return;

            running = true;
            director = owner != null
                ? owner
                : FindFirstObjectByType<TutorialDirector>(
                    FindObjectsInactive.Include
                );

            TryAutoBind();

            if (stageRoot == null)
            {
                Debug.LogError(
                    "[RECAP CREDITS] 场景里找不到 Credits Stage，" +
                    "职员表无法播放。请确认根物体名字或把引用拖回来。",
                    this
                );

                running = false;
                return;
            }

            if (lines == null || lines.Count == 0)
                lines = BuildDefaultLines();

            Debug.Log(
                $"[RECAP CREDITS] Begin(). stage={stageRoot.name}, " +
                $"screens={screens.Count}, lines={lines.Count}",
                this
            );

            director?.ApplyEnvironmentBlackout();
            DisableAllLights();

            stageRoot.SetActive(true);
            ResetScreens();

            if (playerAnchor != null)
                director?.TeleportToAnchor(playerAnchor);

            PlayMusicOnce();

            routine = StartCoroutine(RunSequence());
        }

        private void OnDisable()
        {
            if (routine != null)
            {
                StopCoroutine(routine);
                routine = null;
            }

            running = false;

            if (stageRoot != null)
                stageRoot.SetActive(false);
        }

        private IEnumerator RunSequence()
        {
            // 等传送后的相机位置在当帧生效。
            yield return null;

            List<CanvasGroup> groups = new List<CanvasGroup>();

            for (int i = 0; i < screens.Count; i++)
            {
                if (screens[i] != null)
                    groups.Add(screens[i]);
            }

            List<CreditLine> playable = new List<CreditLine>();

            foreach (CreditLine line in lines)
            {
                if (line != null && !string.IsNullOrWhiteSpace(line.text))
                    playable.Add(line);
            }

            if (playable.Count == 0)
            {
                Debug.LogWarning(
                    "[RECAP CREDITS] Lines 列表里没有非空文案，职员表只有黑屏。",
                    this
                );
            }

            for (int i = 0; i < playable.Count; i++)
            {
                CreditLine line = playable[i];
                bool last = i == playable.Count - 1;

                // 六块屏同时写入同一段文案。
                SetAllTexts(line.text);

                yield return FadeAll(groups, 0f, 1f, fadeDuration);

                float hold = line.hold > 0f ? line.hold : holdSeconds;
                yield return new WaitForSecondsRealtime(hold);

                // 最后一段（通常是 THANKS）停留在画面上。
                if (last)
                    break;

                yield return FadeAll(groups, 1f, 0f, fadeDuration);
                yield return new WaitForSecondsRealtime(gap);
            }

            if (musicSource != null && musicSource.isPlaying)
            {
                float from = musicSource.volume;
                float t = 0f;

                while (t < 1.2f && musicSource != null)
                {
                    t += Time.unscaledDeltaTime;
                    musicSource.volume = Mathf.Lerp(
                        from,
                        0f,
                        t / 1.2f
                    );
                    yield return null;
                }

                if (musicSource != null)
                {
                    musicSource.Stop();
                    musicSource.volume = from;
                }
            }

            routine = null;
        }

        private void SetAllTexts(string content)
        {
            for (int i = 0; i < screenTexts.Count; i++)
            {
                if (screenTexts[i] != null)
                    screenTexts[i].text = content;
            }
        }

        private IEnumerator FadeAll(
            List<CanvasGroup> groups,
            float from,
            float to,
            float duration)
        {
            float t = 0f;

            for (int i = 0; i < groups.Count; i++)
                groups[i].alpha = from;

            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                float alpha = Mathf.Lerp(
                    from,
                    to,
                    duration <= 0f ? 1f : Mathf.Clamp01(t / duration)
                );

                for (int i = 0; i < groups.Count; i++)
                    groups[i].alpha = alpha;

                yield return null;
            }

            for (int i = 0; i < groups.Count; i++)
                groups[i].alpha = to;
        }

        /// <summary>
        /// 引用为空 / 被 Unity 洗掉 / 物体改名时，按名字与结构重新找回。
        /// </summary>
        private void TryAutoBind()
        {
            if (stageRoot == null)
            {
                foreach (GameObject go in FindObjectsByType<GameObject>(
                             FindObjectsInactive.Include,
                             FindObjectsSortMode.None))
                {
                    if (go.name == "Credits Stage")
                    {
                        stageRoot = go;
                        break;
                    }
                }
            }

            if (stageRoot == null)
                return;

            if (playerAnchor == null)
            {
                playerAnchor = stageRoot.transform.Find("Player Anchor");

                if (playerAnchor == null)
                {
                    foreach (Transform child in stageRoot.transform)
                    {
                        if (child.name.Contains("Anchor"))
                        {
                            playerAnchor = child;
                            break;
                        }
                    }
                }
            }

            // 直接按场景结构重建，屏幕改名也照样能找到；
            // 只有结构里找不到时才退回序列化列表。
            List<CanvasGroup> foundGroups = new List<CanvasGroup>();
            List<TMP_Text> foundTexts = new List<TMP_Text>();
            List<Transform> ordered = new List<Transform>();

            foreach (Transform child in stageRoot.transform)
            {
                if (child.GetComponent<CanvasGroup>() != null)
                    ordered.Add(child);
            }

            ordered.Sort(
                (a, b) => a.GetSiblingIndex().CompareTo(b.GetSiblingIndex())
            );

            foreach (Transform child in ordered)
            {
                foundGroups.Add(child.GetComponent<CanvasGroup>());
                foundTexts.Add(
                    child.GetComponentInChildren<TMP_Text>(true)
                );
            }

            if (foundGroups.Count > 0)
            {
                screens = foundGroups;
                screenTexts = foundTexts;
            }
        }

        private void ResetScreens()
        {
            for (int i = 0; i < screens.Count; i++)
            {
                if (screens[i] != null)
                    screens[i].alpha = 0f;
            }
        }

        private void DisableAllLights()
        {
            foreach (Light light in FindObjectsByType<Light>(
                         FindObjectsInactive.Include,
                         FindObjectsSortMode.None))
            {
                light.enabled = false;
            }
        }

        private void PlayMusicOnce()
        {
            if (musicSource == null || musicSource.isPlaying)
                return;

            if (musicSource.clip == null && !string.IsNullOrEmpty(musicResource))
                musicSource.clip = Resources.Load<AudioClip>(musicResource);

            musicSource.loop = false;
            musicSource.volume = musicVolume;

            if (musicSource.clip != null)
                musicSource.Play();
        }

        private static List<CreditLine> BuildDefaultLines()
        {
            return new List<CreditLine>
            {
                new CreditLine { text = "TEN DAYS", hold = 3.2f },
                new CreditLine { text = "文案写作：xxx", hold = 3.2f },
                new CreditLine { text = "游戏设计：xxx", hold = 3.2f },
                new CreditLine { text = "程序：xxx", hold = 3.2f },
                new CreditLine { text = "美术：xxx", hold = 3.2f },
                new CreditLine { text = "音频：xxx", hold = 3.2f },
                new CreditLine { text = "特别鸣谢：xxx", hold = 3.2f },
                new CreditLine { text = "THANKS", hold = 5f },
            };
        }
    }
}
