using System.Collections;
using System.Collections.Generic;
using Game.Tutorial;
using Game.UI;
using UnityEngine;

namespace Game.Story
{
    /// <summary>
    /// 链路：回答页全部答完 -> 等反馈语音播完 -> 在电视上询问
    /// “是否进入复盘” -> 选是则调用 StoryRecapLauncher.PlayRecap()。
    /// 挂在常驻物体上，自动寻找场景里的回答页与电视选项板。
    /// </summary>
    public sealed class StoryRecapPrompt : MonoBehaviour
    {
        [Tooltip("留空则自动查找场景里的 StoryRecapLauncher。")]
        [SerializeField] private StoryRecapLauncher launcher;

        [SerializeField] private string question =
            "The story is complete. Start the recap?";

        [SerializeField] private string yesText = "Yes";
        [SerializeField] private string noText = "Not now";

        [Tooltip("答完后再等几秒才弹出询问（让庆祝语音先播）。")]
        [SerializeField, Min(0f)] private float delayBeforePrompt = 1.5f;

        [Tooltip("最多等反馈语音多久，避免气泡异常导致永远不弹。")]
        [SerializeField, Min(0f)] private float maxWaitForVoice = 12f;

        private readonly List<AnswerQuizController> quizzes =
            new List<AnswerQuizController>();

        private readonly List<TVChoiceBoard> boards =
            new List<TVChoiceBoard>();

        private bool promptShown;
        private bool chosen;
        private Coroutine routine;

        private void Awake()
        {
            Resolve();
        }

        private void OnEnable()
        {
            Resolve();
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();

            if (routine != null)
            {
                StopCoroutine(routine);
                routine = null;
            }
        }

        private void Resolve()
        {
            if (launcher == null)
            {
                launcher = FindFirstObjectByType<StoryRecapLauncher>(
                    FindObjectsInactive.Include
                );
            }

            quizzes.Clear();

            AnswerQuizController[] found = FindObjectsByType
                <AnswerQuizController>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None
                );

            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] != null)
                    quizzes.Add(found[i]);
            }

            boards.Clear();

            TVChoiceBoard[] foundBoards = FindObjectsByType
                <TVChoiceBoard>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None
                );

            for (int i = 0; i < foundBoards.Length; i++)
            {
                if (foundBoards[i] != null)
                    boards.Add(foundBoards[i]);
            }
        }

        private void Subscribe()
        {
            for (int i = 0; i < quizzes.Count; i++)
            {
                if (quizzes[i] != null)
                    quizzes[i].AllSolved += HandleAllSolved;
            }
        }

        private void Unsubscribe()
        {
            for (int i = 0; i < quizzes.Count; i++)
            {
                if (quizzes[i] != null)
                    quizzes[i].AllSolved -= HandleAllSolved;
            }
        }

        private void HandleAllSolved()
        {
            if (promptShown || chosen)
                return;

            promptShown = true;
            routine = StartCoroutine(PromptRoutine());
        }

        private IEnumerator PromptRoutine()
        {
            if (delayBeforePrompt > 0f)
                yield return new WaitForSeconds(delayBeforePrompt);

            // 等庆祝台词播完再弹；超时就强制弹。
            float waited = 0f;

            while (DialogueBubble.Instance != null &&
                   DialogueBubble.Instance.IsShowing &&
                   waited < maxWaitForVoice)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }

            routine = null;

            if (chosen)
                yield break;

            ShowBoards();
        }

        private void ShowBoards()
        {
            if (launcher == null)
            {
                Debug.LogError(
                    "[RECAP PROMPT] 找不到 StoryRecapLauncher，无法接复盘。",
                    this
                );
                return;
            }

            Debug.Log(
                "[RECAP PROMPT] 全部答完，询问是否进入复盘。",
                this
            );

            for (int i = 0; i < boards.Count; i++)
            {
                TVChoiceBoard board = boards[i];

                if (board == null)
                    continue;

                board.ChoiceMade -= HandleChoice;
                board.ChoiceMade += HandleChoice;
                board.Show(question, yesText, noText);
            }
        }

        private void HandleChoice(int index)
        {
            if (chosen)
                return;

            chosen = true;

            for (int i = 0; i < boards.Count; i++)
            {
                if (boards[i] == null)
                    continue;

                boards[i].ChoiceMade -= HandleChoice;
                boards[i].Hide();
            }

            if (index == 0)
            {
                Debug.Log("[RECAP PROMPT] 选择“是”，开始复盘。", this);
                launcher?.PlayRecap();
            }
            else
            {
                Debug.Log("[RECAP PROMPT] 选择“否”，不进入复盘。", this);
            }
        }
    }
}
