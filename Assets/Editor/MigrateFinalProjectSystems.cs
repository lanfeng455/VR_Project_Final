using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Game.Interaction;
using Game.NPC;
using Game.Player;
using Game.TTS;
using Game.UI;
using Game.Voice;

namespace Game.EditorTools
{
    /// <summary>
    /// 把 FinalProject.unity 的整套业务系统迁移到当前打开的 NewScene：
    /// XR Camera Rig（含射线/手戳/抓取/摇杆移动）、LUNA TTS、
    /// VoiceChat（NPC+Whisper 全家）、GameManager、电视屏 UI 树、
    /// 白板书写面 + 笔 + 橡皮擦 + 磁铁、对话 UI prefab。
    ///
    /// 每次执行前先清空上一次迁移留下的 __MigratedSystems__ 节点，
    /// 保证 NewScene 里永远只有一套最新的迁移系统。
    /// </summary>
    public static class MigrateFinalProjectSystems
    {
        private const string SourceScene =
            "Assets/Scenes/FinalProject.unity";

        private const string DialoguePrefab =
            "Assets/Prefabs/UI/对话UI.prefab";

        private const string TempRootName = "__MigrationRoot__";
        private const string MigratedRootName = "__MigratedSystems__";

        // 对话UI prefab 实例在场景里的根节点名（旧版工具会把它摊在场景根）。
        private const string DialogueInstanceName = "对话UI";

        // 必须全部找到，缺一即中止（防止迁移不完整）。
        private static readonly string[] RequiredNames =
        {
            "[BuildingBlock] Camera Rig",
            "Grip Grab Interactor",
            "LUNA TTS",
            "VoiceChat",
            "GameManager",
            "电视屏UI",
            "Writing Surface",
            "笔",
            "橡皮擦",
            "磁铁"
        };

        private static readonly List<string> Report = new List<string>();

        [MenuItem("Tools/VR Project/LUNA/Migrate Systems To NewScene")]
        private static void Run()
        {
            Report.Clear();

            Scene target = SceneManager.GetActiveScene();

            if (!target.name.Contains("NewScene"))
            {
                EditorUtility.DisplayDialog(
                    "Migrate Systems",
                    "请先打开 NewScene 再执行迁移。" +
                    $"\n当前活动场景: {target.name}",
                    "OK");

                return;
            }

            if (target.isDirty)
            {
                bool saved = EditorSceneManager.SaveScene(target);

                if (!saved)
                {
                    EditorUtility.DisplayDialog(
                        "Migrate Systems",
                        "NewScene 有未保存修改且保存失败，已中止。",
                        "OK");

                    return;
                }

                Report.Add("NewScene 已先保存。");
            }

            // 确认：本次会先清空上一次迁移（含旧版工具留下的根级残留）。
            GameObject oldRoot = FindInRoot(target, MigratedRootName);
            List<GameObject> legacy = FindLegacyLeftovers(target, oldRoot);

            string confirmMsg;

            if (oldRoot == null && legacy.Count == 0)
            {
                confirmMsg = "将执行全新迁移。继续吗？";
            }
            else
            {
                confirmMsg = "将先清空上一次迁移，再重新迁移：\n";

                if (oldRoot != null)
                {
                    confirmMsg += "· " + MigratedRootName + "（整棵子树）\n";
                }

                if (legacy.Count > 0)
                {
                    var names = new List<string>();

                    foreach (GameObject go in legacy)
                        names.Add(go.name);

                    confirmMsg += "· 旧版残留的根级对象：" +
                                  string.Join("、", names) + "\n";
                }

                confirmMsg += "\n继续吗？";
            }

            if (!EditorUtility.DisplayDialog(
                    "Migrate Systems", confirmMsg, "迁移", "取消"))
            {
                return;
            }

            Scene source = EditorSceneManager.OpenScene(
                SourceScene, OpenSceneMode.Additive);

            try
            {
                Migrate(target, source);
            }
            catch (System.Exception e)
            {
                Debug.LogError("[MIGRATE] 失败: " + e);
                Report.Add("!! 异常: " + e.Message);
            }
            finally
            {
                EditorSceneManager.CloseScene(source, false);
                Debug.Log("[MIGRATE] 报告:\n" + string.Join("\n", Report));
                EditorUtility.DisplayDialog(
                    "Migrate Systems",
                    "完成。详情见 Console 的 [MIGRATE] 报告。",
                    "OK");
            }
        }

        private static void Migrate(Scene target, Scene source)
        {
            // 0. 清理上一次迁移的所有对象。
            CleanPreviousMigration(target);

            // 1. 收集源对象到临时父节点（在 source scene）。
            var root = new GameObject(TempRootName);
            SceneManager.MoveGameObjectToScene(root, source);

            foreach (string name in RequiredNames)
            {
                GameObject found = FindAnywhere(source, name);

                if (found == null)
                {
                    Report.Add("!! 缺少必需对象: " + name + "（已中止）");
                    Object.DestroyImmediate(root);
                    return;
                }

                found.transform.SetParent(root.transform, true);
                Report.Add("收集: " + name);
            }

            // 2. 整树一次拷贝到 target scene：交叉引用自动重映射。
            GameObject copy = Object.Instantiate(root);
            SceneManager.MoveGameObjectToScene(copy, target);

            // 3. 重命名为持久父节点，保持所有迁入对象在其下（不再拆包）。
            copy.name = MigratedRootName;

            // 4. 对话 UI prefab（DialogueBubble 实例来源）也收进同一父节点。
            var bubblePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                DialoguePrefab);

            if (bubblePrefab != null)
            {
                var bubble = (GameObject)PrefabUtility.InstantiatePrefab(
                    bubblePrefab);
                // MoveGameObjectToScene 要求对象无父节点：先移动、再挂父。
                SceneManager.MoveGameObjectToScene(bubble, target);
                bubble.transform.SetParent(copy.transform, false);
                Report.Add("迁入: 对话UI (prefab)");
            }
            else
            {
                Report.Add("!! 未找到 " + DialoguePrefab +
                           "，DialogueBubble.Show 将无效果。");
            }

            // 5. 对齐与善后（设置 world position/rotation，不受父级影响）。
            AlignToTelevision(target);
            AlignToWhiteboard(target);
            PlaceRigAndDisableDesktopExplorer(target);

            // 6. 校验。
            Verify(target);

            // 7. 保存。
            EditorSceneManager.MarkSceneDirty(target);
            EditorSceneManager.SaveScene(target);
            Report.Add("NewScene 已保存。");
        }

        /// <summary>
        /// 清理上一次迁移留下的所有对象，分两类：
        /// 1. 当前版本统一父节点 __MigratedSystems__（整树删除）；
        /// 2. 旧版工具把对象拆包到场景根，没有父节点可循，
        ///    按必需名单 + 对话UI 名字扫根级残留删除。
        /// 只扫场景根级，不会误删用户自建的嵌套同名子物体。
        /// </summary>
        private static void CleanPreviousMigration(Scene target)
        {
            GameObject oldRoot = FindInRoot(target, MigratedRootName);

            if (oldRoot != null)
            {
                int count =
                    oldRoot.GetComponentsInChildren<Transform>(true).Length;

                Object.DestroyImmediate(oldRoot);
                Report.Add(
                    $"已清理上一次迁移的 {count} 个对象（{MigratedRootName}）。");
            }

            List<GameObject> legacy = FindLegacyLeftovers(target, null);

            foreach (GameObject go in legacy)
            {
                Report.Add("已清理旧版残留根级对象: " + go.name);
                Object.DestroyImmediate(go);
            }

            if (oldRoot == null && legacy.Count == 0)
            {
                Report.Add("（无旧迁移需要清理）");
            }
        }

        /// <summary>
        /// 找出旧版迁移摊在场景根的残留对象：
        /// 名字命中必需名单或对话UI，且不是统一父节点本身。
        /// </summary>
        private static List<GameObject> FindLegacyLeftovers(
            Scene target,
            GameObject excludedRoot)
        {
            var result = new List<GameObject>();

            foreach (GameObject root in target.GetRootGameObjects())
            {
                if (root == excludedRoot ||
                    root.name == MigratedRootName)
                {
                    continue;
                }

                if (root.name == DialogueInstanceName ||
                    System.Array.IndexOf(RequiredNames, root.name) >= 0)
                {
                    result.Add(root);
                }
            }

            return result;
        }

        // ---------------- 对齐 ----------------

        private static void AlignToTelevision(Scene scene)
        {
            GameObject tvUi = FindAnywhere(scene, "电视屏UI");

            if (tvUi == null)
            {
                Report.Add("!! 电视屏UI 未迁入，跳过对齐。");
                return;
            }

            Renderer tv = FindLargestRenderer(scene, "TV");

            if (tv == null)
            {
                Report.Add(
                    "?? NewScene 没找到名字含 TV 的物体，" +
                    "电视屏UI 保持原坐标，请手动对齐。");
                return;
            }

            Bounds bounds = tv.bounds;
            Vector3 forward = tv.transform.forward;

            tvUi.transform.position =
                bounds.center - forward * 0.03f;
            tvUi.transform.rotation =
                Quaternion.LookRotation(forward, Vector3.up);

            Report.Add(
                "电视屏UI 已对齐到 " + tv.name +
                " @ " + bounds.center.ToString("F2"));
        }

        private static void AlignToWhiteboard(Scene scene)
        {
            GameObject board = FindAnywhere(scene, "Whiteboard surface");

            if (board == null)
            {
                Report.Add(
                    "?? NewScene 没找到 Whiteboard surface，" +
                    "书写面/笔/擦子/磁铁保持原坐标，请手动摆。");
                return;
            }

            GameObject surface = FindAnywhere(scene, "Writing Surface");
            GameObject pen = FindAnywhere(scene, "笔");
            GameObject eraser = FindAnywhere(scene, "橡皮擦");
            GameObject magnet = FindAnywhere(scene, "磁铁");

            Quaternion rotation = board.transform.rotation;
            Vector3 center = board.transform.position;
            Vector3 forward = rotation * Vector3.forward;
            Vector3 down = rotation * Vector3.down;
            Vector3 right = rotation * Vector3.right;

            if (surface != null)
            {
                surface.transform.position = center;
                surface.transform.rotation = rotation;
                Report.Add("Writing Surface 已对齐白板。");
            }

            if (magnet != null)
            {
                magnet.transform.position =
                    center + forward * 0.02f;
                magnet.transform.rotation = rotation;
                Report.Add("磁铁 已放到白板面。");
            }

            if (pen != null)
            {
                pen.transform.position =
                    center + down * 0.45f + right * 0.25f;
                Report.Add("笔 已放到白板下方右侧。");
            }

            if (eraser != null)
            {
                eraser.transform.position =
                    center + down * 0.45f - right * 0.25f;
                Report.Add("橡皮擦 已放到白板下方左侧。");
            }
        }

        private static void PlaceRigAndDisableDesktopExplorer(
            Scene scene)
        {
            GameObject explorer = FindAnywhere(scene, "Desktop explorer");

            if (explorer != null)
            {
                explorer.SetActive(false);
                Report.Add(
                    "Desktop explorer 已禁用（其键鼠移动会与 XR 摇杆" +
                    "移动冲突；需要桌面调试时再手动启用）。");
            }

            GameObject rig = FindAnywhere(scene, "[BuildingBlock] Camera Rig");

            if (rig == null)
            {
                Report.Add("!! Camera Rig 未迁入。");
                return;
            }

            Vector3 spawn = explorer != null
                ? explorer.transform.position
                : new Vector3(0f, 0f, 0f);

            rig.transform.position = spawn;
            Report.Add("Camera Rig 已放到出生点 " + spawn.ToString("F2"));
        }

        // ---------------- 校验 ----------------

        private static void Verify(Scene scene)
        {
            var tts = FindAnywhere(scene, "LUNA TTS");
            Report.Add(CheckName(tts != null, "LUNA TTS 物体"));
            Report.Add(CheckName(
                tts != null &&
                tts.GetComponent<LunaTTSController>() != null,
                "LunaTTSController"));
            Report.Add(CheckName(
                tts != null &&
                tts.GetComponent<TTSCacheWarmup>() != null,
                "TTSCacheWarmup"));

            var voice = FindAnywhere(scene, "VoiceChat");
            Report.Add(CheckName(voice != null, "VoiceChat 物体"));
            Report.Add(CheckName(
                voice != null &&
                voice.GetComponent<NPCChatController>() != null,
                "NPCChatController"));
            Report.Add(CheckName(
                voice != null &&
                voice.GetComponent<NPCChatSetup>() != null,
                "NPCChatSetup"));
            Report.Add(CheckName(
                voice != null &&
                voice.GetComponent<WhisperVoiceInput>() != null,
                "WhisperVoiceInput"));
            Report.Add(CheckName(
                voice != null &&
                voice.GetComponent<Whisper.WhisperManager>() != null,
                "WhisperManager"));

            Report.Add(CheckName(
                FindAnywhere(scene, "GameManager") != null,
                "GameManager"));

            GameObject tvUi = FindAnywhere(scene, "电视屏UI");
            Canvas canvas = tvUi != null
                ? tvUi.GetComponentInParent<Canvas>()
                : null;
            Report.Add(CheckName(
                canvas != null && canvas.renderMode == RenderMode.WorldSpace,
                "电视 Canvas = WorldSpace"));

            Report.Add(CheckName(
                FindAnywhere(scene, "Writing Surface") != null,
                "Writing Surface（白板书写）"));

            GameObject rig = FindAnywhere(scene, "[BuildingBlock] Camera Rig");
            Report.Add(CheckName(
                rig != null && rig.GetComponentInChildren<JoystickLocomotion>(true) != null,
                "JoystickLocomotion（摇杆移动）"));
            Report.Add(CheckName(
                rig != null &&
                rig.GetComponentInChildren<ControllerRayInteractor>(true) != null,
                "ControllerRayInteractor（射线点选）"));
            Report.Add(CheckName(
                FindAnywhere(scene, "Grip Grab Interactor") != null,
                "GripGrabInteractor（扳机抓取）"));

            VerifyGrabAnchors(scene);
            VerifyNoDuplicates(scene);
        }

        /// <summary>
        /// GripGrabInteractor 的手部锚点：序列化引用为空时，
        /// 运行时靠 Awake 里的 GameObject.Find 兜底，所以要求场景里
        /// 确实存在 LeftHandAnchor / RightHandAnchor。
        /// </summary>
        private static void VerifyGrabAnchors(Scene scene)
        {
            GameObject grip = FindAnywhere(scene, "Grip Grab Interactor");
            var comp = grip != null
                ? grip.GetComponent<GripGrabInteractor>()
                : null;

            if (comp == null)
            {
                Report.Add("[MISS] 手部锚点（GripGrabInteractor 缺失）");
                return;
            }

            var so = new SerializedObject(comp);
            Object left = so.FindProperty("leftHand").objectReferenceValue;
            Object right = so.FindProperty("rightHand").objectReferenceValue;

            bool leftOk = left != null ||
                          FindAnywhere(scene, "LeftHandAnchor") != null;
            bool rightOk = right != null ||
                           FindAnywhere(scene, "RightHandAnchor") != null;

            string detail =
                $"Left={(left != null ? "已赋值" : "空→Name兜底")}, " +
                $"Right={(right != null ? "已赋值" : "空→Name兜底")}";

            Report.Add(CheckName(leftOk && rightOk, "手部锚点 " + detail));
        }

        /// <summary>
        /// 每个必需对象在全场景应当恰好一份；
        /// 多份说明上一次迁移没清干净，会在运行时出现两套系统。
        /// </summary>
        private static void VerifyNoDuplicates(Scene scene)
        {
            foreach (string name in RequiredNames)
            {
                int count = 0;

                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (Transform t in root.GetComponentsInChildren<
                                 Transform>(true))
                    {
                        if (t.name == name)
                            count++;
                    }
                }

                if (count != 1)
                {
                    Report.Add(
                        $"[DUP] \"{name}\" 在场景里有 {count} 份（应为 1 份）");
                }
            }
        }

        private static string CheckName(bool ok, string label)
        {
            return (ok ? "[OK] " : "[MISS] ") + label;
        }

        // ---------------- 查找工具 ----------------

        private static GameObject FindInRoot(Scene scene, string name)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == name)
                    return root;
            }

            return null;
        }

        private static GameObject FindAnywhere(Scene scene, string name)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == name)
                    return root;

                foreach (Transform t in root.GetComponentsInChildren<
                             Transform>(true))
                {
                    if (t.name == name)
                        return t.gameObject;
                }
            }

            return null;
        }

        private static Renderer FindLargestRenderer(
            Scene scene,
            string nameContains)
        {
            Renderer best = null;
            float bestArea = 0f;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Renderer r in root.GetComponentsInChildren<
                             Renderer>(true))
                {
                    if (!r.name.ToUpperInvariant().Contains(
                            nameContains.ToUpperInvariant()))
                        continue;

                    if (r.GetComponentInParent<Canvas>() != null)
                        continue;

                    Bounds b = r.bounds;
                    float area = b.size.x * b.size.y;

                    if (area > bestArea)
                    {
                        bestArea = area;
                        best = r;
                    }
                }
            }

            return best;
        }
    }
}
