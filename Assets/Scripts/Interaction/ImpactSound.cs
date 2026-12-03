using UnityEngine;

namespace Game.Interaction
{
    /// <summary>
    /// 物体落地音效：靠 <see cref="Rigidbody"/> 的碰撞回调触发。
    ///
    /// 只有相对撞击速度超过阈值才播，且带冷却与音量渐变，
    /// 避免轻碰、连续接触时刷出一串声音。
    /// 拿在手里时默认不响，松手后掉落才会触发。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class ImpactSound : MonoBehaviour
    {
        [Header("Clips")]
        [Tooltip("落地时随机播放的音频；至少放一个。")]
        [SerializeField] private AudioClip[] impactClips;

        [Tooltip("最大音量（0~1）。")]
        [SerializeField, Range(0f, 1f)] private float volume = 0.4f;

        [Header("Trigger")]
        [Tooltip("低于这个相对撞击速度（米/秒）不发声。")]
        [SerializeField, Min(0f)] private float minImpactSpeed = 0.55f;

        [Tooltip("达到这个相对撞击速度时按最大音量播放。")]
        [SerializeField, Min(0.01f)] private float maxImpactSpeed = 3f;

        [Tooltip("两次发声之间的最小间隔（秒）。")]
        [SerializeField, Min(0f)] private float cooldown = 0.12f;

        [Tooltip("拿在手里时忽略碰撞，避免挥手时乱响。")]
        [SerializeField] private bool ignoreWhileHeld = true;

        [Header("Audio")]
        [Tooltip("音高随机范围，避免同一个音效重复时太机械。")]
        [SerializeField] private Vector2 pitchRange = new Vector2(0.92f, 1.08f);

        [Tooltip("3D 音效的最远可听距离（米）。")]
        [SerializeField, Min(0.1f)] private float maxDistance = 8f;

        private Rigidbody body;
        private Grabbable grabbable;
        private AudioSource source;
        private float nextPlayTime;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            grabbable = GetComponent<Grabbable>();

            source = GetComponent<AudioSource>();

            if (source == null)
                source = gameObject.AddComponent<AudioSource>();

            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 0.15f;
            source.maxDistance = maxDistance;
            source.dopplerLevel = 0f;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (impactClips == null || impactClips.Length == 0)
                return;

            if (ignoreWhileHeld &&
                grabbable != null &&
                grabbable.IsHeld)
            {
                return;
            }

            if (Time.time < nextPlayTime)
                return;

            float speed = collision.relativeVelocity.magnitude;

            if (speed < minImpactSpeed)
                return;

            AudioClip clip = PickClip();

            if (clip == null)
                return;

            nextPlayTime = Time.time + cooldown;

            float strength = Mathf.InverseLerp(
                minImpactSpeed,
                Mathf.Max(minImpactSpeed + 0.01f, maxImpactSpeed),
                speed
            );

            source.pitch = Random.Range(pitchRange.x, pitchRange.y);

            source.PlayOneShot(
                clip,
                volume * Mathf.Lerp(0.55f, 1f, strength)
            );
        }

        private AudioClip PickClip()
        {
            if (impactClips.Length == 1)
                return impactClips[0];

            int index = Random.Range(0, impactClips.Length);

            if (impactClips[index] == null)
                index = 0;

            return impactClips[index];
        }
    }
}
