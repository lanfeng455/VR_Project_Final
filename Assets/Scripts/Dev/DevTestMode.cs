using Game.Interaction;
using Game.Story;
using Game.Tutorial;
using UnityEngine;

namespace Game.Dev
{
    /// <summary>
    /// 开发者测试模式：在 Inspector 里选好模式，进入 Play 后
    /// 自动跳转到对应状态，不需要任何热键。
    ///   Normal             — 正常游戏，不干预
    ///   DiscussableObjects — 跳过教程 + 所有 stage + 开灯 + 开门
    ///   StoryLLM           — 跳过教程并落到 stage_2（教程走完时的状态），
    ///                        保留 stage_2 之后由 LLM 驱动的状态变化
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class DevTestMode : MonoBehaviour
    {
        public enum TestMode
        {
            Normal,
            DiscussableObjects,
            StoryLLM
        }

        [SerializeField] private TestMode mode = TestMode.Normal;

        [Header("StoryLLM 模式")]
        [Tooltip("跳过教程后落到哪个状态。默认 stage_2：教程第 16 步回答完成时" +
                 "推进到这里，之后 stage_2 -> 3 -> 4 由 LLM 问答驱动。")]
        [SerializeField] private string storyLlmStartMachineId = "apartment";

        [SerializeField] private string storyLlmStartStateId = "stage_2";

        [Tooltip("勾上则直接推到最终 stage，会失去观察 LLM 状态变化的能力。")]
        [SerializeField] private bool storyLlmAdvanceStages = false;

        [Tooltip("勾上则先开灯、开门，方便看清场景；" +
                 "默认关闭，避免掩盖状态机带来的变化。")]
        [SerializeField] private bool storyLlmSceneReady = false;

        private System.Collections.IEnumerator Start()
        {
            // 等 TutorialDirector.Start 跑完，避免它随后又启动教程。
            yield return null;

            Apply(mode);
        }

        public void Apply(TestMode newMode)
        {
            mode = newMode;

            if (mode == TestMode.Normal)
            {
                Debug.Log("[DEV] TestMode = Normal, game untouched.");
                return;
            }

            SkipTutorial();

            if (mode == TestMode.DiscussableObjects)
            {
                // 功能 1 的测试：直接到最终布景。
                AdvanceAllStates();
                AllLightsOn();
                AllDoorsOpen();
            }
            else if (mode == TestMode.StoryLLM)
            {
                // 功能 2 的测试：停在 stage_2（教程完成时的状态），
                // 后续 stage_2 -> stage_3 -> stage_4 由 LLM 问答驱动。
                // 想连 stage_1 -> stage_2 那一步也测，把落点改成 stage_1。
                if (storyLlmAdvanceStages)
                    AdvanceAllStates();
                else
                    ApplyStoryStartState();

                if (storyLlmSceneReady)
                {
                    AllLightsOn();
                    AllDoorsOpen();
                }

                var panel = FindFirstObjectByType<StoryDebugPanel>();
                if (panel != null)
                    panel.SetOpen(true);
            }

            Debug.Log(
                "[DEV] TestMode = " + mode +
                " — tutorial skipped, dev scene ready.");
        }

        private void ApplyStoryStartState()
        {
            // 旧场景没有这两个字段时，Unity 可能给出空字符串，这里兜底。
            string machineId = string.IsNullOrWhiteSpace(storyLlmStartMachineId)
                ? "apartment"
                : storyLlmStartMachineId;

            string stateId = string.IsNullOrWhiteSpace(storyLlmStartStateId)
                ? "stage_2"
                : storyLlmStartStateId;

            if (!SceneStateMachine.Registry.TryGetValue(
                    machineId,
                    out SceneStateMachine machine) ||
                machine == null)
            {
                Debug.LogWarning(
                    "[DEV] story start state: unknown machine '" +
                    machineId + "'.");
                return;
            }

            int target = machine.IndexOfState(stateId);

            if (target < 0)
            {
                Debug.LogWarning(
                    "[DEV] story start state: machine '" + machineId +
                    "' has no state '" + stateId + "'.");
                return;
            }

            // 状态机的语义是“只应用目标状态自己的列表”，
            // 所以必须逐级推进，不能直接跳，否则中间状态的激活物体会漏掉。
            for (int i = machine.CurrentStateIndex + 1; i <= target; i++)
            {
                if (SceneStateMachine.TrySetState(
                        machineId,
                        machine.States[i].stateId,
                        out string message))
                {
                    Debug.Log("[DEV] story start state: " + message);
                }
                else
                {
                    Debug.LogWarning(
                        "[DEV] could not apply story start state: " + message);
                }
            }
        }

        // ----------------------------------------------------------------
        // 下面是公共工具方法，未来其他 dev 脚本也能复用
        // ----------------------------------------------------------------

        public static void SkipTutorial()
        {
            TutorialDirector tutorial =
                FindFirstObjectByType<TutorialDirector>();

            if (tutorial != null)
                tutorial.SkipToEnd();

            StoryRuntime.Reset();
        }

        public static void AdvanceAllStates()
        {
            foreach (var pair in SceneStateMachine.Registry)
            {
                SceneStateMachine machine = pair.Value;

                if (machine == null)
                    continue;

                for (int i = machine.CurrentStateIndex + 1;
                     i < machine.States.Count;
                     i++)
                {
                    SceneStateMachine.TrySetState(
                        machine.MachineId,
                        machine.States[i].stateId,
                        out _);
                }
            }
        }

        public static void AllLightsOn()
        {
            LightGroup[] groups = FindObjectsByType<LightGroup>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);

            for (int i = 0; i < groups.Length; i++)
                groups[i].SetOn(true);
        }

        public static void AllDoorsOpen()
        {
            HingedDoor[] doors = FindObjectsByType<HingedDoor>(
                FindObjectsSortMode.None);

            for (int i = 0; i < doors.Length; i++)
                doors[i].Open();
        }
    }
}
