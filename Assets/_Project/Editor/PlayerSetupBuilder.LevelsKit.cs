using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace SG
{
    // Набор уровней для другой игры: Деревня и Пыточная без Эйдена, камеры, HUD, боя и Серафимы.
    //   Tools ▸ SoulsLike ▸ Build Levels Kit            — собирает Assets/LevelsKit/Scenes/LevelsKit_*.unity
    //   Tools ▸ SoulsLike ▸ Build Levels Kit + Export   — то же и пакет «Документы/Уровни - Деревня и Подземелье.unitypackage»
    // Сцены делаются из обычных Village/Dungeon: компоненты SG заменяются копиями из Assets/LevelsKit/Scripts
    // (те же поля), персонаж и всё, что к нему относится, удаляется, у жителей — простой контроллер «стоять».
    public static partial class PlayerSetupBuilder
    {
        const string KitFolder = "Assets/LevelsKit";
        const string KitVillagePath = KitFolder + "/Scenes/LevelsKit_Village.unity";
        const string KitDungeonPath = KitFolder + "/Scenes/LevelsKit_Dungeon.unity";
        const string KitNpcControllerPath = KitFolder + "/Animation/LevelsKit_NPC.controller";
        const string KitVillageScene = "LevelsKit_Village";
        const string KitDungeonScene = "LevelsKit_Dungeon";
        const string KitPackageName = "Уровни - Деревня и Подземелье.unitypackage";

        static readonly (Type from, Type to)[] KitReplacements =
        {
            (typeof(SeraphimaDialoguePresenter), typeof(LevelsKit.DialoguePresenter)),
            (typeof(VillageDialogue), typeof(LevelsKit.LevelsDialogue)),
            (typeof(VillageBarks), typeof(LevelsKit.LevelsBarks)),
            (typeof(VillagerInteractable), typeof(LevelsKit.Villager)),
            (typeof(FollowCameraXZ), typeof(LevelsKit.FollowCameraXZ)),
            (typeof(FlickerLight), typeof(LevelsKit.FlickerLight)),
            (typeof(KeepUpright), typeof(LevelsKit.KeepUpright)),
            (typeof(DungeonScene), typeof(LevelsKit.DungeonScene)),
            (typeof(LevelPortal), typeof(LevelsKit.LevelPortal)),
            (typeof(LevelSpawnPoint), typeof(LevelsKit.LevelSpawnPoint)),
        };

        [MenuItem("Tools/SoulsLike/Build Levels Kit")]
        public static void BuildLevelsKit()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            // Пыточная пересобирается, чтобы в набор попала актуальная модель Dungeon Master'а
            BuildDungeon();
            RuntimeAnimatorController npcController = KitNpcController();
            ConvertToKit(VillageScenePath, KitVillagePath, npcController);
            ConvertToKit(DungeonScenePath, KitDungeonPath, npcController);
            AppendSceneToBuildSettings(KitVillagePath);
            AppendSceneToBuildSettings(KitDungeonPath);
            AssetDatabase.SaveAssets();
            Debug.Log("[LevelsKit] Сцены набора собраны: " + KitVillagePath + ", " + KitDungeonPath);
        }

        [MenuItem("Tools/SoulsLike/Build Levels Kit + Export")]
        public static void BuildAndExportLevelsKit()
        {
            BuildLevelsKit();
            ExportLevelsKit(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), KitPackageName));
        }

        static void ConvertToKit(string sourcePath, string kitPath, RuntimeAnimatorController npcController)
        {
            Scene scene = EditorSceneManager.OpenScene(sourcePath, OpenSceneMode.Single);

            // Где стоял Эйден — там точка появления по умолчанию
            PlayerManager hero = Object.FindFirstObjectByType<PlayerManager>(FindObjectsInactive.Include);
            Vector3 startPosition = hero != null ? hero.transform.position : Vector3.zero;
            float startYaw = hero != null ? hero.transform.eulerAngles.y : 0f;

            // Эйден, его камера и интерфейс
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                bool playerSide = root.GetComponentInChildren<PlayerManager>(true) != null
                                  || root.GetComponentInChildren<CameraHandler>(true) != null
                                  || root.GetComponentInChildren<UIManager>(true) != null
                                  || root.name == "Player UI";
                if (playerSide)
                    Object.DestroyImmediate(root);
            }

            // SG → LevelsKit: копия полей, перенос ссылок, удаление старого
            var map = new Dictionary<Object, Object>();
            foreach (var (from, to) in KitReplacements)
                foreach (Object found in Object.FindObjectsByType(from, FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    Component old = (Component)found;
                    Component fresh = old.gameObject.AddComponent(to);
                    EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(old), fresh);
                    map[old] = fresh;
                }
            foreach (GameObject go in AllObjects(scene))
                foreach (Component c in go.GetComponents<Component>())
                {
                    if (c == null)
                        continue;
                    SerializedObject so = new SerializedObject(c);
                    SerializedProperty it = so.GetIterator();
                    bool changed = false;
                    while (it.Next(true))
                        if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue != null
                            && map.TryGetValue(it.objectReferenceValue, out Object replacement))
                        {
                            it.objectReferenceValue = replacement;
                            changed = true;
                        }
                    if (changed)
                        so.ApplyModifiedPropertiesWithoutUndo();
                }
            foreach (Object old in map.Keys)
                Object.DestroyImmediate(old);

            // Всё, что ещё осталось от игры (не должно быть) — убрать и сообщить
            foreach (GameObject go in AllObjects(scene))
                foreach (MonoBehaviour mb in go.GetComponents<MonoBehaviour>())
                    if (mb != null && mb.GetType().Namespace == "SG")
                    {
                        Debug.LogWarning($"[LevelsKit] Удалён лишний компонент {mb.GetType().Name} на {go.name}");
                        Object.DestroyImmediate(mb);
                    }

            foreach (LevelsKit.LevelPortal portal in Object.FindObjectsByType<LevelsKit.LevelPortal>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (portal.targetScene == "Village") portal.targetScene = KitVillageScene;
                if (portal.targetScene == "Dungeon") portal.targetScene = KitDungeonScene;
                EditorUtility.SetDirty(portal);
            }

            foreach (Animator animator in Object.FindObjectsByType<Animator>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                animator.runtimeAnimatorController = npcController;

            GameObject setup = new GameObject("Level Setup");
            LevelsKit.LevelsPlayerSpawner spawner = setup.AddComponent<LevelsKit.LevelsPlayerSpawner>();
            GameObject start = new GameObject("Default Spawn");
            start.transform.SetParent(setup.transform, false);
            start.transform.SetPositionAndRotation(startPosition, Quaternion.Euler(0f, startYaw, 0f));
            spawner.defaultSpawn = start.transform;

            EnsureFolder(Path.GetDirectoryName(kitPath));
            EditorSceneManager.SaveScene(scene, kitPath);
        }

        static IEnumerable<GameObject> AllObjects(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    yield return t.gameObject;
        }

        // Жителям нужен только idle: берётся первый клип состояния по умолчанию из Humanoid.controller
        static RuntimeAnimatorController KitNpcController()
        {
            AnimatorController source = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            Motion motion = source != null ? source.layers[0].stateMachine.defaultState?.motion : null;
            while (motion is BlendTree tree && tree.children.Length > 0)
                motion = tree.children[0].motion;
            AnimationClip idle = motion as AnimationClip;

            EnsureFolder(Path.GetDirectoryName(KitNpcControllerPath));
            AssetDatabase.DeleteAsset(KitNpcControllerPath);
            AnimatorController controller = idle != null
                ? AnimatorController.CreateAnimatorControllerAtPathWithClip(KitNpcControllerPath, idle)
                : AnimatorController.CreateAnimatorControllerAtPath(KitNpcControllerPath);
            if (idle == null)
                Debug.LogWarning("[LevelsKit] Не найден idle-клип — жители будут стоять в T-позе");
            return controller;
        }

        static void ExportLevelsKit(string outputPath)
        {
            string[] scenes = { KitVillagePath, KitDungeonPath };
            var paths = new SortedSet<string>(AssetDatabase.GetDependencies(scenes, true)
                .Where(p => p.StartsWith("Assets/") && !p.StartsWith("Assets/TextMesh Pro/")));
            // Весь набор и исходники диалогов (.yarn не попадают в зависимости .yarnproject)
            foreach (string folder in new[] { KitFolder, "Assets/_Project/Gameplay/Village/Dialogue", "Assets/_Project/Gameplay/Dungeon/Dialogue" })
                foreach (string guid in AssetDatabase.FindAssets("", new[] { folder }))
                {
                    string p = AssetDatabase.GUIDToAssetPath(guid);
                    if (!AssetDatabase.IsValidFolder(p))
                        paths.Add(p);
                }

            List<string> foreignScripts = paths.Where(p => p.EndsWith(".cs") && !p.StartsWith(KitFolder + "/")).ToList();
            foreach (string p in foreignScripts)
            {
                Debug.LogError("[LevelsKit] В набор тянется чужой скрипт, он исключён: " + p);
                paths.Remove(p);
            }

            AssetDatabase.ExportPackage(paths.ToArray(), outputPath, ExportPackageOptions.Default);
            Debug.Log($"[LevelsKit] Пакет: {outputPath}, файлов: {paths.Count}\n[LevelsKit] " + string.Join("\n[LevelsKit] ", paths));
        }
    }
}
