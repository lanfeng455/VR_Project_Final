using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using Game.Interaction;
using Game.NPC;
using Game.Player;
using Game.Story;
using Game.TTS;
using Game.Voice;
using Unity.Cinemachine;

namespace Game.Tutorial
{
    /// <summary>
    /// 过场呈现方式：
    /// Screen = 贴到玩家眼前的面片；HardCut = 直接把 XR rig 硬切到 VC；
    /// CameraSwitch = 实验性相机替换，仅在明确需要锁定视角时使用。
    /// </summary>
    public enum CinematicPresenterMode
    {
        Screen = 0,
        HardCut = 1,
        CameraSwitch = 2
    }

    /// <summary>
    /// 新手教程序列器：按顺序执行步骤，每步先跑一遍动作
    /// （朗读/提示/灯光/状态机/高亮/选项框……），
    /// 再等待完成条件（时间/TTS 结束/玩家移动/进入区域/
    /// 触碰开关/关键词命中/选项点选/抓取/磁吸）。
    /// Inspector 里按流程摆步骤即可，场景无需写代码。
    /// </summary>
    public sealed class TutorialDirector : MonoBehaviour
    {
        public enum WaitMode
        {
            None,           // 立即进入下一步
            Seconds,        // 等 seconds
            TtsFinished,    // 等 tts.IsSpeaking == false
            PlayerMoved,    // 等玩家累计位移超阈值
            PlayerInZone,   // 等 zone.PlayerInside
            SwitchFlipped,  // 等 switchSource.Flipped
            KeywordHeard,   // 等 gate.Triggered
            OptionChosen,   // 等 board.HasChoice（可匹配 choiceIndex）
            ObjectGrabbed,  // 等 grabbable 事件
            ObjectSnapped,  // 等 magnet.HasAttached
            KeywordAnswerFinished, // 关键字问题的成功回答与 TTS 均结束
            StoryNodeMarked, // 等 LLM 标记某个故事节点，且回答与 TTS 结束
            KnocksReached,  // 等玩家实际敲门达到次数
            SwitchFlippedAndTtsFinished // 等开关扳动且邀请语音播完
        }

        public enum ActionKind
        {
            None,
            Speak,        // tts.ReadLetter(text)
            StopSpeak,    // tts.StopSpeaking()
            ShowHint,     // HintToast.Show(text, floatValue)
            HideHint,     // HintToast.Hide()
            SetLights,    // lights.SetOn(boolValue)
            SetFsmState,  // SceneStateMachine.TrySetState(machineId, stateId)
            RevealClue,   // SceneClueController.TryReveal(clueId)
            Highlight,    // OutlineHighlight.Set(target, true)
            Unhighlight,  // OutlineHighlight.Set(target, false)
            PlayClip,     // AudioSource.PlayClipAtPoint(clip, at)
            SetText,      // textTarget.text = text
            SetActive,    // target.SetActive(boolValue)
            ShowChoices,  // board.Show(text, textB)
            SetReadVersion, // diary.SetVersion(intValue)
            SetEmissive,  // dimmer.SetDimmed(boolValue)
            OpenDoor,     // door.Open()
            CloseDoor,    // door.Close()
            SetChatEnabled, // boolValue：恢复/暂停玩家到 LLM 的问答
            TeleportPlayer, // 硬切瞬移到 teleportTarget（不动 Y）
            VirtualCamera,  // boolValue：显示/收起 Cinemachine 过场画面
            SetPlayerControl, // boolValue：锁定/恢复移动与转向
            FadeOut,      // floatValue：淡出到黑屏
            FadeIn,       // floatValue：从黑屏淡入
            SpeakBilingual, // text = 英文 TTS，textB = 中文字幕
            FadeInAfterVoice, // floatValue：本步台词播完后自动淡入
            RestoreEnvironment // 撤回复盘黑场：恢复环境光/天空盒/方向光/自发光
        }

        [Serializable]
        public sealed class TutorialAction
        {
            public ActionKind kind = ActionKind.None;

            [Tooltip("中文说明：这个 Action 在分镜里做什么。仅编辑器查看。")]
            public string comment;

            [Tooltip("通用文本：朗读稿 / 提示文案 / 汤面 / 选项问题。")]
            [TextArea(2, 6)] public string text;

            [Tooltip(
                "第二文本：ShowChoices 的选项 A；" +
                "SpeakBilingual 的中文字幕。"
            )]
            public string textB;

            [Tooltip("通用数值：提示秒数等。")]
            public float floatValue = 6f;

            [Tooltip("灯组目标状态 / SetActive 目标状态。")]
            public bool boolValue = true;

            public LightGroup lights;

            [Tooltip("朗读用的 TTS 控制器。")]
            public Game.TTS.LunaTTSController tts;

            [Tooltip("电视选项框。")]
            public TVChoiceBoard board;

            [Tooltip("状态机 id 与目标状态 id。")]
            public string machineId;
            public string stateId;

            public string clueId;

            [Tooltip("高亮目标（含子级）。")]
            public GameObject target;

            public AudioClip clip;
            public Transform at;

            public TMP_Text textTarget;

            [Tooltip("SetReadVersion / 日记相关动作引用。")]
            public DiaryPage diary;

            [Tooltip("OpenDoor / CloseDoor：要操作的门。")]
            public HingedDoor door;

            [Tooltip("SetReadVersion：版本序号（0 = 第一个版本）。")]
            public int intValue;

            [Tooltip("TeleportPlayer：硬切目标（锚点即头部落点/朝向）。")]
            public Transform teleportTarget;

            [Tooltip("VirtualCamera：要激活的 Cinemachine 虚拟相机。")]
            public CinemachineCamera vcam;

            [Tooltip("VirtualCamera：Screen = 贴屏，HardCut = 移动 XR rig 硬切到 VC，CameraSwitch = 实验性相机替换。")]
            public CinematicPresenterMode cinematicMode =
                CinematicPresenterMode.Screen;
        }

        [Serializable]
        public sealed class TutorialStep
        {
            [Tooltip("步骤名（编辑器可视化用）。")]
            public string title;

            [Tooltip("进入本步时执行的动作，按顺序。")]
            public List<TutorialAction> actions = new List<TutorialAction>();

            [Tooltip("完成本步要等待什么。")]
            public WaitMode wait = WaitMode.Seconds;

            [Tooltip("Seconds 模式的秒数。")]
            public float seconds = 1f;

            [Tooltip("PlayerMoved 的累计位移阈值（米）。")]
            public float moveThreshold = 0.4f;

            [Header("等待引用（按 wait 模式取用）")]
            [Tooltip("StoryNodeMarked：要等待的故事节点 id。")]
            public string nodeId;
            public LunaTTSController tts;
            public TutorialZone zone;
            public TouchSwitch switchSource;
            public KeywordGate gate;
            public TVChoiceBoard board;

            [Tooltip("OptionChosen 的期望选项序号；-1 = 任意。")]
            public int choiceIndex = -1;

            public Grabbable grabbable;
            public MagnetAnchor magnet;

            [Header("分支（仅 Wait = OptionChosen 时生效）")]
            [Tooltip(
                "按选项序号指定下一步的绝对索引：" +
                "[0] 对应第一个选项，[1] 对应第二个。\n" +
                "留空或填 -1 表示顺序执行下一步。"
            )]
            public int[] nextStepByChoice = new int[0];

            [Tooltip("KnocksReached：要等待的敲门目标。")]
            public KnockableTarget knockTarget;
        }

        [Tooltip("教程序列。")]
        [SerializeField] private List<TutorialStep> steps = new List<TutorialStep>();

        [Tooltip("Awake 时是否清空 StoryRuntime 的静态进度。复盘序列应关闭。")]
        [SerializeField] private bool resetStoryRuntimeOnAwake = true;

        [Tooltip("开局是否延迟几秒再启动（给场景加载留时间）。")]
        [SerializeField, Min(0f)] private float startDelay = 0.5f;

        [Tooltip("启动前要搬到锚点的道具（复盘复用挂绳）。留空则不搬。")]
        [SerializeField] private Transform moveStartTarget;

        [Tooltip("moveStartTarget 的落点。")]
        [SerializeField] private Transform moveStartAnchor;

        [Tooltip("全部完成后是否禁用自身。")]
        [SerializeField] private bool disableWhenDone = false;

        [Header("问答")]
        [Tooltip("教程期间暂停 LLM 问答（避免 THINKING 盖住字幕），" +
                 "教程结束后自动恢复。语音识别本身不受影响。")]
        [SerializeField] private bool pauseChatDuringTutorial = true;

        [Header("运行时状态（只读）")]
        [SerializeField] private int currentStep = -1;
        [SerializeField] private string currentTitle = "(not started)";

        public int CurrentStep => currentStep;
        public bool Finished { get; private set; }

        private float stepStartTime;
        private Vector3 moveStartPos;
        private bool moveStartSet;
        private VoiceChatController chat;
        private NPCChatController tutorialNpc;
        private int voicePlayCount;
        private EmissiveDimmer dimmer;
        private VrCinematicScreen cinematicScreen;
        private VrScreenFade screenFade;
        private RecapMusic music;
        private RecapCredits credits;
        private JoystickLocomotion locomotion;
        private bool pendingFadeIn;
        private float pendingFadeInDuration = 0.35f;
        private PullCordSwitch pendingSwitchDrop;

        [Header("复盘黑场")]
        [Tooltip(
            "进入本序列时把环境光、天空盒、方向光全部压成纯黑，" +
            "室内只保留场景里自己摆放的灯光。关闭/结束时自动恢复。\n" +
            "复盘序列（resetStoryRuntimeOnAwake 关闭）会自动启用，无需手动勾选。"
        )]
        [SerializeField] private bool blackOutEnvironment = false;

        [Header("舞台灯光切换（复盘序列生效）")]
        [Tooltip(
            "切换到带聚光灯的分镜时：先停顿这么久，再播放开灯音效并点亮；" +
            "离开时同样先停顿，再播放关灯音效并熄灭，最后进入下一步。"
        )]
        [SerializeField, Min(0f)] private float stageLightDelay = 0.9f;

        [Tooltip("聚光灯亮起时播放的音效。")]
        [SerializeField] private AudioClip stageLightOnClip;

        [Tooltip("聚光灯熄灭时播放的音效。")]
        [SerializeField] private AudioClip stageLightOffClip;

        [SerializeField, Range(0f, 1f)] private float stageLightVolume = 0.8f;

        private GameObject currentStageLightRoot;
        private bool transitioning;
        private Coroutine transitionRoutine;

        private bool environmentSaved;
        private UnityEngine.Rendering.AmbientMode savedAmbientMode;
        private Color savedAmbientLight;
        private Color savedAmbientSky;
        private Color savedAmbientEquator;
        private Color savedAmbientGround;
        private float savedAmbientIntensity;
        private Material savedSkybox;
        private float savedReflectionIntensity;
        private SphericalHarmonicsL2 savedAmbientProbe;
        private Camera[] savedCameras;
        private Color[] savedCameraBackgrounds;
        private bool savedDimmerFound;
        private bool savedDimmed;
        private Light[] savedDirectionals;
        private bool[] savedDirectionalEnabled;

        private void Awake()
        {
            // 清除 Inspector 里可能残留的运行时状态，
            // 避免第二次进入 Play 时直接判定为已完成。
            Finished = false;
            currentStep = -1;
            currentTitle = "(not started)";
            voiceRoutine = null;
            voiceQueue.Clear();
            pendingFadeIn = false;
            pendingSwitchDrop = null;

            // StoryRuntime 是静态进度，Editor 跨 Play 会残留。
            // 教程每次进入都清空；复盘序列不能清，否则会抹掉通关进度。
            if (resetStoryRuntimeOnAwake)
                StoryRuntime.Reset();
        }
        private CharacterController playerBody;
        private Transform playerEye;
        private Camera cachedEye;

        private float ttsDoneGrace = 0.5f;

        private void Start()
        {
            playerBody = FindFirstObjectByType<CharacterController>();
            cinematicScreen = GetComponent<VrCinematicScreen>();
            screenFade = GetComponent<VrScreenFade>();
            music = GetComponent<RecapMusic>();
            credits = GetComponent<RecapCredits>();
            locomotion = FindFirstObjectByType<JoystickLocomotion>(
                FindObjectsInactive.Include
            );

            if (Camera.main != null)
                playerEye = Camera.main.transform;

            // 教程无条件绕过 LLM 与 TTS：项目没有存档，每次进入都完整
            // 走一遍教程，台词全部来自录音。这里不依赖 Inspector 开关。
            chat = FindFirstObjectByType<VoiceChatController>();

            if (chat != null)
                chat.SetChatEnabled(false);

            tutorialNpc = FindFirstObjectByType<NPCChatController>();

            if (tutorialNpc != null)
                tutorialNpc.enabled = false;

            LunaTTSController tts =
                FindFirstObjectByType<LunaTTSController>();

            if (tts != null)
                tts.StopSpeaking();

            EnsureSingleListener();
            AuditAudio("start");
            PlaceStartProp();

            Invoke(nameof(Begin), startDelay);

            StartCoroutine(AudioProbe());
        }

        /// <summary>
        /// 把需要复用的道具搬到演出锚点。
        /// 复盘直接激活本对象时也要生效，所以放在 Start 而不是入口脚本里。
        /// </summary>
        private void PlaceStartProp()
        {
            if (moveStartTarget == null || moveStartAnchor == null)
                return;

            moveStartTarget.SetPositionAndRotation(
                moveStartAnchor.position,
                moveStartAnchor.rotation
            );

            Physics.SyncTransforms();
        }

        /// <summary>
        /// 检测音频时钟是否与真实时间同步。dspTime 偏离真实时间
        /// 说明音频设备采样率失配，缓冲区会下溢，表现为没有声音
        /// 但 isPlaying 仍为 true。
        /// </summary>
        private System.Collections.IEnumerator AudioProbe()
        {
            yield return null;

            double before = AudioSettings.dspTime;
            float start = Time.realtimeSinceStartup;

            yield return new WaitForSecondsRealtime(0.5f);

            float real = Time.realtimeSinceStartup - start;
            double dsp = AudioSettings.dspTime - before;
            float ratio = real > 0.05f ? (float)(dsp / real) : 0f;

            Debug.Log(
                $"[TUTORIAL] dsp probe: real={real:F3}s " +
                $"dsp={dsp:F3}s ratio={ratio:F2} " +
                $"timeScale={Time.timeScale} " +
                $"rate={AudioSettings.outputSampleRate} " +
                $"speaker={AudioSettings.speakerMode}",
                this
            );

            if (ratio > 1.5f)
            {
                // 绝不能在这里 AudioSettings.Reset：它会重启整个音频子系统，
                // 把已经建立的 Microphone 会话一起拆掉，之后录音只有静音。
                // FinalProject 没有 TutorialDirector，所以语音一直正常。
                Debug.LogWarning(
                    $"[TUTORIAL] audio clock {ratio:F1}x real time. " +
                    "Skipping AudioSettings.Reset: it would tear down " +
                    "the active Microphone session and silence speech input.",
                    this
                );
            }
        }

        /// <summary>
        /// 场景里同时存在两个 AudioListener（桌面 Main Camera 与
        /// [BuildingBlock] Camera Rig）。Unity 只认一个，多出来的
        /// 会让声音在两次 Play 之间表现不一致。这里保留与主相机
        /// 同属一个层级的那一个，其余禁用。
        /// </summary>
        private void EnsureSingleListener()
        {
            AudioListener[] all = FindObjectsByType<AudioListener>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

            if (all.Length <= 1)
                return;

            Camera camera = Camera.main;
            AudioListener keep = null;

            if (camera != null)
                keep = camera.GetComponentInParent<AudioListener>();

            if (keep == null)
            {
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i].isActiveAndEnabled)
                    {
                        keep = all[i];
                        break;
                    }
                }
            }

            if (keep == null)
                keep = all[0];

            int disabled = 0;

            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == keep)
                    continue;

                all[i].enabled = false;
                disabled++;
            }

            Debug.Log(
                $"[TUTORIAL] audio listeners: kept '{keep.name}', " +
                $"disabled {disabled} duplicate(s).",
                this
            );
        }

        private void AuditAudio(string tag)
        {
            AudioListener[] all = FindObjectsByType<AudioListener>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

            var builder = new System.Text.StringBuilder();

            builder.Append("[TUTORIAL] audio ").Append(tag)
                .Append(": listeners=").Append(all.Length);

            for (int i = 0; i < all.Length; i++)
            {
                builder.Append(" | ").Append(all[i].name)
                    .Append(" enabled=").Append(all[i].enabled)
                    .Append(" active=").Append(all[i].isActiveAndEnabled);
            }

            builder.Append(" | rate=").Append(AudioSettings.outputSampleRate)
                .Append(" | volume=").Append(AudioListener.volume)
                .Append(" | pause=").Append(AudioListener.pause);

            Debug.Log(builder.ToString(), this);
        }

        private void Begin()
        {
            ApplyEnvironmentBlackout();
            music?.PlayMystery();

            if (steps.Count == 0)
            {
                Debug.LogWarning(
                    "[TUTORIAL] TutorialDirector: no steps.", this);
                return;
            }

            EnterStep(0);
        }

        // ---------------- 复盘黑场 ----------------

        /// <summary>
        /// 环境光 / 天空盒 / 方向光都是全局设置，靠墙体是挡不住的：
        /// 即使盒子完全封闭，室内的漫反射仍会被天空光点亮。
        /// 复盘期间把它们全部压成纯黑，只让场景里自己摆的灯光参与照明。
        /// </summary>
        public void ApplyEnvironmentBlackout()
        {
            // 不能只依赖 Inspector 勾选：blackOutEnvironment 是后加的字段，
            // 旧场景在内存里没有序列化它时会读成 false，黑场就静默失效。
            // 复盘序列的特征是不重置 StoryRuntime，以此作为兜底条件。
            bool wantBlackout =
                blackOutEnvironment || !resetStoryRuntimeOnAwake;

            if (!wantBlackout || environmentSaved)
                return;

            environmentSaved = true;

            savedAmbientMode = RenderSettings.ambientMode;
            savedAmbientLight = RenderSettings.ambientLight;
            savedAmbientSky = RenderSettings.ambientSkyColor;
            savedAmbientEquator = RenderSettings.ambientEquatorColor;
            savedAmbientGround = RenderSettings.ambientGroundColor;
            savedAmbientIntensity = RenderSettings.ambientIntensity;
            savedSkybox = RenderSettings.skybox;
            savedReflectionIntensity = RenderSettings.reflectionIntensity;
            savedAmbientProbe = RenderSettings.ambientProbe;

            // 相机 Clear Flags 是 Skybox，skybox 置空后会回落到背景色，
            // 所以背景色也要一起压黑（和 LightGroup 的做法一致）。
            savedCameras = FindObjectsByType<Camera>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

            savedCameraBackgrounds = new Color[savedCameras.Length];

            for (int i = 0; i < savedCameras.Length; i++)
                savedCameraBackgrounds[i] = savedCameras[i].backgroundColor;

            // 关键：URP 的环境光来自烘焙球谐，只改 ambientLight /
            // ambientIntensity 不会让 SH 重算，画面仍然是亮的。
            // 这里直接把 probe 换成全零并让 GI 刷新（同 LightGroup）。
            RenderSettings.ambientMode =
                UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;
            RenderSettings.ambientSkyColor = Color.black;
            RenderSettings.ambientEquatorColor = Color.black;
            RenderSettings.ambientGroundColor = Color.black;
            RenderSettings.ambientProbe = new SphericalHarmonicsL2();
            RenderSettings.ambientIntensity = 0f;

            // 天空盒同时是反射源：置空并把反射强度压到 0，
            // 避免光滑材质把外面的天空反射进黑场。
            RenderSettings.skybox = null;
            RenderSettings.reflectionIntensity = 0f;

            for (int i = 0; i < savedCameras.Length; i++)
            {
                if (savedCameras[i] != null)
                    savedCameras[i].backgroundColor = Color.black;
            }

            DynamicGI.UpdateEnvironment();

            Light[] lights = FindObjectsByType<Light>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

            var directionals = new System.Collections.Generic.List<Light>();
            var states = new System.Collections.Generic.List<bool>();

            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] == null ||
                    lights[i].type != LightType.Directional)
                {
                    continue;
                }

                directionals.Add(lights[i]);
                states.Add(lights[i].enabled);
                lights[i].enabled = false;
            }

            savedDirectionals = directionals.ToArray();
            savedDirectionalEnabled = states.ToArray();

            // 同一个机制的最后一块：Leartes 室内资产用 Emission 模拟烘焙光，
            // 环境光清零后墙和道具仍会自己发亮，必须一起压掉。
            EmissiveDimmer dimmer = EmissiveDimmer.EnsureExists();
            savedDimmerFound = dimmer != null;
            savedDimmed = dimmer != null && dimmer.IsDimmed;

            if (dimmer != null)
                dimmer.SetDimmed(true);

            Debug.Log(
                "[TUTORIAL] 复盘黑场：环境光已置黑，天空盒已移除，" +
                "方向光已关闭 " + savedDirectionals.Length + " 盏。",
                this
            );
        }

        private void RestoreEnvironment()
        {
            if (!environmentSaved)
                return;

            environmentSaved = false;

            RenderSettings.ambientMode = savedAmbientMode;
            RenderSettings.ambientLight = savedAmbientLight;
            RenderSettings.ambientSkyColor = savedAmbientSky;
            RenderSettings.ambientEquatorColor = savedAmbientEquator;
            RenderSettings.ambientGroundColor = savedAmbientGround;
            RenderSettings.ambientIntensity = savedAmbientIntensity;
            RenderSettings.ambientProbe = savedAmbientProbe;
            RenderSettings.skybox = savedSkybox;
            RenderSettings.reflectionIntensity = savedReflectionIntensity;

            if (savedCameras != null)
            {
                for (int i = 0; i < savedCameras.Length; i++)
                {
                    if (savedCameras[i] != null)
                        savedCameras[i].backgroundColor =
                            savedCameraBackgrounds[i];
                }
            }

            savedCameras = null;
            savedCameraBackgrounds = null;

            DynamicGI.UpdateEnvironment();

            if (savedDirectionals != null)
            {
                for (int i = 0; i < savedDirectionals.Length; i++)
                {
                    if (savedDirectionals[i] != null)
                        savedDirectionals[i].enabled =
                            savedDirectionalEnabled[i];
                }
            }

            savedDirectionals = null;
            savedDirectionalEnabled = null;

            if (savedDimmerFound)
            {
                EmissiveDimmer dimmer = EmissiveDimmer.EnsureExists();

                if (dimmer != null)
                    dimmer.SetDimmed(savedDimmed);
            }

            savedDimmerFound = false;
        }

        private void OnEnable()
        {
            // 本对象由入口脚本 SetActive(true) 打开（场景里默认是关的），
            // 在这里就压黑，开场第一帧起就是纯黑，不会先闪一下亮房间。
            ApplyEnvironmentBlackout();
        }

        /// <summary>
        /// 复盘结束后：配乐先淡出，再交给职员表（职员表自己播一遍 mystery）。
        /// </summary>
        private void BeginCredits()
        {
            Debug.Log(
                "[TUTORIAL.BeginCredits] credits=" + (credits != null) +
                ", music=" + (music != null),
                this
            );

            if (credits == null)
            {
                Debug.LogError(
                    "[TUTORIAL.BeginCredits] RecapCredits 组件丢失，" +
                    "无法播放职员表。",
                    this
                );

                music?.FadeOutAndStop(null);
                return;
            }

            if (music != null)
                music.FadeOutAndStop(() => credits.Begin(this));
            else
                credits.Begin(this);
        }

        private void OnDisable()
        {
            transitionRoutine = null;
            transitioning = false;
            currentStageLightRoot = null;

            music?.StopImmediate();

            RestoreEnvironment();
        }

        private void OnDestroy()
        {
            RestoreEnvironment();
        }

        /// <summary>
        /// 开发者跳过：立即结束教程，恢复问答并停掉旁白。
        /// 由 DevTutorialSkip 在 F1 时调用。
        /// </summary>
        public void SkipToEnd()
        {
            if (transitionRoutine != null)
            {
                StopCoroutine(transitionRoutine);
                transitionRoutine = null;
            }

            transitioning = false;
            currentStageLightRoot = null;

            CancelInvoke();
            StopAllCoroutines();
            StopVoice();

            Finished = true;
            currentTitle = "(skipped for dev)";
            voiceRoutine = null;
            voiceQueue.Clear();

            if (chat != null)
                chat.SetChatEnabled(true);

            if (tutorialNpc != null)
                tutorialNpc.enabled = true;

            HintToast.Hide();
            Game.UI.DialogueBubble.HideCurrent();

            cinematicScreen?.Hide();
            screenFade?.SetBlack(false);
            SetPlayerControl(true);

            foreach (KnockableTarget target in FindObjectsByType
                     <KnockableTarget>(FindObjectsSortMode.None))
            {
                target.ResetKnocks();
            }

            Debug.Log("[TUTORIAL] skipped to end (dev).", this);
        }

        private void Update()
        {
            if (Finished || currentStep < 0 || currentStep >= steps.Count)
                return;

            // 队列自愈：任何异常路径把协程弄丢时，只要还有台词就重新拉起来。
            if (voiceRoutine == null && voiceQueue.Count > 0)
                voiceRoutine = StartCoroutine(VoiceQueueRoutine());

            TryApplyPendingFadeIn();
            TryDropPendingSwitch();

            // 灯光过渡协程进行中，先不要重复判定完成。
            if (transitioning)
                return;

            if (IsStepComplete(steps[currentStep]))
            {
                TutorialStep current = steps[currentStep];
                int next = currentStep + 1;

                if (current.wait == WaitMode.OptionChosen &&
                    current.board != null &&
                    current.board.HasChoice &&
                    current.nextStepByChoice != null)
                {
                    int choice = current.board.ChosenIndex;

                    if (choice >= 0 &&
                        choice < current.nextStepByChoice.Length &&
                        current.nextStepByChoice[choice] >= 0)
                    {
                        next = current.nextStepByChoice[choice];
                    }
                }

                if (next >= steps.Count)
                {
                    Finished = true;
                    currentTitle = "(finished)";
                    Debug.Log("[TUTORIAL] all steps finished.", this);

                    if (chat != null)
                        chat.SetChatEnabled(true);

                    if (tutorialNpc != null)
                        tutorialNpc.enabled = true;

                    // 只有复盘序列才接职员表；普通教程结束保持原有行为。
                    if (credits != null)
                        BeginCredits();

                    return;
                }

                BeginStepTransition(next);            }
        }

        /// <summary>复盘序列才启用「停顿 + 开关灯音效」的舞台切换。</summary>
        private bool StageLightsEnabled => !resetStoryRuntimeOnAwake;

        /// <summary>
        /// 找本步用来点亮舞台的根物体：被 SetActive(true) 打开且子树里有 Light。
        /// 复盘分镜的聚光灯都挂在各自分组下，据此自动识别，无需逐步配置。
        /// </summary>
        private static GameObject FindStageLightRoot(TutorialStep step)
        {
            if (step == null || step.actions == null)
                return null;

            for (int i = 0; i < step.actions.Count; i++)
            {
                TutorialAction action = step.actions[i];

                if (action == null ||
                    action.kind != ActionKind.SetActive ||
                    !action.boolValue ||
                    action.target == null)
                {
                    continue;
                }

                if (action.target.GetComponentsInChildren<Light>(true)
                        .Length > 0)
                {
                    return action.target;
                }
            }

            return null;
        }

        private void PlayStageLightSound(AudioClip clip)
        {
            if (clip == null)
                return;

            Transform head = Camera.main != null
                ? Camera.main.transform
                : playerEye;

            Vector3 at = head != null ? head.position : transform.position;
            AudioSource.PlayClipAtPoint(clip, at, stageLightVolume);
        }

        /// <summary>
        /// 带过渡地进入下一步：先等一会儿关掉上一组灯并播放关灯音效，
        /// 再等一会儿连同开灯音效一起点亮下一组并开始台词。
        /// </summary>
        private void BeginStepTransition(int index)
        {
            if (transitioning)
                return;

            if (!StageLightsEnabled)
            {
                EnterStep(index);
                return;
            }

            transitionRoutine = StartCoroutine(
                StepTransitionRoutine(index)
            );
        }

        private System.Collections.IEnumerator StepTransitionRoutine(
            int index)
        {
            transitioning = true;

            GameObject previous = currentStageLightRoot;
            currentStageLightRoot = null;

            if (previous != null && previous.activeSelf)
            {
                if (stageLightDelay > 0f)
                    yield return new WaitForSecondsRealtime(stageLightDelay);

                PlayStageLightSound(stageLightOffClip);
                previous.SetActive(false);
            }

            TutorialStep step = steps[index];
            GameObject next = FindStageLightRoot(step);

            // 先让舞台空一会儿，再和开灯音效一起开始本步。
            if (next != null && stageLightDelay > 0f)
                yield return new WaitForSecondsRealtime(stageLightDelay);

            PrepareStep(index);
            currentStageLightRoot = next;

            if (next != null)
                PlayStageLightSound(stageLightOnClip);

            RunStepActions(step);

            transitioning = false;
            transitionRoutine = null;
        }

        /// <summary>
        /// FadeInAfterVoice：等本步台词真正播完再淡入，
        /// 这样黑屏旁白结束时画面已经恢复，玩家能看到挂绳。
        /// </summary>
        private void TryApplyPendingFadeIn()
        {
            if (!pendingFadeIn)
                return;

            if (IsVoicePlaying)
                return;

            TutorialStep step = steps[currentStep];

            if (step != null && step.tts != null && step.tts.IsSpeaking)
                return;

            pendingFadeIn = false;

            if (screenFade == null)
                screenFade = GetComponent<VrScreenFade>();

            screenFade?.FadeIn(pendingFadeInDuration);
        }

        /// <summary>
        /// 本步内容（台词）播完后才把挂绳放下来，
        /// 玩家一眼就能判断「现在可以拉」。
        /// </summary>
        private void TryDropPendingSwitch()
        {
            if (pendingSwitchDrop == null)
                return;

            if (IsVoicePlaying)
                return;

            TutorialStep step = steps[currentStep];

            if (step != null && step.tts != null && step.tts.IsSpeaking)
                return;

            PullCordSwitch cord = pendingSwitchDrop;
            pendingSwitchDrop = null;
            cord.DropIn();
        }

        private void EnterStep(int index)
        {
            if (currentStep == index && Time.time - stepStartTime < 0.05f)
            {
                Debug.LogWarning(
                    $"[TUTORIAL] EnterStep({index}) 重复调用，已忽略。",
                    this
                );

                return;
            }

            PrepareStep(index);

            TutorialStep step = steps[index];
            currentStageLightRoot = FindStageLightRoot(step);
            RunStepActions(step);
        }

        /// <summary>只做步骤状态初始化与日志，不动场上的灯光和台词。</summary>
        private void PrepareStep(int index)
        {
            currentStep = index;

            // 配乐：开场到复盘 09 用 mystery，进入复盘 10 起切 tension。
            if (music != null)
            {
                if (index == 0)
                    music.PlayMystery();
                else if (index >= 10)
                    music.PlayTension();
            }

            TutorialStep step = steps[index];
            currentTitle = step.title;
            stepStartTime = Time.time;
            moveStartSet = false;
            pendingFadeIn = false;
            pendingSwitchDrop = null;

            if ((step.wait == WaitMode.KeywordHeard ||
                 step.wait == WaitMode.KeywordAnswerFinished) &&
                step.gate != null)
            {
                step.gate.Reset();
            }

            if (step.wait == WaitMode.KnocksReached)
                step.knockTarget?.ResetKnocks();

            if (step.switchSource is PullCordSwitch cord)
                cord.ResetSwitch();

            Debug.Log($"[TUTORIAL] step {index}: {step.title}", this);
        }

        /// <summary>执行本步全部动作，并在台词结束后放下挂绳。</summary>
        private void RunStepActions(TutorialStep step)
        {
            if (step.actions != null)
            {
                for (int i = 0; i < step.actions.Count; i++)
                    RunAction(step.actions[i]);
            }

            // 有台词的步骤：等台词播完再放绳；没有台词则马上放。
            pendingSwitchDrop = step.switchSource as PullCordSwitch;
            TryDropPendingSwitch();
        }

        private bool IsStepComplete(TutorialStep step)
        {
            switch (step.wait)
            {
                case WaitMode.None:
                    return true;

                case WaitMode.Seconds:
                    return Time.time - stepStartTime >= step.seconds;

                case WaitMode.TtsFinished:
                    if (Time.time - stepStartTime < ttsDoneGrace)
                        return false;

                    if (voiceRoutine != null)
                        return false;

                    return step.tts == null || !step.tts.IsSpeaking;

                case WaitMode.PlayerMoved:
                {
                    Vector3 pos = PlayerPosition();

                    if (!moveStartSet)
                    {
                        moveStartPos = pos;
                        moveStartSet = true;
                        return false;
                    }

                    return Vector3.Distance(pos, moveStartPos) >=
                           step.moveThreshold;
                }

                case WaitMode.PlayerInZone:
                    return step.zone != null && step.zone.PlayerInside;

                case WaitMode.SwitchFlipped:
                    return step.switchSource != null &&
                           step.switchSource.Flipped;

                case WaitMode.KeywordHeard:
                    return step.gate != null && step.gate.Triggered;

                case WaitMode.KeywordAnswerFinished:
                {
                    if (step.gate == null || !step.gate.Triggered)
                        return false;

                    if (chat == null || tutorialNpc == null)
                        return false;

                    string question = step.gate.LastMatchText;

                    // Whisper 的命中不等于这句话已送入 LLM：只有实际
                    // 接受并完成同一文本的成功请求，才允许推进教程。
                    if (chat.LastAcceptedText != question)
                    {
                        if (!tutorialNpc.IsBusy)
                        {
                            Debug.LogWarning(
                                "[TUTORIAL] keyword was not accepted; " +
                                "gate reset for retry.",
                                this
                            );
                            step.gate.Reset();
                        }

                        return false;
                    }

                    if (chat.LastCompletedText != question)
                        return false;

                    if (!chat.LastCompletionSucceeded)
                    {
                        Debug.LogWarning(
                            "[TUTORIAL] keyword answer failed; " +
                            "gate reset for retry.",
                            this
                        );
                        step.gate.Reset();
                        return false;
                    }

                    if (tutorialNpc.IsBusy || IsVoicePlaying)
                        return false;

                    return step.tts == null || !step.tts.IsSpeaking;
                }

                case WaitMode.StoryNodeMarked:
                {
                    if (string.IsNullOrWhiteSpace(step.nodeId))
                        return false;

                    if (!StoryRuntime.IsNodeTriggered(step.nodeId))
                        return false;

                    if (tutorialNpc != null && tutorialNpc.IsBusy)
                        return false;

                    if (IsVoicePlaying)
                        return false;

                    return step.tts == null || !step.tts.IsSpeaking;
                }

                case WaitMode.KnocksReached:
                    return step.knockTarget != null &&
                           step.knockTarget.Reached;

                case WaitMode.SwitchFlippedAndTtsFinished:
                    if (step.switchSource == null ||
                        !step.switchSource.Flipped)
                    {
                        return false;
                    }

                    // 拉绳要等回收动作播完，再进入下一步。
                    if (!step.switchSource.ReadyForNext)
                        return false;

                    if (Time.time - stepStartTime < ttsDoneGrace)
                        return false;

                    if (voiceRoutine != null)
                        return false;

                    return step.tts == null || !step.tts.IsSpeaking;

                case WaitMode.OptionChosen:
                    return step.board != null &&
                           step.board.HasChoice &&
                           (step.choiceIndex < 0 ||
                            step.board.ChosenIndex == step.choiceIndex);

                case WaitMode.ObjectGrabbed:
                    return step.grabbable != null && step.grabbable.IsHeld;

                case WaitMode.ObjectSnapped:
                    return step.magnet != null && step.magnet.HasAttached;

                default:
                    return true;
            }
        }

        private struct VoiceLine
        {
            public string text;
            public string translation;
            public AudioClip clip;
            public LunaTTSController tts;
        }

        private readonly Queue<VoiceLine> voiceQueue =
            new Queue<VoiceLine>();

        private AudioSource voiceSource;
        private Coroutine voiceRoutine;

        /// <summary>预录旁白或排队中的台词是否仍在播放。</summary>
        public bool IsVoicePlaying =>
            voiceRoutine != null || voiceQueue.Count > 0;

        /// <summary>
        /// 把一句台词加入播放队列。同一 Step 里的多个 Speak
        /// 会按顺序依次播完，不会互相打断。
        /// clip 为空时回退到 TTS。
        /// </summary>
        private void EnqueueVoice(
            string text,
            string translation,
            AudioClip clip,
            LunaTTSController tts)
        {
            if (clip == null && tts == null)
                return;

            if (clip != null)
            {
                foreach (VoiceLine pending in voiceQueue)
                {
                    if (pending.clip == clip)
                    {
                        Debug.LogWarning(
                            $"[TUTORIAL] step {currentStep}: 录音 " +
                            $"'{clip.name}' 已在队列中，跳过重复播放。",
                            this
                        );

                        return;
                    }
                }
            }

            Debug.Log(
                $"[TUTORIAL] enqueue step {currentStep}: " +
                (clip != null ? clip.name : "(tts)"),
                this
            );

            voiceQueue.Enqueue(new VoiceLine
            {
                text = text,
                translation = translation,
                clip = clip,
                tts = tts
            });

            if (voiceRoutine == null)
                voiceRoutine = StartCoroutine(VoiceQueueRoutine());
        }

        private IEnumerator VoiceQueueRoutine()
        {
            while (voiceQueue.Count > 0)
            {
                VoiceLine line = voiceQueue.Dequeue();

                if (line.clip != null)
                {
                    if (!string.IsNullOrWhiteSpace(line.text))
                        // 必须用 ShowSticky：DialogueBubble.Show 打字完成后
                        // 会触发 SpeechRequested，TTS 会把同一句再朗读一遍，
                        // 造成「录音 + TTS」双声和 THINKING。
                        Game.UI.DialogueBubble.Instance?.ShowSticky(
                            line.text
                        );

                    // 教程语音完全独立于 TTS：每次播放新建 AudioSource，
                    // 播完立即销毁，避免任何跨次运行的状态残留。
                    AudioListener.pause = false;
                    AudioListener.volume = 1f;

                    // 每次播放都新建 AudioSource，不复用。
                    // 复用会把上一次运行的 clip / mute / 输出路由
                    // 残留到下一次，表现为“第二次进入 Play 没声音”。
                    var voiceObject = new GameObject("Tutorial Voice");
                    voiceObject.transform.SetParent(transform, false);

                    AudioSource source =
                        voiceObject.AddComponent<AudioSource>();

                    source.playOnAwake = false;
                    source.loop = false;
                    source.spatialBlend = 0f;
                    source.spatialize = false;
                    source.volume = 1f;
                    source.mute = false;
                    source.clip = line.clip;
                    source.Play();

                    voiceSource = source;
                    voicePlayCount++;

                    Debug.Log(
                        $"[TUTORIAL] voice #{voicePlayCount} " +
                        $"'{line.clip.name}' " +
                        $"loadState={line.clip.loadState}, " +
                        $"len={line.clip.length:F2}s, " +
                        $"playing={source.isPlaying}, " +
                        $"volume={source.volume}, " +
                        $"mute={source.mute}, " +
                        $"listener={AudioListener.volume}, " +
                        $"paused={AudioListener.pause}",
                        this
                    );

                    // 用 clip 长度计时，不用 isPlaying：
                    // AudioSource 若被外部暂停 / 静音，isPlaying 会立刻
                    // 变 false，导致整句被瞬间跳过、听起来没有声音。
                    float duration = line.clip.length;
                    float elapsed = 0f;

                    while (elapsed < duration)
                    {
                        elapsed += Time.unscaledDeltaTime;
                        yield return null;
                    }

                    if (voiceObject != null)
                        Destroy(voiceObject);

                    voiceSource = null;

                    if (voiceQueue.Count == 0)
                        Game.UI.DialogueBubble.HideCurrent();
                }
                else if (line.tts != null)
                {
                    bool bilingual =
                        !string.IsNullOrWhiteSpace(line.translation) &&
                        Game.UI.DialogueBubble.Instance != null;

                    if (bilingual)
                    {
                        bool finished = false;

                        // 先收掉上一句（含可能残留的播放/状态），再显示新字幕。
                        line.tts.StopSpeaking();

                        // 只显示双语字幕，不通过 SpeechRequested 事件触发朗读；
                        // 朗读由下面显式启动，并用回调精确判断结束，
                        // 不再依赖 IsSpeaking / IsTyping（这两个标志一旦
                        // 被上一句卡住，后面所有台词都会静音且没有报错）。
                        Game.UI.DialogueBubble.Instance.ShowBilingual(
                            line.text,
                            line.translation,
                            false,
                            false
                        );

                        line.tts.SpeakBilingual(
                            line.text,
                            () => finished = true
                        );

                        // 硬上限：即使 TTS 内部卡住，也只阻塞这一句，不会拖死整段。
                        float limit = Mathf.Clamp(
                            line.text.Length * 0.14f + 12f,
                            15f,
                            90f
                        );

                        float waited = 0f;

                        while (!finished && waited < limit)
                        {
                            waited += Time.unscaledDeltaTime;
                            yield return null;
                        }

                        if (!finished)
                        {
                            Debug.LogWarning(
                                $"[TUTORIAL] step {currentStep}: 第 " +
                                $"{voicePlayCount + 1} 句配音超时 " +
                                $"({waited:0.0}s)，强制继续。" +
                                $" tts[{line.tts.DebugState}] " +
                                $"text[{line.text.Length}字]",
                                this
                            );

                            line.tts.StopSpeaking();
                        }
                    }
                    else
                    {
                        line.tts.ReadLetter(line.text);

                        // TTS 启动有半拍延迟，先等一小段再判 IsSpeaking。
                        yield return new WaitForSeconds(ttsDoneGrace);

                        float guard = 0f;
                        float limit = Mathf.Clamp(
                            line.text.Length * 0.14f + 12f,
                            15f,
                            90f
                        );

                        while ((line.tts.IsSpeaking ||
                                (Game.UI.DialogueBubble.Instance != null &&
                                 Game.UI.DialogueBubble.Instance.IsTyping)) &&
                               guard < limit)
                        {
                            guard += Time.unscaledDeltaTime;
                            yield return null;
                        }
                    }
                }
            }

            voiceRoutine = null;
        }

        private void StopVoice()
        {
            voiceQueue.Clear();

            if (voiceRoutine != null)
            {
                StopCoroutine(voiceRoutine);
                voiceRoutine = null;
            }

            if (voiceSource != null)
            {
                voiceSource.Stop();

                if (voiceSource.gameObject != null)
                    Destroy(voiceSource.gameObject);

                voiceSource = null;
            }

            Game.UI.DialogueBubble.HideCurrent();
        }

        private Vector3 PlayerPosition()
        {
            // VR 里玩家通常没有 CharacterController（XR Origin 整体位移），
            // 用头显相机的位置最可靠。
            if (cachedEye == null)
                cachedEye = Camera.main;

            if (cachedEye != null)
                return cachedEye.transform.position;

            if (playerBody != null)
                return playerBody.transform.position;

            if (playerEye != null)
                return playerEye.position;

            return transform.position;
        }

        private void RunAction(TutorialAction action)
        {
            switch (action.kind)
            {
                case ActionKind.Speak:
                    if (action.clip == null)
                    {
                        // 没有预录旁白时回退到场景里的 LunaTTSController。
                        // 将来配好 clip 后，只需要在 Inspector 里填上，
                        // 这里的回退就会自动让出。
                        LunaTTSController tts =
                            FindFirstObjectByType<LunaTTSController>();

                        if (tts == null)
                        {
                            Debug.LogWarning(
                                "[TUTORIAL] Speak 没有录音也没有 TTS，跳过：" +
                                (string.IsNullOrEmpty(action.text)
                                    ? "(无文本)"
                                    : action.text),
                                this);
                            break;
                        }

                        EnqueueVoice(action.text, null, null, tts);
                    }
                    else
                    {
                        EnqueueVoice(action.text, null, action.clip, null);
                    }
                    break;

                case ActionKind.SpeakBilingual:
                {
                    LunaTTSController tts = action.tts;

                    if (tts == null)
                    {
                        tts = FindFirstObjectByType<LunaTTSController>();
                    }

                    if (tts == null)
                    {
                        Debug.LogWarning(
                            "[TUTORIAL] SpeakBilingual 没有 TTS，跳过：" +
                            (string.IsNullOrEmpty(action.text)
                                ? "(无文本)"
                                : action.text),
                            this);
                        break;
                    }

                    EnqueueVoice(
                        action.text,
                        action.textB,
                        null,
                        tts
                    );
                    break;
                }

                case ActionKind.FadeInAfterVoice:
                    if (screenFade == null)
                        screenFade = GetComponent<VrScreenFade>();

                    pendingFadeIn = true;
                    pendingFadeInDuration = action.floatValue > 0f
                        ? action.floatValue
                        : 0.35f;
                    break;

                case ActionKind.StopSpeak:
                    action.tts?.StopSpeaking();
                    StopVoice();
                    break;

                case ActionKind.ShowHint:
                    HintToast.Show(action.text, action.floatValue);
                    break;

                case ActionKind.HideHint:
                    HintToast.Hide();
                    break;

                case ActionKind.SetLights:
                    action.lights?.SetOn(action.boolValue);
                    break;

                case ActionKind.SetFsmState:
                    SceneStateMachine.TrySetState(
                        action.machineId,
                        action.stateId,
                        out string message);
                    Debug.Log("[TUTORIAL] fsm: " + message, this);
                    break;

                case ActionKind.RevealClue:
                {
                    var clues = FindFirstObjectByType
                        <Game.Interaction.SceneClueController>();

                    if (clues != null)
                    {
                        clues.TryReveal(action.clueId, out string result);
                        Debug.Log("[TUTORIAL] clue: " + result, this);
                    }
                    else
                    {
                        Debug.LogWarning(
                            "[TUTORIAL] no SceneClueController.", this);
                    }

                    break;
                }

                case ActionKind.Highlight:
                    OutlineHighlight.Set(action.target, true, null);
                    break;

                case ActionKind.Unhighlight:
                    OutlineHighlight.Set(action.target, false, null);
                    break;

                case ActionKind.PlayClip:
                    if (action.clip != null)
                    {
                        Vector3 at = action.at != null
                            ? action.at.position
                            : transform.position;
                        AudioSource.PlayClipAtPoint(action.clip, at);
                    }

                    break;

                case ActionKind.SetText:
                    if (action.textTarget != null)
                        action.textTarget.text = action.text;
                    break;

                case ActionKind.SetActive:
                    if (action.target != null)
                        action.target.SetActive(action.boolValue);
                    break;

                case ActionKind.ShowChoices:
                    action.board?.Show(action.text, action.textB);
                    break;

                case ActionKind.SetReadVersion:
                    action.diary?.SetVersion(action.intValue);
                    break;

                case ActionKind.SetEmissive:
                    if (dimmer == null)
                    {
                        dimmer = FindFirstObjectByType<EmissiveDimmer>(
                            FindObjectsInactive.Include
                        );
                    }

                    dimmer?.SetDimmed(action.boolValue);
                    break;

                case ActionKind.OpenDoor:
                    if (action.door != null)
                        action.door.Open();
                    break;

                case ActionKind.CloseDoor:
                    if (action.door != null)
                        action.door.Close();
                    break;

                case ActionKind.SetChatEnabled:
                    if (chat != null)
                        chat.SetChatEnabled(action.boolValue);

                    if (tutorialNpc != null)
                        tutorialNpc.enabled = action.boolValue;
                    break;

                case ActionKind.TeleportPlayer:
                    TeleportTo(action.teleportTarget);
                    break;

                case ActionKind.VirtualCamera:
                    if (cinematicScreen == null)
                        cinematicScreen = GetComponent<VrCinematicScreen>();

                    if (cinematicScreen == null)
                        cinematicScreen = FindFirstObjectByType
                            <VrCinematicScreen>(FindObjectsInactive.Include);

                    if (cinematicScreen != null)
                    {
                        if (action.boolValue)
                            cinematicScreen.Show(
                                action.vcam,
                                action.cinematicMode
                            );
                        else
                            cinematicScreen.Hide();
                    }

                    break;

                case ActionKind.SetPlayerControl:
                    SetPlayerControl(action.boolValue);
                    break;

                case ActionKind.FadeOut:
                    if (screenFade == null)
                        screenFade = GetComponent<VrScreenFade>();

                    if (screenFade != null)
                    {
                        screenFade.FadeOut(
                            action.floatValue > 0f
                                ? action.floatValue
                                : 0.35f
                        );
                    }

                    break;

                case ActionKind.FadeIn:
                    if (screenFade == null)
                        screenFade = GetComponent<VrScreenFade>();

                    if (screenFade != null)
                    {
                        screenFade.FadeIn(
                            action.floatValue > 0f
                                ? action.floatValue
                                : 0.35f
                        );
                    }

                    break;

                case ActionKind.RestoreEnvironment:
                    RestoreEnvironment();
                    currentStageLightRoot = null;
                    break;
            }
        }

        private void SetPlayerControl(bool value)
        {
            if (locomotion == null)
                locomotion = FindFirstObjectByType<JoystickLocomotion>(
                    FindObjectsInactive.Include
                );

            locomotion?.SetControlEnabled(value);
        }

        /// <summary>供职员表等外部流程把玩家硬切到指定锚点。</summary>
        public void TeleportToAnchor(Transform anchor)
        {
            TeleportTo(anchor);
        }

        /// <summary>
        /// 硬切瞬移：只移动水平位置并旋转朝向，不改变 Rig 的 Y。
        /// 目标 Transform 的 position 视为脚底落点，forward 视为最终朝向。
        /// </summary>
        private void TeleportTo(Transform target)
        {
            if (target == null)
                return;

            Transform head = Camera.main != null
                ? Camera.main.transform
                : playerEye;

            if (head == null)
                return;

            Transform rig = null;
            OVRCameraRig ovr = head.GetComponentInParent<OVRCameraRig>();

            if (ovr != null)
                rig = ovr.transform;

            if (rig == null)
            {
                JoystickLocomotion loco =
                    head.GetComponentInParent<JoystickLocomotion>();

                if (loco != null)
                    rig = loco.transform;
            }

            if (rig == null && playerBody != null)
                rig = playerBody.transform;

            if (rig == null || rig == head)
            {
                Vector3 headDelta = target.position - head.position;
                headDelta.y = 0f;
                head.position += headDelta;

                Vector3 flatForward = Vector3.ProjectOnPlane(
                    target.forward,
                    Vector3.up
                );

                if (flatForward.sqrMagnitude > 0.0001f)
                    head.rotation = Quaternion.LookRotation(
                        flatForward.normalized,
                        Vector3.up
                    );

                return;
            }

            Vector3 delta = target.position - head.position;
            delta.y = 0f;
            rig.position += delta;

            Vector3 headForward = Vector3.ProjectOnPlane(
                head.forward,
                Vector3.up
            );
            Vector3 targetForward = Vector3.ProjectOnPlane(
                target.forward,
                Vector3.up
            );

            if (headForward.sqrMagnitude > 0.0001f &&
                targetForward.sqrMagnitude > 0.0001f)
            {
                float yaw = Vector3.SignedAngle(
                    headForward.normalized,
                    targetForward.normalized,
                    Vector3.up
                );

                if (Mathf.Abs(yaw) > 0.01f)
                    rig.RotateAround(head.position, Vector3.up, yaw);
            }

            Physics.SyncTransforms();

            Debug.Log(
                $"[TUTORIAL] teleport -> {target.name} " +
                $"(head {head.position:F2})",
                this
            );
        }

        // ---------------- 编辑器调试 ----------------

        /// <summary>编辑器里从某步重新开始（运行时也可调）。</summary>
        public void RestartFrom(int index)
        {
            Finished = false;

            cinematicScreen?.Hide();
            screenFade?.SetBlack(false);
            SetPlayerControl(true);

            if (chat != null)
                chat.SetChatEnabled(false);

            if (transitionRoutine != null)
            {
                StopCoroutine(transitionRoutine);
                transitionRoutine = null;
            }

            transitioning = false;
            currentStageLightRoot = null;

            EnterStep(Mathf.Clamp(index, 0, steps.Count - 1));
        }

        [ContextMenu("Restart Tutorial")]
        private void RestartTutorial()
        {
            RestartFrom(0);
        }
    }
}
