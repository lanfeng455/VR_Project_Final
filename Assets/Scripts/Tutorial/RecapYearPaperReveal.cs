using System.Collections;
using TMPro;
using UnityEngine;

namespace Game.Tutorial
{
    /// <summary>
    /// 复盘 03「整理旧记录」：头顶年份逐年递增，
    /// 同时把桌上的纸张按顺序一张张显示出来。
    /// 挂在分镜根节点上，该分镜被激活时自动播放。
    /// </summary>
    public sealed class RecapYearPaperReveal : MonoBehaviour
    {
        [Tooltip("头顶显示年份的 3D TMP 文字。")]
        [SerializeField] private TMP_Text yearLabel;

        [SerializeField] private int startYear = 1995;
        [SerializeField] private int endYear = 2000;

        [Tooltip("每一年停留的秒数。")]
        [SerializeField, Min(0.1f)] private float secondsPerYear = 1.4f;

        [Tooltip("按顺序显示的纸张；数量可以和年数不同，多出的会在最后补齐。")]
        [SerializeField] private GameObject[] papers;

        private Coroutine routine;

        private void OnEnable()
        {
            routine = StartCoroutine(Run());
        }

        private void OnDisable()
        {
            if (routine != null)
            {
                StopCoroutine(routine);
                routine = null;
            }
        }

        private IEnumerator Run()
        {
            ResetPapers();

            int years = Mathf.Max(0, endYear - startYear);
            int total = papers != null ? papers.Length : 0;

            if (yearLabel != null)
                yearLabel.text = startYear.ToString();

            for (int step = 1; step <= years; step++)
            {
                if (yearLabel != null)
                    yearLabel.text = (startYear + step).ToString();

                int reveal = years > 0
                    ? Mathf.CeilToInt((float)step * total / years)
                    : total;

                RevealUpTo(reveal);

                yield return new WaitForSeconds(secondsPerYear);
            }

            RevealUpTo(total);
            routine = null;
        }

        private void ResetPapers()
        {
            if (papers == null)
                return;

            for (int i = 0; i < papers.Length; i++)
            {
                if (papers[i] != null)
                    papers[i].SetActive(false);
            }
        }

        private void RevealUpTo(int count)
        {
            if (papers == null)
                return;

            count = Mathf.Clamp(count, 0, papers.Length);

            for (int i = 0; i < count; i++)
            {
                if (papers[i] != null && !papers[i].activeSelf)
                    papers[i].SetActive(true);
            }
        }
    }
}
