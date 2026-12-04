using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Yarn.Unity;

namespace SG {
    // Серафима: встраивает механики в тестовую локацию.
    // Запуск: Tools ▸ SoulsLike ▸ Seraphima ▸ Setup In Test Location
    // (после Build Player Prefab и Build Test Location — они пересоздают сцену и сбрасывают изменения).
    public static class SeraphimaSetupBuilder
    {
        const string ScenePath = "Assets/_Project/Scenes/TestLocation.unity";
        const string YarnProjectPath = "Assets/_Project/Gameplay/Seraphima/Dialogue/Seraphima.yarnproject";
        const string EnemyPrefabPath = "Assets/_Project/Gameplay/Enemies/Prefabs/Enemy.prefab";
        const string SystemsName = "Seraphima Systems";
        const int CharacterLayer = 9;

        static readonly Vector3[] TutorialEnemyPositions = { new Vector3(-7f, 0f, 8f), new Vector3(-9f, 0f, 5f) };

        [MenuItem("Tools/SoulsLike/Seraphima/Setup In Test Location")]
        public static void Setup()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            PlayerManager player = Object.FindFirstObjectByType<PlayerManager>();
            EnemyManager companion = Object.FindObjectsByType<EnemyManager>(FindObjectsInactive.Include)
                .FirstOrDefault(e => e.GetComponent<CompanionSpellCaster>() != null);

            if (player == null || companion == null)
            {
                Debug.LogError($"[Seraphima] В сцене нет игрока ({player != null}) или компаньона ({companion != null}). " +
                               "Сначала выполните Tools ▸ SoulsLike ▸ Build Player Prefab и Build Test Location.");
                return;
            }

            // Повторный запуск: убираем то, что добавили в прошлый раз
            GameObject oldSystems = GameObject.Find(SystemsName);
            if (oldSystems != null)
                Object.DestroyImmediate(oldSystems);

            companion.companion = player;
            companion.gameObject.name = "Seraphima";

            // ---------- Эйден ----------
            PlayerStyleTracker style = GetOrAdd<PlayerStyleTracker>(player.gameObject);
            SeraphimaCommander commander = GetOrAdd<SeraphimaCommander>(player.gameObject);

            // ---------- Серафима (компаньон проекта) ----------
            SeraphimaEnergy energy = GetOrAdd<SeraphimaEnergy>(companion.gameObject);
            SeraphimaRelationship relationship = GetOrAdd<SeraphimaRelationship>(companion.gameObject);
            SeraphimaBrain brain = GetOrAdd<SeraphimaBrain>(companion.gameObject);
            SeraphimaVoice voice = GetOrAdd<SeraphimaVoice>(companion.gameObject);

            // Заклинания забираем у боевой стойки компаньона: теперь колдует только мозг Серафимы
            CompanionStateCombatStance stance = companion.GetComponentInChildren<CompanionStateCombatStance>(true);
            ProjectileSpell attackSpell = stance != null && stance.attackSpell != null ? stance.attackSpell : FindAsset<ProjectileSpell>("Fire Ball");
            HealingSpell healSpell = stance != null && stance.healSpell != null ? stance.healSpell : FindAsset<HealingSpell>("Heal Player");
            if (stance != null)
            {
                stance.attackSpell = null;
                stance.healSpell = null;
                EditorUtility.SetDirty(stance);
            }

            // Состояние «иди в точку» рядом с остальными состояниями
            CompanionStateIdle idle = companion.GetComponentInChildren<CompanionStateIdle>(true);
            GameObject statesObject = idle != null ? idle.gameObject : companion.gameObject;
            SeraphimaMoveToPointState moveState = GetOrAdd<SeraphimaMoveToPointState>(statesObject);
            moveState.idleState = idle;
            EditorUtility.SetDirty(moveState);

            Set(brain, "style", style);
            Set(brain, "voice", voice);
            Set(brain, "relationship", relationship);
            Set(brain, "moveToPointState", moveState);
            Set(brain, "idleState", idle);
            Set(brain, "attackSpell", attackSpell);
            Set(brain, "healSpell", healSpell);
            SetInt(brain, "characterMask", 1 << CharacterLayer);

            Set(relationship, "voice", voice);
            Set(relationship, "aiden", player);

            Set(commander, "seraphima", brain);
            Set(commander, "relationship", relationship);
            Set(commander, "cam", Camera.main);

            // ---------- Общий объект ----------
            GameObject systems = new GameObject(SystemsName);

            SeraphimaDebugHUD hud = systems.AddComponent<SeraphimaDebugHUD>();
            Set(hud, "aiden", player.characterStatsManager);
            Set(hud, "energy", energy);
            Set(hud, "brain", brain);
            Set(hud, "style", style);
            Set(hud, "relationship", relationship);
            Set(hud, "commander", commander);

            // Враги обучения: появятся по команде <<start_combat_tutorial>>
            GameObject tutorialEnemies = new GameObject("Seraphima Tutorial Enemies");
            tutorialEnemies.transform.SetParent(systems.transform, false);
            GameObject enemyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyPrefabPath);
            if (enemyPrefab != null)
            {
                for (int i = 0; i < TutorialEnemyPositions.Length; i++)
                {
                    GameObject enemy = (GameObject)PrefabUtility.InstantiatePrefab(enemyPrefab, tutorialEnemies.transform);
                    enemy.name = $"Tutorial Enemy {i + 1}";
                    Vector3 position = TutorialEnemyPositions[i];
                    Vector3 toPlayer = player.transform.position - position;
                    toPlayer.y = 0f;
                    enemy.transform.SetPositionAndRotation(position, Quaternion.LookRotation(toPlayer.normalized));
                }
            }
            else
            {
                Debug.LogWarning("[Seraphima] Не найден " + EnemyPrefabPath + " — враги обучения не созданы.");
            }

            // ---------- Yarn Spinner ----------
            YarnProject yarnProject = AssetDatabase.LoadAssetAtPath<YarnProject>(YarnProjectPath);
            if (yarnProject == null)
            {
                Debug.LogError("[Seraphima] Не найден Yarn Project " + YarnProjectPath + ". Диалоги не подключены.");
            }
            else
            {
                // Сюжетный диалог: окно с портретом и вариантами ответа (ЛКМ / Пробел / Enter)
                DialogueRunner storyRunner = CreateRunner("Story Dialogue", systems.transform, yarnProject, false);

                // Боевые реплики: то же окно, само пролистывается, ответов не показывает
                DialogueRunner barkRunner = CreateRunner("Bark Dialogue", systems.transform, yarnProject, true);

                Set(voice, "barkRunner", barkRunner);

                SeraphimaStory storyLogic = systems.AddComponent<SeraphimaStory>();
                Set(storyLogic, "storyRunner", storyRunner);
                Set(storyLogic, "tutorialEnemies", tutorialEnemies);
            }

            BuildQuests(systems.transform, tutorialEnemies.transform);

            // Смерть и возрождение у точки доступа / в начале
            PlayerRespawn respawn = systems.AddComponent<PlayerRespawn>();
            respawn.font = AssetDatabase.LoadAssetAtPath<Font>(FontsRoot + "EBGaramond/EBGaramond-Bold.ttf");
            EditorUtility.SetDirty(respawn);

            tutorialEnemies.SetActive(false);

            EditorUtility.SetDirty(companion);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Seraphima] Готово: Серафима встроена в " + ScenePath);
        }

        // ---------- Задания и ивенты ----------

        // Цепочка: встреча → «Меч на круге» (взять меч) → ивент «Засада» (враги + реплика) → «Засада» (победить)
        static void BuildQuests(Transform systems, Transform tutorialEnemies)
        {
            GameObject questsGo = new GameObject("Quests");
            questsGo.transform.SetParent(systems, false);
            questsGo.AddComponent<QuestManager>();

            QuestHUD hud = questsGo.AddComponent<QuestHUD>();
            hud.titleFont = AssetDatabase.LoadAssetAtPath<Font>(FontsRoot + "EBGaramond/EBGaramond-Bold.ttf");
            hud.textFont = AssetDatabase.LoadAssetAtPath<Font>(FontsRoot + "EBGaramond/EBGaramond-SemiBold.ttf");
            EditorUtility.SetDirty(hud);

            // Меч на магическом круге (Sword.prefab, его ставит Build Test Location)
            WeaponPickUp sword = Object.FindObjectsByType<WeaponPickUp>(FindObjectsInactive.Exclude)
                .OrderBy(w => w.name.StartsWith("Sword") ? 0 : 1)
                .FirstOrDefault();
            if (sword == null)
                Debug.LogWarning("[Seraphima] В сцене нет подбираемого меча — у задания «Меч на круге» не будет метки.");

            Quest swordQuest = NewQuest(questsGo.transform, "sword_on_circle", "Меч на круге",
                "Серафима чувствует, что сюда кто-то идёт. На светящемся круге неподалёку лежит меч. С ним будет спокойнее.");
            swordQuest.objectives.Add(new QuestObjective
            {
                id = "take_sword",
                text = "Возьмите меч с магического круга",
                type = ObjectiveType.PickUpItem,
                target = sword != null ? sword.transform : null
            });

            Quest ambushQuest = NewQuest(questsGo.transform, "ambush", "Засада",
                "Едва Эйден взял меч, из-за стен вышли враги. Нужно отбиться вместе с Серафимой. Помните: ей не нравится, когда вы убиваете без нужды.");
            ambushQuest.objectives.Add(new QuestObjective
            {
                id = "defeat",
                text = "Победите нападающих",
                type = ObjectiveType.KillTargets,
                target = tutorialEnemies
            });

            GameObject eventGo = new GameObject("Event: Ambush After Sword");
            eventGo.transform.SetParent(questsGo.transform, false);
            WorldEvent ambush = eventGo.AddComponent<WorldEvent>();
            ambush.trigger = WorldEventTrigger.QuestCompleted;
            ambush.key = "sword_on_circle";
            ambush.delay = 1.2f;
            ambush.barkNode = "Seraphima_SwordTaken";
            ambush.startCombatTutorial = true;
            ambush.startQuest = "ambush";
            ambush.activate = new GameObject[0];
            ambush.deactivate = new GameObject[0];
            EditorUtility.SetDirty(ambush);
        }

        static Quest NewQuest(Transform parent, string id, string title, string description)
        {
            GameObject go = new GameObject("Quest: " + title);
            go.transform.SetParent(parent, false);
            Quest q = go.AddComponent<Quest>();
            q.id = id;
            q.title = title;
            q.description = description;
            q.mainQuest = true;
            EditorUtility.SetDirty(q);
            return q;
        }

        // ---------- Помощники ----------

        const string FontsRoot = "Assets/_ThirdParty/Fonts/";

        // DialogueRunner + окно Серафимы (SeraphimaDialoguePresenter) вместо стандартного префаба Yarn
        static DialogueRunner CreateRunner(string name, Transform parent, YarnProject project, bool autoAdvance)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);

            SeraphimaDialoguePresenter presenter = go.AddComponent<SeraphimaDialoguePresenter>();
            presenter.autoAdvance = autoAdvance;
            presenter.nameFont = AssetDatabase.LoadAssetAtPath<Font>(FontsRoot + "EBGaramond/EBGaramond-Bold.ttf");
            presenter.textFont = AssetDatabase.LoadAssetAtPath<Font>(FontsRoot + "EBGaramond/EBGaramond-SemiBold.ttf");
            presenter.sortingOrder = autoAdvance ? 55 : 60;
            EditorUtility.SetDirty(presenter);

            DialogueRunner runner = go.AddComponent<DialogueRunner>();
            SetRunner(runner, project);

            var so = new SerializedObject(runner);
            SerializedProperty presenters = so.FindProperty("dialoguePresenters");
            presenters.arraySize = 1;
            presenters.GetArrayElementAtIndex(0).objectReferenceValue = presenter;
            so.ApplyModifiedPropertiesWithoutUndo();
            return runner;
        }

        static T GetOrAdd<T>(GameObject go) where T : Component
        {
            T c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>();
        }

        static T FindAsset<T>(string name) where T : Object
        {
            foreach (string guid in AssetDatabase.FindAssets($"{name} t:{typeof(T).Name}"))
            {
                T asset = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));
                if (asset != null && asset.name == name)
                    return asset;
            }
            return null;
        }

        static void DestroyChild(GameObject root, string childName)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t != null && t.name == childName)
                    Object.DestroyImmediate(t.gameObject);
        }

        static void SetRunner(DialogueRunner runner, YarnProject project)
        {
            var so = new SerializedObject(runner);
            so.FindProperty("yarnProject").objectReferenceValue = project;
            SerializedProperty auto = so.FindProperty("autoStart");
            if (auto != null)
                auto.boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(field);
            if (prop == null)
            {
                Debug.LogError($"[Seraphima] Нет поля {field} у {target.GetType().Name}");
                return;
            }
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetInt(Object target, string field, int value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).intValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
