using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Story
{
    /// <summary>
    /// 场景状态维护器：每个房间（卧室、客厅…）一台，
    /// 状态列表即推进顺序，同一空间的两个状态用
    /// "状态1 的 deactivate 覆盖状态2 的 activate" 的声明式写法互斥。
    /// 语义：声明式应用（只应用目标状态自己的列表）、幂等、默认单向。
    /// </summary>
    public sealed class SceneStateMachine : MonoBehaviour
    {
        [Serializable]
        public sealed class State
        {
            [Tooltip("状态 id，如 bare / furnished。")]
            public string stateId;

            [Tooltip("该状态要显示的物体（可拖整组父节点）。")]
            public GameObject[] activate;

            [Tooltip("该状态要隐藏的物体。")]
            public GameObject[] deactivate;

            [TextArea] public string notes;
        }

        [Tooltip("状态机 id，如 bedroom / living。场景内必须唯一。")]
        [SerializeField] private string machineId = "bedroom";

        [Tooltip("按推进顺序排列的状态列表。")]
        [SerializeField] private List<State> states = new List<State>();

        [SerializeField, Range(0, 20)] private int initialStateIndex;

        [Tooltip("汤底单向推进：默认拒绝回退。")]
        [SerializeField] private bool allowBackward = false;

        public string MachineId => machineId;
        public IReadOnlyList<State> States => states;
        public int CurrentStateIndex { get; private set; } = -1;
        public string CurrentStateId =>
            CurrentStateIndex >= 0 && CurrentStateIndex < states.Count
                ? states[CurrentStateIndex].stateId
                : null;

        /// <summary>(machineId, stateId)，供旁白/音效订阅。</summary>
        public static event Action<string, string> AnyStateChanged;

        public event Action<string> StateChanged;

        // ---------------- 静态注册表 ----------------

        private static readonly Dictionary<string, SceneStateMachine> registry =
            new Dictionary<string, SceneStateMachine>();

        public static IReadOnlyDictionary<string, SceneStateMachine> Registry =>
            registry;

        private void Awake()
        {
            ApplyState(Mathf.Clamp(initialStateIndex, 0, Mathf.Max(0, states.Count - 1)));
        }

        private void OnEnable()
        {
            if (string.IsNullOrWhiteSpace(machineId))
            {
                Debug.LogError(
                    $"[Story FSM] machineId is empty on '{name}'.",
                    this
                );

                return;
            }

            if (registry.TryGetValue(machineId, out SceneStateMachine other) &&
                other != null &&
                other != this)
            {
                Debug.LogError(
                    $"[Story FSM] Duplicate machineId '{machineId}' on " +
                    $"'{other.name}' and '{name}'.",
                    this
                );

                return;
            }

            registry[machineId] = this;
        }

        private void OnDestroy()
        {
            if (registry.TryGetValue(machineId, out SceneStateMachine current) &&
                current == this)
            {
                registry.Remove(machineId);
            }
        }

        /// <summary>
        /// 供 LLM 工具 / 编辑器窗口调用的静态入口。
        /// message 为英文且简短（会回填给模型）。
        /// </summary>
        public static bool TrySetState(
            string machineId,
            string stateId,
            out string message)
        {
            message = null;

            if (string.IsNullOrWhiteSpace(machineId) ||
                !registry.TryGetValue(machineId, out SceneStateMachine machine) ||
                machine == null)
            {
                message = "Unknown machineId '" + machineId + "'.";
                return false;
            }

            return machine.TrySetStateInternal(stateId, out message);
        }

        /// <summary>
        /// 编辑器预览入口：绕过单向限制。
        /// </summary>
        public bool PreviewState(int index)
        {
            if (index < 0 || index >= states.Count)
                return false;

            ApplyState(index);
            return true;
        }

        public int IndexOfState(string stateId)
        {
            for (int i = 0; i < states.Count; i++)
            {
                if (states[i].stateId == stateId)
                    return i;
            }

            return -1;
        }

        private bool TrySetStateInternal(string stateId, out string message)
        {
            message = null;

            int index = IndexOfState(stateId);

            if (index < 0)
            {
                message =
                    "Machine '" + machineId + "' has no state '" + stateId +
                    "'. Valid states: " + JoinStateIds() + ".";
                return false;
            }

            if (index == CurrentStateIndex)
            {
                message =
                    "Machine '" + machineId + "' is already in state '" +
                    stateId + "'.";
                return true;
            }

            if (index < CurrentStateIndex && !allowBackward)
            {
                message =
                    "State '" + states[index].stateId + "' precedes '" +
                    states[CurrentStateIndex].stateId + "'; backward " +
                    "transitions are not allowed.";
                return false;
            }

            // 逐级推进：从 CurrentStateIndex+1 到目标 index 每级都跑一遍。
            // 这样每个 state 的 deactivate 天然成为"前进到下一级时要关的东西"，
            // 不必在后续 state 里重复填同一组互斥物体。
            int start = Mathf.Max(CurrentStateIndex + 1, 0);

            for (int i = start; i <= index; i++)
            {
                ApplyState(i, finalTarget: i == index);
            }

            message =
                "Machine '" + machineId + "' is now in state '" +
                stateId + "'.";

            Debug.Log("[Story FSM] " + message, this);
            return true;
        }

        private void ApplyState(int index, bool finalTarget = true)
        {
            if (index < 0 || index >= states.Count)
                return;

            State state = states[index];

            Apply(state.activate, true);
            Apply(state.deactivate, false);

            CurrentStateIndex = index;

            // === 诊断日志 ===
            // 中间级只打短日志，最终级打详细子物体列表（避免 Console 被刷爆）
            Debug.Log(
                "[Story FSM] ApplyState(" + machineId + "/" +
                state.stateId + ")" +
                (finalTarget ? " [FINAL]" : " [intermediate]") +
                " — activate " +
                (state.activate != null ? state.activate.Length : 0) +
                " objects, deactivate " +
                (state.deactivate != null ? state.deactivate.Length : 0),
                this
            );

            if (finalTarget && state.activate != null)
            {
                for (int i = 0; i < state.activate.Length; i++)
                {
                    var go = state.activate[i];
                    if (go == null) continue;

                    Debug.Log(
                        "  + [" + go.name + "] activeSelf=" +
                        go.activeSelf + " activeInHierarchy=" +
                        go.activeInHierarchy,
                        go
                    );

                    var t = go.transform;
                    for (int j = 0; j < t.childCount; j++)
                    {
                        var child = t.GetChild(j).gameObject;
                        Debug.Log(
                            "    child: [" + child.name + "] activeSelf=" +
                            child.activeSelf + " activeInHierarchy=" +
                            child.activeInHierarchy,
                            child
                        );
                    }
                }
            }

            // 事件只在最终目标状态上触发，避免订阅者被中间级打扰
            if (finalTarget)
            {
                StateChanged?.Invoke(state.stateId);
                AnyStateChanged?.Invoke(machineId, state.stateId);
            }
        }

        private static void Apply(GameObject[] objects, bool active)
        {
            if (objects == null)
                return;

            for (int i = 0; i < objects.Length; i++)
            {
                if (objects[i] != null)
                    objects[i].SetActive(active);
            }
        }

        private string JoinStateIds()
        {
            var builder = new System.Text.StringBuilder();

            for (int i = 0; i < states.Count; i++)
            {
                if (i > 0)
                    builder.Append(", ");

                builder.Append(states[i].stateId);
            }

            return builder.ToString();
        }
    }
}
