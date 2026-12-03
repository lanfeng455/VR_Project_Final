# VR 海龟汤项目 —— 组员本地 Setup

## 1. Unity 版本

Unity Hub 中安装 **Unity 6000.3.12f1**（2023 LTS 升级版）。打开项目时 Unity 会自动提示所需版本。

## 2. API 密钥配置（必做，否则 NPC 语音不工作）

两个配置文件已被 `.gitignore` 排除，不会随仓库提交。从 `.example.json` 复制一份再填值即可。

### 2.1 LLM（DeepSeek — 海龟汤核心）

```
Assets/Resources/LLM/llm-config.example.json  →  llm-config.json
```

```json
{
  "apiKey": "你的 DEEPSEEK_API_KEY",
  "model": "deepseek-flash"
}
```

获取方式：https://platform.deepseek.com/ 注册 → API Keys → Create New Secret Key

### 2.2 TTS（火山引擎 — NPC 语音合成）

```
Assets/Resources/TTS/tts-config.example.json  →  tts-config.json
```

```json
{
  "provider": "volcengine",
  "endpoint": "https://openspeech.bytedance.com/api/v3/tts/unidirectional",
  "apiKey": "你的 VOLCENGINE_API_KEY",
  "resourceId": "seed-tts-2.0",
  "voice": "en_male_ronald_uranus_bigtts",
  ...
}
```

获取方式：https://console.volcengine.com/speech/service/22627 创建"语音合成（2.0）"应用 → 复制 API Key

## 3. 麦克风选择

场景对象 `VoiceChat` → `WhisperVoiceInput` 组件上有 **Mic Device** 字段。

- **留空**：用系统默认输入设备（推荐，最省心）
- **填具体设备名**：精确指定，比如 `"麦克风阵列 (Realtek(R) Audio)"`

⚠️ 如果指定的设备无信号（说话时 Windows 音量条不动），Whisper 会在识别前返回，Console 里会出现：

```
[Voice] silent capture: rms=0.000015 ...
[Voice] Almost no audio captured ...
```

此时不会触发转写、不会发送给 NPC、也不会有 THINKING。**解决方法**：清空 Mic Device 或换一个有信号的设备。

## 4. 语音测试快速入口

场景中的 `DevTools` 空物体上挂有 `DevTestMode`，Inspector 里可选三种模式：

| 模式 | 作用 |
|------|------|
| **Normal** | 正常游戏流程，走完整教程后才开放 LLM 问答 |
| **DiscussableObjects** | 跳过教程、推到最终状态、开灯开门，用于测试可讨论物体高亮/提示 |
| **StoryLLM** | 跳过教程落到 `apartment/stage_2`，自动打开调试面板。用它直接测 LLM 问答链路，不需要等教程 |

StoryLLM 模式下 Play 后会自动弹出一个 IMGUI 面板，键盘输入问题、Enter 发送、Tab 切换预设、F5 重置。

## 5. 输入系统

项目只用 **Input System Package**（`activeInputHandler: 1`），未启用 Legacy。手柄 A 键录/停录音。

如果需要测试 PC 端无 VR：把 Project Settings → Active Input Handling 改成 **Both**，否则 OnGUI 面板的文本框可能点不动。

## 6. 已知坑

- **教程期间 NPC 问答被关闭**：`TutorialDirector` 会把 `VoiceChatController.chatEnabled` 设为 false，教程走完才恢复。Normal 模式下前几步说话不会发给 LLM，是正常行为。想用 NPC 问答请用 StoryLLM 模式或等教程全部完成。
- **电视回答页会锁住 NPC 问答**：切到 Answer 页时会设 `chatEnabled = false`（避免同一句语音同时触发答题和问 NPC），切回 HOME/LOG 后自动恢复。
- **两块电视屏自动同步**：客厅 + 卧室的 TV 页面、LOG 数据、回答页批次共享静态状态，改一块另一块会跟着变。但世界位置是独立的，移动一块不会影响另一块。
- **9 个关键道具**：出现时自动描边（绿色发光壳），拿起取消，放下恢复。不需要手动操作。
- **Whisper 模型**：`Assets/StreamingAssets/Whisper/ggml-tiny.bin`，首次 Play 时加载，约 40MB。PC Editor 和 Quest 端都会用这个离线模型做转写。

## 7. 快速 Check 清单

Play 模式后依次确认：

1. Console 无红色异常
2. `[Voice] Voice ready. Press A to start or stop recording.` → Whisper 就绪
3. 按 A 说话几秒再按 A → `[Voice] Transcript: ...` → `[Chat] Story Host: ...` → 有气泡语音
4. 如果前 3 步 OK 但 NPC 没有回复 → 检查 `chatEnabled` 是否被教程或回答页锁住了
