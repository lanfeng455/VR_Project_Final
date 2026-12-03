using System;
using System.Collections;
using UnityEngine;
using Whisper;
using Whisper.Utils;

namespace Game.Voice
{
    /// <summary>
    /// 只负责录音与语音识别，不依赖 LLM 和具体 UI。
    /// 识别完成后通过 FinalTranscript 事件把最终文本交给上层。
    /// </summary>
    public sealed class WhisperVoiceInput : MonoBehaviour
    {
        [Header("Whisper")]
        [SerializeField] private WhisperManager whisper;
        [SerializeField] private MicrophoneRecord recorder;

        [Header("识别")]
        [Tooltip("Whisper 语言代码：en / zh / auto 等。zh 对中文识别明显更准。")]
        [SerializeField] private string language = "zh";
        [Tooltip("短于该时长的录音直接丢弃。")]
        [SerializeField] private float minRecordingSeconds = 0.3f;

        [Tooltip("指定麦克风设备名；留空用系统默认。" +
                 "填一个物理麦克风可以快速排除虚拟设备静音的问题。")]
        [SerializeField] private string micDevice;

        [Header("调试")]
        [Tooltip("打印按键、采集统计、设备能力等诊断。只在排查语音时打开。")]
        [SerializeField] private bool verboseLogging = false;

        public event Action<string> FinalTranscript;
        public event Action<string> StatusChanged;

        public bool IsReady { get; private set; }
        public bool IsBusy { get; private set; }
        public bool IsRecording =>
            recorder != null && recorder.IsRecording;

        private bool isStarting;

        private async void Start()
        {
            if (whisper == null || recorder == null)
            {
                Debug.LogError(
                    "WhisperVoiceInput: WhisperManager or MicrophoneRecord is not assigned.",
                    this
                );

                return;
            }

            ApplyMicDevice();
            ResetMicSession();

            if (verboseLogging)
            {
                Debug.Log(
                    "[Voice] microphones: " +
                    (Microphone.devices.Length == 0
                        ? "(none)"
                        : string.Join(", ", Microphone.devices)),
                    this
                );

                int minFreq = 0;
                int maxFreq = 0;

                Microphone.GetDeviceCaps(null, out minFreq, out maxFreq);

                Debug.Log(
                    "[Voice] default device caps: " + minFreq + "-" + maxFreq +
                    "Hz, recording at " +
                    (recorder != null ? recorder.frequency : 0) + "Hz",
                    this
                );
            }

            SetStatus("Loading Whisper model…");

            try
            {
                await whisper.InitModel();

                if (this == null)
                    return;

                IsReady = whisper.IsLoaded;
                SetStatus(
                    IsReady
                        ? "Voice ready. Press A to start or stop recording."
                        : "Failed to load the Whisper model. Check the Console."
                );
            }
            catch (Exception e)
            {
                SetStatus("Whisper initialization failed: " + e.Message);
            }
        }

        private void OnEnable()
        {
            if (recorder == null)
                return;

            recorder.OnRecordStop -= HandleRecordStop;
            recorder.OnRecordStop += HandleRecordStop;
        }

        private void OnDisable()
        {
            if (recorder != null)
                recorder.OnRecordStop -= HandleRecordStop;
        }

        /// <summary>
        /// 手柄按键调用的唯一入口：第一次开始，第二次结束。
        /// </summary>
        public void ToggleRecording()
        {
            if (verboseLogging)
            {
                Debug.Log(
                    "[Voice] toggle: ready=" + IsReady +
                    " busy=" + IsBusy +
                    " starting=" + isStarting +
                    " recording=" + IsRecording,
                    this
                );
            }

            if (IsBusy || isStarting)
                return;

            if (!IsReady)
            {
                SetStatus("Voice module is not ready yet.");
                return;
            }

            if (IsRecording)
            {
                recorder.StopRecord();
                SetStatus("Recording stopped. Transcribing…");
                return;
            }

            StartCoroutine(StartRecordingWithPermission());
        }

        private IEnumerator StartRecordingWithPermission()
        {
            isStarting = true;

#if UNITY_ANDROID && !UNITY_EDITOR
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(
                    UnityEngine.Android.Permission.Microphone))
            {
                bool finished = false;

                var callbacks = new UnityEngine.Android.PermissionCallbacks();
                callbacks.PermissionGranted += _ => finished = true;
                callbacks.PermissionDenied += _ => finished = true;
                callbacks.PermissionDeniedAndDontAskAgain += _ => finished = true;

                UnityEngine.Android.Permission.RequestUserPermission(
                    UnityEngine.Android.Permission.Microphone,
                    callbacks
                );

                yield return new WaitUntil(() => finished);

                if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(
                        UnityEngine.Android.Permission.Microphone))
                {
                    SetStatus("Microphone permission denied. Allow it in system settings.");
                    isStarting = false;
                    yield break;
                }
            }
#elif UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            if (!Application.HasUserAuthorization(
                    UserAuthorization.Microphone))
            {
                yield return Application.RequestUserAuthorization(
                    UserAuthorization.Microphone
                );
            }

            if (!Application.HasUserAuthorization(
                    UserAuthorization.Microphone))
            {
                SetStatus("Microphone permission denied. Allow Unity in macOS privacy settings.");
                isStarting = false;
                yield break;
            }
#endif

            if (Microphone.devices.Length == 0)
            {
                SetStatus("No microphone detected. Check the system audio input.");
                isStarting = false;
                yield break;
            }

            try
            {
                recorder.StartRecord();

                string device = string.IsNullOrEmpty(
                    recorder.RecordStartMicDevice)
                    ? "(system default)"
                    : recorder.RecordStartMicDevice;

                SetStatus(
                    "Recording on \"" + device +
                    "\". Press A again to stop.");

                StartCoroutine(VerifyMicCapture());
            }
            catch (Exception e)
            {
                SetStatus("Unable to start recording: " + e.Message);
            }

            isStarting = false;
        }

        private async void HandleRecordStop(AudioChunk chunk)
        {
            if (IsBusy)
                return;

            if (chunk.Data == null ||
                chunk.Data.Length <
                chunk.Frequency * chunk.Channels * minRecordingSeconds)
            {
                SetStatus("Recording too short. Finish your sentence before stopping.");
                return;
            }

            double energy = 0;

            foreach (float sample in chunk.Data)
                energy += sample * sample;

            double rms = Math.Sqrt(energy / chunk.Data.Length);

            // 每次停止录音都留一条统计，方便区分
            // 「采集到但没有电平静音」和「识别后没有文本」。
            if (verboseLogging)
            {
                Debug.Log(
                    "[Voice] capture end: samples=" + chunk.Data.Length +
                    " freq=" + chunk.Frequency +
                    " ch=" + chunk.Channels +
                    " len=" + chunk.Length.ToString("0.00") + "s" +
                    " rms=" + rms.ToString("0.000000"),
                    this
                );
            }

            if (rms < 0.0001)
            {
                string device = string.IsNullOrEmpty(
                    recorder.RecordStartMicDevice)
                    ? "(system default)"
                    : recorder.RecordStartMicDevice;

                int minFreq = 0;
                int maxFreq = 0;

                Microphone.GetDeviceCaps(
                    recorder.RecordStartMicDevice,
                    out minFreq,
                    out maxFreq);

                Debug.LogWarning(
                    "[Voice] silent capture: rms=" +
                    rms.ToString("0.000000") +
                    " requestedFreq=" + chunk.Frequency +
                    " channels=" + chunk.Channels +
                    " length=" + chunk.Length.ToString("0.00") + "s" +
                    " device=\"" + device + "\"" +
                    " deviceCaps=" + minFreq + "-" + maxFreq + "Hz",
                    this);

                // 这一轮已经采不到声音，先把设备会话关掉，
                // 下一次按 A 会重新打开，通常就能恢复。
                ResetMicSession();

                SetStatus(
                    "Almost no audio captured (rms=" +
                    rms.ToString("0.000000") + ", device=\"" + device +
                    "\"). Press A and try again; the mic was reset.");
                return;
            }

            IsBusy = true;
            SetStatus("Whisper is transcribing…");

            try
            {
                whisper.language = language;
                whisper.translateToEnglish = false;

                var result = await whisper.GetTextAsync(
                    chunk.Data,
                    chunk.Frequency,
                    chunk.Channels
                );

                if (this == null)
                    return;

                string text = result?.Result?.Trim();

                if (string.IsNullOrWhiteSpace(text))
                {
                    SetStatus("No speech recognized. Please try again.");
                    return;
                }

                SetStatus("Transcript: " + text);
                FinalTranscript?.Invoke(text);
            }
            catch (Exception e)
            {
                SetStatus("Recognition failed: " + e.Message);
            }
            finally
            {
                IsBusy = false;
            }
        }

        private void OnDestroy()
        {
            if (recorder != null)
            {
                recorder.OnRecordStop -= HandleRecordStop;

                if (recorder.IsRecording)
                    recorder.StopRecord();
            }

            // 退出 Play 时确保释放设备，避免下一轮 Play 只有静音。
            try
            {
                Microphone.End(null);
            }
            catch (Exception)
            {
                // 引擎关闭阶段忽略。
            }
        }

        /// <summary>
        /// 把 Inspector 里指定的设备名交给 MicrophoneRecord。
        /// 设备不存在时回退系统默认，不阻断流程。
        /// </summary>
        private void ApplyMicDevice()
        {
            if (recorder == null)
                return;

            if (!string.IsNullOrWhiteSpace(micDevice))
            {
                string wanted = micDevice.Trim();

                try
                {
                    recorder.SelectedMicDevice = wanted;

                    if (verboseLogging)
                    {
                        Debug.Log(
                            "[Voice] using mic device: \"" + wanted + "\"",
                            this
                        );
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning(
                        "[Voice] mic device \"" + wanted + "\" is not available (" +
                        e.Message + "); falling back to the system default.",
                        this
                    );
                }
            }

            ClampMicFrequency();
        }

        /// <summary>
        /// 设备不支持当前采样率时退回它支持的档位。
        /// 虚拟声卡（Oculus Virtual Audio Device 等）在 16kHz 下
        /// 常返回全静音，改用它原生的 44.1/48kHz 通常就正常了。
        /// </summary>
        private void ClampMicFrequency()
        {
            if (recorder == null)
                return;

            int minFreq = 0;
            int maxFreq = 0;

            Microphone.GetDeviceCaps(
                recorder.SelectedMicDevice,
                out minFreq,
                out maxFreq);

            // 0/0 表示设备支持任意采样率，不用调整。
            if (maxFreq <= 0)
                return;

            int wanted = recorder.frequency;

            if (wanted >= minFreq && wanted <= maxFreq)
                return;

            int target = Mathf.Clamp(wanted, minFreq, maxFreq);

            Debug.LogWarning(
                "[Voice] " + wanted + "Hz is outside the device range " +
                minFreq + "-" + maxFreq + "Hz; using " + target + "Hz.",
                this
            );

            recorder.frequency = target;
        }

        /// <summary>
        /// 释放可能残留的麦克风会话。
        /// Unity Editor 退出 Play 时 Microphone 不一定会自动 End，
        /// 残留会话会让下一次 Play 只拿到静音流。
        /// </summary>
        private void ResetMicSession()
        {
            try
            {
                Microphone.End(null);

                if (recorder != null &&
                    !string.IsNullOrEmpty(recorder.SelectedMicDevice))
                {
                    Microphone.End(recorder.SelectedMicDevice);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning(
                    "[Voice] mic session reset failed: " + e.Message,
                    this
                );
            }
        }

        /// <summary>
        /// 录音开始一秒后记录设备推进情况，只做诊断，不打断录音。
        /// position 一直是 0 通常意味着这一路输入没有数据。
        /// </summary>
        private IEnumerator VerifyMicCapture()
        {
            yield return new WaitForSecondsRealtime(1f);

            if (recorder == null || !recorder.IsRecording)
                yield break;

            int position = Microphone.GetPosition(
                recorder.RecordStartMicDevice);

            if (verboseLogging)
            {
                Debug.Log(
                    "[Voice] mic check after 1s: position=" + position +
                    " device=\"" +
                    (string.IsNullOrEmpty(recorder.RecordStartMicDevice)
                        ? "(system default)"
                        : recorder.RecordStartMicDevice) + "\"",
                    this
                );
            }
        }

        private void SetStatus(string status)
        {
            StatusChanged?.Invoke(status);
            Debug.Log("[Voice] " + status);
        }
    }
}
