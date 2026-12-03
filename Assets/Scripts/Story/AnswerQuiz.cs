using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Story
{
    /// <summary>
    /// 回答界面的题目资产：按批次组织，批次内题目有先后顺序。
    /// 上一批次全部答对后，下一批次才解锁。
    /// 题目文本由策划自定义；判定交给 LLM（见 expectedAnswer / judgeHint）。
    /// 运行时进度放 AnswerQuizRuntime，本资产不保存任何会话状态。
    /// </summary>
    [CreateAssetMenu(
        fileName = "New Answer Quiz",
        menuName = "Game/Story/Answer Quiz"
    )]
    public sealed class AnswerQuiz : ScriptableObject
    {
        [Serializable]
        public sealed class Question
        {
            [Tooltip("编辑器显示名，仅用于辨认。")]
            public string displayName;

            [Tooltip("未回答时显示，用 ____ 表示待填的空。")]
            [TextArea(2, 4)] public string unansweredText;

            [Tooltip("答对后替换显示的完整句子。")]
            [TextArea(2, 4)] public string solvedText;

            [Tooltip("标准答案（给 LLM 判定用，不会直接显示）。")]
            [TextArea(1, 3)] public string expectedAnswer;

            [Tooltip("额外的判定说明，例如可接受的同义说法。留空则只按标准答案判定。")]
            [TextArea(2, 4)] public string judgeHint;
        }

        [Serializable]
        public sealed class Batch
        {
            [Tooltip("批次标题，显示在回答界面顶部。留空则显示 Batch N。")]
            public string title;

            public List<Question> questions = new List<Question>();
        }

        [Tooltip("界面标题。")]
        public string title = "ANSWERS";

        [Tooltip("按解锁顺序排列的批次。")]
        public List<Batch> batches = new List<Batch>();

        public int BatchCount => batches != null ? batches.Count : 0;

        public Batch GetBatch(int index)
        {
            if (batches == null || index < 0 || index >= batches.Count)
                return null;

            return batches[index];
        }
    }
}
