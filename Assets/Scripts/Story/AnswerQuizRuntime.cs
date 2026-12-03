using System.Collections.Generic;

namespace Game.Story
{
    /// <summary>
    /// 回答界面的运行时进度：记录已答对的题目。
    /// 与 StoryRuntime 一样是静态表，绝不写回 ScriptableObject。
    /// </summary>
    public static class AnswerQuizRuntime
    {
        private static readonly HashSet<string> solved =
            new HashSet<string>();

        private static string Key(int batch, int question)
        {
            return batch + ":" + question;
        }

        public static bool IsSolved(int batch, int question)
        {
            return solved.Contains(Key(batch, question));
        }

        public static void MarkSolved(int batch, int question)
        {
            solved.Add(Key(batch, question));
        }

        /// <summary>整批是否全部答对。</summary>
        public static bool IsBatchSolved(AnswerQuiz quiz, int batch)
        {
            AnswerQuiz.Batch data = quiz != null ? quiz.GetBatch(batch) : null;

            if (data == null || data.questions == null ||
                data.questions.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < data.questions.Count; i++)
            {
                if (!IsSolved(batch, i))
                    return false;
            }

            return true;
        }

        /// <summary>是否所有批次都已完成。</summary>
        public static bool IsAllSolved(AnswerQuiz quiz)
        {
            if (quiz == null || quiz.BatchCount == 0)
                return false;

            for (int i = 0; i < quiz.BatchCount; i++)
            {
                if (!IsBatchSolved(quiz, i))
                    return false;
            }

            return true;
        }

        /// <summary>所有批次的解锁上限：第一个未完成批次的下一批次可用。</summary>
        public static int MaxUnlockedBatch(AnswerQuiz quiz)
        {
            if (quiz == null || quiz.BatchCount == 0)
                return -1;

            for (int i = 0; i < quiz.BatchCount; i++)
            {
                if (!IsBatchSolved(quiz, i))
                    return i;
            }

            return quiz.BatchCount - 1;
        }

        public static void Reset()
        {
            solved.Clear();
        }
    }
}
