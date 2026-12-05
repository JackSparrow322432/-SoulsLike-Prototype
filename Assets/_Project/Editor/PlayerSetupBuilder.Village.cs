using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Yarn.Unity;

namespace SG
{
    // Отдельный уровень «Деревня»: тот же Эйден (Player.prefab, Camera Holder, HUD), жители с диалогами
    // и выбором ответа. Разговоры — Gameplay/Village/Dialogue/Village.yarn.
    //   Tools ▸ SoulsLike ▸ Build Village — пересоздаёт сцену Assets/_Project/Scenes/Village.unity
    // Северная деревня зимой: котловина среди заснеженных скал, за ними ельник и горы.
    // Карта (север — +Z): частокол с воротами и стражником на юге, площадь с колодцем, костром и лавкой
    // купца в центре, заснеженное поле фермера на востоке, бревенчатые дома, пруд и снежная крепость детей
    // на западе, Великий чертог с троном Королевы под навесом на севере, ристалище наставника на северо-востоке.
    public static partial class PlayerSetupBuilder
    {
        const string VillageScenePath = "Assets/_Project/Scenes/Village.unity";
        const string VillageYarnProjectPath = "Assets/_Project/Gameplay/Village/Dialogue/Village.yarnproject";
        const string VillageFontsRoot = "Assets/_ThirdParty/Fonts/EBGaramond/";
        const string VillageMeshesFolder = "Assets/_Project/Art/Meshes";
        const string VillageConeMeshPath = VillageMeshesFolder + "/Village_Cone.asset";
        // Реплики «на ходу» (и настройки голоса для генератора озвучки Tools/GenerateVoices.ps1)
        const string VillageBarksPath = "Assets/_Project/Gameplay/Village/Dialogue/VillageBarks.json";
        const string VillageBarkAudioFolder = "Assets/_Project/Gameplay/Village/Audio/Barks";

        [System.Serializable] class BarkVoice { public string name, pitch, rate; }
        [System.Serializable] class BarkNpc { public string key, name, talkedVariable; public BarkVoice voice; public string[] before, after; }
        [System.Serializable] class BarkFile { public BarkNpc[] npcs; }

        static readonly Dictionary<string, BarkFile> barkFiles = new Dictionary<string, BarkFile>();

        // Цвет имени — в окне диалога и в репликах сбоку
        static readonly Dictionary<string, Color> VillageAccents = new Dictionary<string, Color>
        {
            { "Эйден", new Color(0.78f, 0.16f, 0.16f) },
            { "Фермер Микула", new Color(0.62f, 0.5f, 0.3f) },
            { "Стражник Бран", new Color(0.55f, 0.6f, 0.68f) },
            { "Купец Савва", new Color(0.35f, 0.55f, 0.85f) },
            { "Мила", new Color(0.95f, 0.6f, 0.7f) },
            { "Тим", new Color(0.5f, 0.8f, 0.45f) },
            { "Королева", new Color(0.95f, 0.78f, 0.3f) },
            { "Сестра", new Color(0.82f, 0.86f, 0.95f) },
            { "Голос договора", new Color(0.45f, 0.2f, 0.65f) },
            { "Наставник Ольгерд", new Color(0.7f, 0.7f, 0.7f) },
        };

        static readonly Vector3 VillagePlayerStart = new Vector3(0f, 0f, -28f);

        static System.Random villageRng;
        static Mesh villageCone;

        class VillageMaterials
        {
            public Material snow, snowGround, path, logs, wood, darkWood, roofWood, stone, rock, pine, trunk, field, hay,
                gold, carpet, cloth, fur, iron, ice, window, lamp, carrot;
        }

        [MenuItem("Tools/SoulsLike/Build Village")]
        static void BuildVillage()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            SetupLayers();

            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (playerPrefab == null)
                playerPrefab = BuildPlayerPrefab();
            GameObject cameraPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CameraPrefabPath);
            YarnProject yarnProject = AssetDatabase.LoadAssetAtPath<YarnProject>(VillageYarnProjectPath);
            if (cameraPrefab == null || yarnProject == null)
            {
                Debug.LogError($"[Village] Не найден {(cameraPrefab == null ? CameraPrefabPath : VillageYarnProjectPath)}");
                return;
            }

            // Одинаковое «случайное» расположение при каждой сборке
            villageRng = new System.Random(5026);
            barkFiles.Clear();
            AssetDatabase.Refresh();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            GameObject defaultCamera = GameObject.Find("Main Camera");
            if (defaultCamera != null)
                Object.DestroyImmediate(defaultCamera);
            SetupVillageLighting();

            VillageMaterials m = CreateVillageMaterials();
            GameObject environment = new GameObject("Environment");
            Transform env = environment.transform;

            BuildGroundAndRoads(env, m);
            BuildBoundary(env, m);
            BuildGate(env, m);
            BuildSquare(env, m);
            BuildHouses(env, m);
            BuildFarm(env, m);
            BuildGreatHall(env, m);
            BuildTrainingGround(env, m);
            BuildForest(env, m);
            BuildLanterns(env, m);
            BuildDungeonEntrance(env, m);

            GameObject player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            player.transform.SetPositionAndRotation(VillagePlayerStart, Quaternion.identity);
            PrefabUtility.InstantiatePrefab(cameraPrefab);

            GameObject systems = new GameObject("Village Systems");
            BuildSnowfall(systems.transform);
            // Проект Yarn загружается заново: после NewScene и импорта старая ссылка может оказаться пустой
            AssetDatabase.ImportAsset(VillageYarnProjectPath, ImportAssetOptions.ForceSynchronousImport);
            yarnProject = AssetDatabase.LoadAssetAtPath<YarnProject>(VillageYarnProjectPath);
            if (yarnProject == null || yarnProject.Program == null)
                Debug.LogError("[Village] Village.yarnproject не скомпилирован — проверьте ошибки в Village.yarn (инспектор проекта)");
            BuildVillageDialogue(systems.transform, yarnProject);
            BuildVillagers(m);

            HUDBuilder.Build();

            EnsureFolder(Path.GetDirectoryName(VillageScenePath));
            EditorSceneManager.SaveScene(scene, VillageScenePath);
            AppendSceneToBuildSettings(VillageScenePath);
            Debug.Log("[Village] Сцена Village собрана: " + VillageScenePath);
        }

        // ---------- Свет, небо, туман ----------

        static void SetupVillageLighting()
        {
            // Низкое холодное солнце, длинные тени
            Light sun = Object.FindFirstObjectByType<Light>();
            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(24f, -40f, 0f);
                sun.color = new Color(0.86f, 0.91f, 1f);
                sun.intensity = 1.1f;
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = 0.75f;
                RenderSettings.sun = sun;
            }

            string skyPath = MaterialsFolder + "/M_Winter_Sky.mat";
            Material sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
            if (sky == null)
            {
                Shader skyShader = Shader.Find("Skybox/Procedural");
                if (skyShader != null)
                {
                    EnsureFolder(MaterialsFolder);
                    sky = new Material(skyShader);
                    AssetDatabase.CreateAsset(sky, skyPath);
                }
            }
            if (sky != null)
            {
                sky.SetColor("_SkyTint", new Color(0.55f, 0.62f, 0.72f));
                sky.SetColor("_GroundColor", new Color(0.78f, 0.8f, 0.84f));
                sky.SetFloat("_AtmosphereThickness", 0.65f);
                sky.SetFloat("_Exposure", 1.05f);
                sky.SetFloat("_SunSize", 0.025f);
                EditorUtility.SetDirty(sky);
                RenderSettings.skybox = sky;
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.68f, 0.78f);
            RenderSettings.ambientEquatorColor = new Color(0.55f, 0.6f, 0.68f);
            RenderSettings.ambientGroundColor = new Color(0.42f, 0.44f, 0.5f);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.74f, 0.79f, 0.86f);
            RenderSettings.fogDensity = 0.011f;
        }

        static VillageMaterials CreateVillageMaterials()
        {
            return new VillageMaterials
            {
                snow = WinterMat("M_Winter_Snow", new Color(0.93f, 0.95f, 0.99f), 0.35f),
                snowGround = WinterMat("M_Winter_SnowGround", new Color(0.86f, 0.89f, 0.94f), 0.2f),
                path = WinterMat("M_Winter_Path", new Color(0.5f, 0.48f, 0.47f), 0.15f),
                logs = WinterMat("M_Winter_Logs", new Color(0.42f, 0.31f, 0.22f), 0.1f),
                wood = WinterMat("M_Winter_Wood", new Color(0.5f, 0.38f, 0.26f), 0.1f),
                darkWood = WinterMat("M_Winter_DarkWood", new Color(0.22f, 0.16f, 0.12f), 0.1f),
                roofWood = WinterMat("M_Winter_RoofWood", new Color(0.3f, 0.24f, 0.2f), 0.1f),
                stone = WinterMat("M_Winter_Stone", new Color(0.52f, 0.53f, 0.55f), 0.15f),
                rock = WinterMat("M_Winter_Rock", new Color(0.36f, 0.38f, 0.42f), 0.1f),
                pine = WinterMat("M_Winter_Pine", new Color(0.13f, 0.24f, 0.18f), 0.05f),
                trunk = WinterMat("M_Winter_Trunk", new Color(0.3f, 0.22f, 0.16f), 0.05f),
                field = WinterMat("M_Winter_Field", new Color(0.28f, 0.22f, 0.17f), 0.1f),
                hay = WinterMat("M_Winter_Hay", new Color(0.78f, 0.66f, 0.38f), 0.05f),
                gold = WinterMat("M_Winter_Gold", new Color(0.9f, 0.72f, 0.3f), 0.7f),
                carpet = WinterMat("M_Winter_Banner", new Color(0.5f, 0.07f, 0.09f), 0.1f),
                cloth = WinterMat("M_Winter_Cloth", new Color(0.2f, 0.3f, 0.5f), 0.1f),
                fur = WinterMat("M_Winter_Fur", new Color(0.45f, 0.38f, 0.32f), 0f),
                iron = WinterMat("M_Winter_Iron", new Color(0.2f, 0.2f, 0.22f), 0.5f),
                ice = WinterMat("M_Winter_Ice", new Color(0.7f, 0.82f, 0.92f), 0.9f),
                window = WinterMat("M_Winter_Window", new Color(0.9f, 0.55f, 0.25f), 0.3f, new Color(1f, 0.6f, 0.26f) * 1.6f),
                lamp = WinterMat("M_Winter_Lamp", new Color(1f, 0.75f, 0.4f), 0.3f, new Color(1f, 0.7f, 0.35f) * 2.5f),
                carrot = WinterMat("M_Winter_Carrot", new Color(0.95f, 0.45f, 0.1f), 0.2f),
            };
        }

        // ---------- Земля и дороги ----------

        static void BuildGroundAndRoads(Transform env, VillageMaterials m)
        {
            CreateBlock(env, "Ground (Snow)", new Vector3(0, -0.5f, 0), new Vector3(320, 1, 320), Quaternion.identity, m.snowGround);

            // Утоптанные тропы
            Transform roads = Group(env, "Trodden Paths");
            CreateBlock(roads, "Path Gate-Hall", new Vector3(0, 0.005f, -8f), new Vector3(3.6f, 0.01f, 60f), Quaternion.identity, m.path);
            CreateBlock(roads, "Path West-East", new Vector3(0, 0.006f, 0), new Vector3(58f, 0.01f, 3.4f), Quaternion.identity, m.path);
            CreateBlock(roads, "Path To Training", new Vector3(10f, 0.007f, 14f), new Vector3(2.6f, 0.01f, 24f), Quaternion.Euler(0, 45, 0), m.path);

            // Сугробы
            Transform drifts = Group(env, "Snow Drifts");
            int placed = 0;
            for (int i = 0; i < 200 && placed < 30; i++)
            {
                Vector3 p = new Vector3(Rnd(-36f, 36f), 0f, Rnd(-34f, 34f));
                if (!IsOpenGround(p))
                    continue;
                placed++;
                Deco(drifts, PrimitiveType.Sphere, "Drift " + placed, p,
                    new Vector3(Rnd(2f, 5f), Rnd(0.4f, 0.9f), Rnd(1.5f, 3.5f)), Quaternion.Euler(0, Rnd(0f, 180f), 0), m.snow);
            }

            // Замёрзший пруд
            Transform pond = Group(env, "Frozen Pond");
            Deco(pond, PrimitiveType.Cylinder, "Snow Rim", new Vector3(-28f, 0.012f, 6f), new Vector3(10f, 0.012f, 7f), Quaternion.identity, m.snow);
            Deco(pond, PrimitiveType.Cylinder, "Ice", new Vector3(-28f, 0.03f, 6f), new Vector3(9f, 0.02f, 6f), Quaternion.identity, m.ice);
        }

        // Место свободно: не дорога, не дом, не площадь
        static bool IsOpenGround(Vector3 p)
        {
            if (Mathf.Abs(p.x) < 5f || Mathf.Abs(p.z) < 4f) return false;            // дороги
            if (Mathf.Abs(p.x) < 10f && Mathf.Abs(p.z) < 10f) return false;          // площадь
            if (Mathf.Abs(p.x) < 18f && p.z > 17f) return false;                      // чертог
            if (Mathf.Abs(p.x) < 9f && p.z < -28f) return false;                      // ворота
            if (InRect(p, 13f, 31f, 14f, 30f)) return false;                          // ристалище
            if (InRect(p, 17f, 35f, -19f, -2f)) return false;                         // поле
            if (InRect(p, 20f, 38f, -2f, 16f)) return false;                          // хутор
            if (InRect(p, -23f, -11f, -26f, 16f)) return false;                       // дома на западе
            if (InRect(p, -30f, -18f, -28f, -16f)) return false;                      // дом у скал
            if (InRect(p, -34f, -21f, 0f, 12f)) return false;                         // пруд
            if (InRect(p, 6f, 16f, -26f, -14f)) return false;                         // дом на востоке
            if (InRect(p, -15f, -8f, -17f, -10f)) return false;                       // детская крепость
            if (InRect(p, -37f, -22f, 15f, 27f)) return false;                       // спуск в подземелье
            if (InRect(p, -27f, -9f, 18.5f, 22.5f)) return false;                     // тропа к спуску
            if (p.magnitude > 39f) return false;                                      // скалы
            return true;
        }

        static bool InRect(Vector3 p, float x0, float x1, float z0, float z1) => p.x > x0 && p.x < x1 && p.z > z0 && p.z < z1;

        // ---------- Скалы, холмы, горы ----------

        static void BuildBoundary(Transform env, VillageMaterials m)
        {
            // Кольцо скал — естественная граница деревни; на юге проём под частокол с воротами,
            // на севере чертог стоит вплотную к утёсу
            Transform cliffs = Group(env, "Cliffs");
            const float radius = 44f;
            for (int a = 0; a < 360; a += 12)
            {
                if (a >= 168 && a <= 192) continue;
                if (a <= 12 || a >= 348) continue;
                float rad = a * Mathf.Deg2Rad;
                Vector3 p = new Vector3(Mathf.Sin(rad) * radius, 0f, Mathf.Cos(rad) * radius);
                Vector3 size = new Vector3(Rnd(11f, 15f), Rnd(6f, 11f), Rnd(7f, 10f));
                Quaternion rot = Quaternion.Euler(Rnd(-6f, 6f), a + Rnd(-12f, 12f), Rnd(-6f, 6f));
                GameObject rock = CreateBlock(cliffs, "Cliff " + a, p + Vector3.up * (size.y / 2f - 1f), size, rot, m.rock);
                SnowTop(rock, size.y, m);
            }
            GameObject backCliff = CreateBlock(cliffs, "Cliff Behind Hall", new Vector3(0f, 8f, 50f), new Vector3(42f, 18f, 9f), Quaternion.Euler(-4f, 0f, 0f), m.rock);
            SnowTop(backCliff, 18f, m);

            // Валуны внутри деревни
            Vector3[] boulders =
            {
                new Vector3(-30, 0, -12), new Vector3(-29, 0, 17), new Vector3(24, 0, -28), new Vector3(31, 0, -21),
                new Vector3(-7, 0, -31), new Vector3(21, 0, 33), new Vector3(-21, 0, 29), new Vector3(36, 0, 15),
            };
            for (int i = 0; i < boulders.Length; i++)
            {
                Vector3 size = new Vector3(Rnd(1.6f, 3f), Rnd(1f, 2f), Rnd(1.4f, 2.6f));
                GameObject rock = CreateBlock(cliffs, "Boulder " + (i + 1), boulders[i] + Vector3.up * (size.y / 2f - 0.3f), size,
                    Quaternion.Euler(Rnd(-10f, 10f), Rnd(0f, 90f), Rnd(-10f, 10f)), m.rock);
                SnowTop(rock, size.y, m);
            }

            // Заснеженные холмы за скалами
            Transform hills = Group(env, "Hills");
            for (int a = 6; a < 360; a += 20)
            {
                float rad = a * Mathf.Deg2Rad, r = Rnd(54f, 64f);
                float d = Rnd(22f, 34f), h = Rnd(12f, 22f);
                Cone(hills, "Hill " + a, new Vector3(Mathf.Sin(rad) * r, -1f, Mathf.Cos(rad) * r), new Vector3(d, h, d),
                    Quaternion.Euler(0, Rnd(0f, 36f), 0), m.snowGround);
            }

            // Горы со снежными шапками на горизонте
            Transform mountains = Group(env, "Mountains");
            for (int a = 0; a < 360; a += 24)
            {
                float rad = (a + Rnd(-8f, 8f)) * Mathf.Deg2Rad, r = Rnd(95f, 130f);
                Vector3 p = new Vector3(Mathf.Sin(rad) * r, -2f, Mathf.Cos(rad) * r);
                Mountain(mountains, "Mountain " + a, p, Rnd(50f, 80f), Rnd(38f, 70f), m);
                Vector3 side = new Vector3(Rnd(-18f, 18f), 0f, Rnd(-18f, 18f));
                Mountain(mountains, "Mountain " + a + " Spur", p + side, Rnd(35f, 50f), Rnd(25f, 40f), m);
            }
        }

        static void SnowTop(GameObject rock, float height, VillageMaterials m)
        {
            GameObject snow = GameObject.CreatePrimitive(PrimitiveType.Cube);
            snow.name = "Snow";
            snow.layer = EnvironmentLayer;
            snow.isStatic = true;
            snow.transform.SetParent(rock.transform, false);
            snow.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            snow.transform.localScale = new Vector3(0.96f, 0.5f / height, 0.94f);
            snow.GetComponent<MeshRenderer>().sharedMaterial = m.snow;
        }

        static void Mountain(Transform parent, string name, Vector3 basePosition, float diameter, float height, VillageMaterials m)
        {
            Quaternion yaw = Quaternion.Euler(0, Rnd(0f, 36f), 0);
            Cone(parent, name, basePosition, new Vector3(diameter, height, diameter), yaw, m.rock);
            const float cap = 0.42f;
            Cone(parent, name + " Snow", basePosition + Vector3.up * height * (1f - cap),
                new Vector3(diameter * cap * 1.02f, height * cap, diameter * cap * 1.02f), yaw, m.snow);
        }

        // ---------- Частокол и ворота ----------

        static void BuildGate(Transform env, VillageMaterials m)
        {
            Transform gate = Group(env, "Palisade Gate");
            const float z = -38f;
            Palisade(gate, -15.5f, -2.6f, z, m);
            Palisade(gate, 2.6f, 15.5f, z, m);
            WatchTower(gate, "Watch Tower West", new Vector3(-3.7f, 0f, z), m);
            WatchTower(gate, "Watch Tower East", new Vector3(3.7f, 0f, z), m);

            // Ворота закрыты по приказу Королевы
            CreateBlock(gate, "Gate Door West", new Vector3(-1.3f, 1.9f, z), new Vector3(2.6f, 3.8f, 0.3f), Quaternion.identity, m.wood);
            CreateBlock(gate, "Gate Door East", new Vector3(1.3f, 1.9f, z), new Vector3(2.6f, 3.8f, 0.3f), Quaternion.identity, m.wood);
            for (int i = 0; i < 2; i++)
                DecoBlock(gate, "Iron Band " + (i + 1), new Vector3(0f, 0.9f + i * 2f, z + 0.17f), new Vector3(5.2f, 0.16f, 0.05f), Quaternion.identity, m.iron);
            CreateBlock(gate, "Gate Bar", new Vector3(0f, 2f, z + 0.32f), new Vector3(5.8f, 0.3f, 0.3f), Quaternion.identity, m.darkWood);
            GameObject lintel = CreateBlock(gate, "Gate Lintel", new Vector3(0f, 4.7f, z), new Vector3(9.6f, 0.5f, 0.6f), Quaternion.identity, m.darkWood);
            SnowTop(lintel, 0.5f, m);

            // Бочка с огнём у поста стражника
            Prim(gate, PrimitiveType.Cylinder, "Fire Barrel", new Vector3(6.5f, 0.45f, -34f), new Vector3(0.7f, 0.45f, 0.7f), Quaternion.identity, m.iron);
            Fire(gate, "Fire Barrel Flame", new Vector3(6.5f, 0.95f, -34f), 0.8f, true);
        }

        static void Palisade(Transform parent, float x0, float x1, float z, VillageMaterials m)
        {
            Transform wall = Group(parent, $"Palisade {x0:0}..{x1:0}");
            int n = Mathf.CeilToInt((x1 - x0) / 0.42f);
            float step = (x1 - x0) / n;
            for (int i = 0; i < n; i++)
            {
                float x = x0 + (i + 0.5f) * step;
                float h = Rnd(4f, 4.6f);
                Deco(wall, PrimitiveType.Cylinder, "Log", new Vector3(x, h / 2f, z + Rnd(-0.05f, 0.05f)), new Vector3(0.44f, h / 2f, 0.44f), Quaternion.identity, m.logs);
                Cone(wall, "Log Tip", new Vector3(x, h, z), new Vector3(0.44f, 0.5f, 0.44f), Quaternion.identity, m.logs);
                Cone(wall, "Log Snow", new Vector3(x, h + 0.22f, z), new Vector3(0.25f, 0.28f, 0.25f), Quaternion.identity, m.snow);
            }
            DecoBlock(wall, "Inner Beam", new Vector3((x0 + x1) / 2f, 2.8f, z + 0.3f), new Vector3(x1 - x0, 0.25f, 0.2f), Quaternion.identity, m.darkWood);

            // Один коллайдер на весь участок
            GameObject blocker = new GameObject("Palisade Collider");
            blocker.layer = EnvironmentLayer;
            blocker.isStatic = true;
            blocker.transform.SetParent(wall, false);
            blocker.transform.localPosition = new Vector3((x0 + x1) / 2f, 2.2f, z);
            blocker.AddComponent<BoxCollider>().size = new Vector3(x1 - x0, 4.4f, 0.6f);
        }

        static void WatchTower(Transform parent, string name, Vector3 position, VillageMaterials m)
        {
            Transform tower = Group(parent, name);
            tower.localPosition = position;
            CreateBlock(tower, "Stone Base", new Vector3(0, 1f, 0), new Vector3(2.2f, 2f, 2.2f), Quaternion.identity, m.stone);
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    CreateBlock(tower, "Post", new Vector3(sx * 0.9f, 3.6f, sz * 0.9f), new Vector3(0.28f, 3.2f, 0.28f), Quaternion.identity, m.darkWood);
            GameObject platform = CreateBlock(tower, "Platform", new Vector3(0, 4.6f, 0), new Vector3(2.5f, 0.22f, 2.5f), Quaternion.identity, m.wood);
            for (int s = -1; s <= 1; s += 2)
            {
                DecoBlock(tower, "Rail", new Vector3(0, 5.3f, s * 1.15f), new Vector3(2.4f, 0.12f, 0.1f), Quaternion.identity, m.wood);
                DecoBlock(tower, "Rail", new Vector3(s * 1.15f, 5.3f, 0), new Vector3(0.1f, 0.12f, 2.4f), Quaternion.identity, m.wood);
            }
            GableRoof(tower, "Roof", new Vector3(0, 7.1f, 0), 3f, 1.7f, 40f, m, true);
        }

        // ---------- Площадь ----------

        static void BuildSquare(Transform env, VillageMaterials m)
        {
            Transform square = Group(env, "Market Square");
            CreateBlock(square, "Flagstones", new Vector3(0, 0.008f, 0), new Vector3(14, 0.01f, 14), Quaternion.identity, m.stone);

            // Колодец под крышей
            Transform well = Group(square, "Well");
            well.localPosition = new Vector3(4f, 0f, 4f);
            Prim(well, PrimitiveType.Cylinder, "Well Ring", new Vector3(0, 0.5f, 0), new Vector3(2.2f, 0.5f, 2.2f), Quaternion.identity, m.stone);
            Deco(well, PrimitiveType.Cylinder, "Well Ice", new Vector3(0, 1.01f, 0), new Vector3(1.75f, 0.01f, 1.75f), Quaternion.identity, m.ice);
            CreateBlock(well, "Post West", new Vector3(-1.05f, 1.85f, 0), new Vector3(0.22f, 1.7f, 0.22f), Quaternion.identity, m.darkWood);
            CreateBlock(well, "Post East", new Vector3(1.05f, 1.85f, 0), new Vector3(0.22f, 1.7f, 0.22f), Quaternion.identity, m.darkWood);
            DecoBlock(well, "Crossbar", new Vector3(0, 2.5f, 0), new Vector3(2.3f, 0.14f, 0.14f), Quaternion.identity, m.darkWood);
            DecoBlock(well, "Rope", new Vector3(0, 2.15f, 0), new Vector3(0.03f, 0.6f, 0.03f), Quaternion.identity, m.hay);
            Deco(well, PrimitiveType.Cylinder, "Bucket", new Vector3(0, 1.75f, 0), new Vector3(0.3f, 0.15f, 0.3f), Quaternion.identity, m.iron);
            GableRoof(well, "Well Roof", new Vector3(0, 3.35f, 0), 2.8f, 1.5f, 38f, m, true);

            // Костёр с брёвнами-скамьями
            Transform bonfire = Group(square, "Bonfire");
            bonfire.localPosition = new Vector3(-4f, 0f, 4f);
            for (int i = 0; i < 9; i++)
            {
                float a = i * Mathf.PI * 2f / 9f;
                Deco(bonfire, PrimitiveType.Sphere, "Ring Stone", new Vector3(Mathf.Cos(a) * 0.9f, 0.1f, Mathf.Sin(a) * 0.9f),
                    new Vector3(0.45f, 0.32f, 0.45f), Quaternion.Euler(0, Rnd(0f, 90f), 0), m.rock);
            }
            for (int i = 0; i < 5; i++)
            {
                float a = i * Mathf.PI * 2f / 5f;
                Vector3 bottom = new Vector3(Mathf.Cos(a) * 0.5f, 0f, Mathf.Sin(a) * 0.5f);
                Vector3 dir = new Vector3(0f, 0.9f, 0f) - bottom;
                Deco(bonfire, PrimitiveType.Cylinder, "Firewood", bottom + dir / 2f, new Vector3(0.14f, dir.magnitude / 2f, 0.14f),
                    Quaternion.FromToRotation(Vector3.up, dir), m.darkWood);
            }
            Fire(bonfire, "Flame", new Vector3(0, 0.25f, 0), 1.2f, true);
            GameObject fireBlock = new GameObject("Bonfire Collider");
            fireBlock.layer = EnvironmentLayer;
            fireBlock.isStatic = true;
            fireBlock.transform.SetParent(bonfire, false);
            fireBlock.transform.localPosition = new Vector3(0, 0.5f, 0);
            fireBlock.AddComponent<BoxCollider>().size = new Vector3(2f, 1f, 2f);
            Prim(bonfire, PrimitiveType.Cylinder, "Bench Log South", new Vector3(0f, 0.25f, -2.3f), new Vector3(0.5f, 0.9f, 0.5f), Quaternion.Euler(0, 0, 90), m.logs);
            Prim(bonfire, PrimitiveType.Cylinder, "Bench Log West", new Vector3(-2.3f, 0.25f, 0f), new Vector3(0.5f, 0.9f, 0.5f), Quaternion.Euler(90, 0, 0), m.logs);

            // Лавка купца: прилавок с мехами, навес под снегом, бочки и ящики
            Transform stall = Group(square, "Merchant Stall");
            stall.localPosition = new Vector3(-6.5f, 0, -4.5f);
            stall.localRotation = Quaternion.Euler(0, 90, 0);
            CreateBlock(stall, "Counter", new Vector3(0, 0.5f, 0), new Vector3(3.2f, 1f, 0.8f), Quaternion.identity, m.wood);
            CreateBlock(stall, "Post Back L", new Vector3(-1.5f, 1.4f, -1.4f), new Vector3(0.16f, 2.8f, 0.16f), Quaternion.identity, m.darkWood);
            CreateBlock(stall, "Post Back R", new Vector3(1.5f, 1.4f, -1.4f), new Vector3(0.16f, 2.8f, 0.16f), Quaternion.identity, m.darkWood);
            CreateBlock(stall, "Post Front L", new Vector3(-1.5f, 1.1f, 0.5f), new Vector3(0.16f, 2.2f, 0.16f), Quaternion.identity, m.darkWood);
            CreateBlock(stall, "Post Front R", new Vector3(1.5f, 1.1f, 0.5f), new Vector3(0.16f, 2.2f, 0.16f), Quaternion.identity, m.darkWood);
            DecoBlock(stall, "Back Beam", new Vector3(0, 2.5f, -1.4f), new Vector3(3.2f, 0.12f, 0.12f), Quaternion.identity, m.darkWood);
            Quaternion roofTilt = Quaternion.Euler(14f, 0, 0);
            Vector3 roofNormal = roofTilt * Vector3.up;
            Vector3 roofCenter = new Vector3(0, 2.58f, -0.4f);
            DecoBlock(stall, "Roof", roofCenter, new Vector3(3.7f, 0.12f, 2.5f), roofTilt, m.roofWood);
            DecoBlock(stall, "Roof Snow", roofCenter + roofNormal * 0.13f, new Vector3(3.72f, 0.12f, 2.4f), roofTilt, m.snow);
            for (float x = -1.6f; x <= 1.6f; x += Rnd(0.35f, 0.6f))
                Cone(stall, "Icicle", new Vector3(x, 2.24f, 0.82f), new Vector3(0.08f, Rnd(0.15f, 0.45f), 0.08f), Quaternion.Euler(180, 0, 0), m.ice);
            DecoBlock(stall, "Fur 1", new Vector3(-0.9f, 1.03f, 0.05f), new Vector3(0.9f, 0.06f, 0.85f), Quaternion.Euler(0, 8, 0), m.fur);
            DecoBlock(stall, "Fur 2", new Vector3(0.15f, 1.03f, 0f), new Vector3(0.7f, 0.05f, 0.75f), Quaternion.Euler(0, -12, 0), m.snow);
            DecoBlock(stall, "Hanging Fur 1", new Vector3(-0.8f, 1.9f, -1.36f), new Vector3(0.7f, 1f, 0.05f), Quaternion.identity, m.fur);
            DecoBlock(stall, "Hanging Fur 2", new Vector3(0.6f, 1.85f, -1.36f), new Vector3(0.6f, 0.9f, 0.05f), Quaternion.identity, m.darkWood);
            Deco(stall, PrimitiveType.Sphere, "Amulet", new Vector3(0.9f, 1.1f, 0.1f), Vector3.one * 0.2f, Quaternion.identity, m.gold);
            Deco(stall, PrimitiveType.Cylinder, "Jar", new Vector3(1.25f, 1.15f, -0.1f), new Vector3(0.18f, 0.15f, 0.18f), Quaternion.identity, m.stone);
            Prim(stall, PrimitiveType.Cylinder, "Barrel", new Vector3(2.2f, 0.5f, -0.6f), new Vector3(0.7f, 0.5f, 0.7f), Quaternion.identity, m.wood);
            Deco(stall, PrimitiveType.Cylinder, "Barrel Snow", new Vector3(2.2f, 1.01f, -0.6f), new Vector3(0.66f, 0.02f, 0.66f), Quaternion.identity, m.snow);
            Prim(stall, PrimitiveType.Cylinder, "Barrel 2", new Vector3(-2.2f, 0.5f, -0.9f), new Vector3(0.7f, 0.5f, 0.7f), Quaternion.identity, m.wood);
            GameObject crate = CreateBlock(stall, "Crate", new Vector3(-2.1f, 0.35f, 0.5f), Vector3.one * 0.7f, Quaternion.Euler(0, 15, 0), m.wood);
            SnowTop(crate, 0.7f, m);
            DecoBlock(stall, "Lantern", new Vector3(1.3f, 1.95f, 0.55f), new Vector3(0.2f, 0.26f, 0.2f), Quaternion.identity, m.lamp);
            PointLight(stall, "Lantern Light", new Vector3(1.3f, 1.9f, 0.7f), new Color(1f, 0.7f, 0.4f), 4.5f, 1f);
        }

        // ---------- Дома ----------

        static void BuildHouses(Transform env, VillageMaterials m)
        {
            Transform houses = Group(env, "Houses");
            Longhouse(houses, "House 1", new Vector3(-17f, 0, -20f), 90, 9f, 6f, 2.6f, m);
            Longhouse(houses, "House 2", new Vector3(-18f, 0, -5f), 90, 8f, 6f, 2.6f, m);
            Longhouse(houses, "House 3", new Vector3(-17.5f, 0, 9f), 90, 10f, 6.5f, 2.8f, m);
            Longhouse(houses, "House 4", new Vector3(-7f, 0, 12.5f), 180, 7f, 5.5f, 2.5f, m);
            Longhouse(houses, "House 5", new Vector3(11f, 0, -20f), -90, 9f, 6f, 2.6f, m);
            Longhouse(houses, "House 6", new Vector3(-24f, 0, -22f), 45, 7f, 5.5f, 2.4f, m);

            // Снежная крепость детей и «Чудище из Северного леса» — снеговик
            Transform play = Group(houses, "Kids Snow Fort");
            play.localPosition = new Vector3(-11f, 0, -13.5f);
            CreateBlock(play, "Snow Wall 1", new Vector3(0, 0.35f, 0), new Vector3(1.8f, 0.7f, 0.45f), Quaternion.Euler(0, 10, 0), m.snow);
            CreateBlock(play, "Snow Wall 2", new Vector3(-1f, 0.3f, 0.8f), new Vector3(1.4f, 0.6f, 0.45f), Quaternion.Euler(0, 80, 0), m.snow);
            Deco(play, PrimitiveType.Sphere, "Snowball 1", new Vector3(0.5f, 0.11f, 0.6f), Vector3.one * 0.22f, Quaternion.identity, m.snow);
            Deco(play, PrimitiveType.Sphere, "Snowball 2", new Vector3(0.72f, 0.11f, 0.45f), Vector3.one * 0.22f, Quaternion.identity, m.snow);
            Deco(play, PrimitiveType.Sphere, "Snowball 3", new Vector3(0.6f, 0.3f, 0.52f), Vector3.one * 0.22f, Quaternion.identity, m.snow);
            DecoBlock(play, "Wooden Sword", new Vector3(-0.2f, 0.05f, 1.3f), new Vector3(0.08f, 0.05f, 0.9f), Quaternion.Euler(0, 40, 0), m.wood);

            Transform monster = Group(play, "Snow Monster");
            monster.localPosition = new Vector3(-2.4f, 0, -1.2f);
            monster.localRotation = Quaternion.Euler(0, 30, 0);
            Prim(monster, PrimitiveType.Sphere, "Body", new Vector3(0, 0.5f, 0), Vector3.one * 1.1f, Quaternion.identity, m.snow);
            Deco(monster, PrimitiveType.Sphere, "Chest", new Vector3(0, 1.25f, 0), Vector3.one * 0.8f, Quaternion.identity, m.snow);
            Deco(monster, PrimitiveType.Sphere, "Head", new Vector3(0, 1.82f, 0), Vector3.one * 0.55f, Quaternion.identity, m.snow);
            Deco(monster, PrimitiveType.Sphere, "Eye L", new Vector3(-0.1f, 1.9f, 0.24f), Vector3.one * 0.07f, Quaternion.identity, m.darkWood);
            Deco(monster, PrimitiveType.Sphere, "Eye R", new Vector3(0.1f, 1.9f, 0.24f), Vector3.one * 0.07f, Quaternion.identity, m.darkWood);
            Cone(monster, "Nose", new Vector3(0, 1.82f, 0.25f), new Vector3(0.09f, 0.3f, 0.09f), Quaternion.Euler(90, 0, 0), m.carrot);
            DecoBlock(monster, "Arm L", new Vector3(-0.6f, 1.4f, 0), new Vector3(0.7f, 0.05f, 0.05f), Quaternion.Euler(0, 0, 25), m.darkWood);
            DecoBlock(monster, "Arm R", new Vector3(0.6f, 1.4f, 0), new Vector3(0.7f, 0.05f, 0.05f), Quaternion.Euler(0, 0, -30), m.darkWood);
            Cone(monster, "Horn L", new Vector3(-0.15f, 2.02f, 0), new Vector3(0.08f, 0.25f, 0.08f), Quaternion.Euler(0, 0, 25), m.darkWood);
            Cone(monster, "Horn R", new Vector3(0.15f, 2.02f, 0), new Vector3(0.08f, 0.25f, 0.08f), Quaternion.Euler(0, 0, -25), m.darkWood);
        }

        // Северный бревенчатый дом: каменный цоколь, стены из брёвен, крутая двускатная крыша под снегом,
        // скрещённые коньки, сосульки, печная труба с дымом, поленница. Фасад (дверь) смотрит в +Z дома.
        static void Longhouse(Transform parent, string name, Vector3 position, float yaw, float length, float width, float wallHeight,
            VillageMaterials m, float doorWidth = 1.2f, float doorHeight = 2.1f)
        {
            Transform house = Group(parent, name);
            house.localPosition = position;
            house.localRotation = Quaternion.Euler(0, yaw, 0);
            const float foundation = 0.55f;
            float top = foundation + wallHeight, front = width / 2f;

            CreateBlock(house, "Foundation", new Vector3(0, foundation / 2f, 0), new Vector3(length + 0.35f, foundation, width + 0.35f), Quaternion.identity, m.stone);
            CreateBlock(house, "Walls", new Vector3(0, foundation + wallHeight / 2f, 0), new Vector3(length, wallHeight, width), Quaternion.identity, m.logs);
            for (float y = foundation + 0.45f; y < top - 0.1f; y += 0.5f)
                DecoBlock(house, "Log Seam", new Vector3(0, y, 0), new Vector3(length + 0.03f, 0.05f, width + 0.03f), Quaternion.identity, m.darkWood);
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    DecoBlock(house, "Corner Post", new Vector3(sx * length / 2f, foundation + wallHeight / 2f, sz * width / 2f),
                        new Vector3(0.4f, wallHeight + 0.2f, 0.4f), Quaternion.identity, m.darkWood);

            // Фронтоны: куб, повёрнутый на 45°, — над стенами торчит треугольник под скаты крыши
            float diamond = width / 1.41421f;
            CreateBlock(house, "Gables", new Vector3(0, top, 0), new Vector3(length, diamond, diamond), Quaternion.Euler(45, 0, 0), m.logs);
            float ridge = top + width / 2f;
            GableRoof(house, "Roof", new Vector3(0, ridge, 0), length + 1f, width / 2f + 0.7f, 45f, m, true);
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * (length / 2f + 0.5f);
                DecoBlock(house, "Ridge Horn", new Vector3(x, ridge + 0.55f, 0), new Vector3(0.16f, 0.16f, 1.7f), Quaternion.Euler(45, 0, 0), m.darkWood);
                DecoBlock(house, "Ridge Horn", new Vector3(x, ridge + 0.55f, 0), new Vector3(0.16f, 0.16f, 1.7f), Quaternion.Euler(-45, 0, 0), m.darkWood);
            }

            // Дверь, наличник, ступень
            CreateBlock(house, "Door", new Vector3(0, foundation + doorHeight / 2f, front + 0.04f), new Vector3(doorWidth, doorHeight, 0.12f), Quaternion.identity, m.darkWood);
            for (int s = -1; s <= 1; s += 2)
                DecoBlock(house, "Door Frame", new Vector3(s * (doorWidth / 2f + 0.09f), foundation + (doorHeight + 0.2f) / 2f, front + 0.06f),
                    new Vector3(0.18f, doorHeight + 0.2f, 0.2f), Quaternion.identity, m.wood);
            DecoBlock(house, "Door Lintel", new Vector3(0, foundation + doorHeight + 0.1f, front + 0.07f), new Vector3(doorWidth + 0.5f, 0.2f, 0.22f), Quaternion.identity, m.wood);
            CreateBlock(house, "Step", new Vector3(0, foundation / 2f, front + 0.5f), new Vector3(doorWidth + 0.8f, foundation, 0.7f), Quaternion.identity, m.stone);

            // Тёплый свет в окнах
            for (int side = -1; side <= 1; side += 2)
                for (int s = -1; s <= 1; s += 2)
                {
                    float z = side * (front + 0.02f);
                    DecoBlock(house, "Window Frame", new Vector3(s * length * 0.3f, foundation + 1.55f, z), new Vector3(0.95f, 0.8f, 0.06f), Quaternion.identity, m.darkWood);
                    DecoBlock(house, "Window", new Vector3(s * length * 0.3f, foundation + 1.55f, z + side * 0.03f), new Vector3(0.7f, 0.55f, 0.06f), Quaternion.identity, m.window);
                }

            // Печная труба с дымом
            Vector3 chimney = new Vector3(length * 0.28f, top + width / 4f + 0.5f, -width / 4f);
            CreateBlock(house, "Chimney", chimney, new Vector3(0.8f, 2.2f, 0.8f), Quaternion.identity, m.stone);
            DecoBlock(house, "Chimney Snow", chimney + Vector3.up * 1.12f, new Vector3(0.9f, 0.1f, 0.9f), Quaternion.identity, m.snow);
            Smoke(house, chimney + Vector3.up * 1.3f);

            // Поленница сбоку
            Transform pile = Group(house, "Woodpile");
            pile.localPosition = new Vector3(length / 2f + 0.75f, 0, 0.6f);
            for (int row = 0; row < 3; row++)
                for (int i = 0; i < 4 - row; i++)
                    Deco(pile, PrimitiveType.Cylinder, "Log", new Vector3(0, 0.15f + row * 0.26f, -0.42f + i * 0.28f + row * 0.14f),
                        new Vector3(0.26f, 0.45f, 0.26f), Quaternion.Euler(0, 0, 90), m.wood);
            DecoBlock(pile, "Snow", new Vector3(0, 0.82f, 0f), new Vector3(0.9f, 0.1f, 0.5f), Quaternion.identity, m.snow);

            // Сугроб у задней стены
            Deco(house, PrimitiveType.Sphere, "Drift", new Vector3(-length * 0.2f, 0.05f, -front - 0.4f), new Vector3(length * 0.5f, 0.8f, 1.4f), Quaternion.identity, m.snow);
        }

        // Двускатная крыша со снегом. ridge — середина конька; скаты вдоль локальной X, спадают к ±Z.
        static void GableRoof(Transform parent, string name, Vector3 ridge, float length, float halfSpan, float pitch, VillageMaterials m, bool icicles)
        {
            Transform roof = Group(parent, name);
            roof.localPosition = ridge;
            const float thickness = 0.22f;
            float rad = pitch * Mathf.Deg2Rad;
            float slant = halfSpan / Mathf.Cos(rad);
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 normal = new Vector3(0, Mathf.Cos(rad), s * Mathf.Sin(rad));
                Vector3 center = new Vector3(0, -halfSpan / 2f * Mathf.Tan(rad), s * halfSpan / 2f);
                Quaternion tilt = Quaternion.Euler(s * pitch, 0, 0);
                CreateBlock(roof, s > 0 ? "Slope Front" : "Slope Back", center + normal * (thickness / 2f), new Vector3(length, thickness, slant), tilt, m.roofWood);
                DecoBlock(roof, s > 0 ? "Snow Front" : "Snow Back", center + normal * (thickness + 0.07f), new Vector3(length + 0.04f, 0.14f, slant - 0.08f), tilt, m.snow);

                if (icicles)
                {
                    float eaveY = -halfSpan * Mathf.Tan(rad);
                    for (float x = -length / 2f + 0.3f; x < length / 2f - 0.2f; x += Rnd(0.35f, 0.75f))
                        Cone(roof, "Icicle", new Vector3(x, eaveY + 0.02f, s * (halfSpan - 0.08f)),
                            new Vector3(0.09f, Rnd(0.2f, 0.65f), 0.09f), Quaternion.Euler(180, 0, 0), m.ice);
                }
            }
            DecoBlock(roof, "Snow Ridge", new Vector3(0, thickness + 0.06f, 0), new Vector3(length + 0.04f, 0.32f, 0.32f), Quaternion.Euler(45, 0, 0), m.snow);
        }

        // ---------- Хутор фермера ----------

        static void BuildFarm(Transform env, VillageMaterials m)
        {
            Transform farm = Group(env, "Farm");
            // Поле под снегом: тёмная земля и белые гряды
            CreateBlock(farm, "Field Soil", new Vector3(26f, 0.01f, -10.7f), new Vector3(12.4f, 0.02f, 13f), Quaternion.identity, m.field);
            for (int i = 0; i < 8; i++)
                DecoBlock(farm, "Snowy Furrow " + (i + 1), new Vector3(26f, 0.12f, -16.3f + i * 1.6f), new Vector3(12f, 0.28f, 0.8f), Quaternion.identity, m.snow);

            // Ограда, проход со стороны дороги
            for (int i = 0; i <= 8; i++)
            {
                float z = -17.5f + i * 1.6f;
                CreateBlock(farm, "Fence Post W " + i, new Vector3(19.4f, 0.6f, z), new Vector3(0.15f, 1.2f, 0.15f), Quaternion.identity, m.darkWood);
                DecoBlock(farm, "Post Snow", new Vector3(19.4f, 1.24f, z), new Vector3(0.2f, 0.08f, 0.2f), Quaternion.identity, m.snow);
            }
            CreateBlock(farm, "Fence Rail W (south)", new Vector3(19.4f, 0.8f, -15.1f), new Vector3(0.08f, 0.1f, 4.8f), Quaternion.identity, m.wood);
            CreateBlock(farm, "Fence Rail W (north)", new Vector3(19.4f, 0.8f, -6.3f), new Vector3(0.08f, 0.1f, 4.8f), Quaternion.identity, m.wood);
            CreateBlock(farm, "Fence Rail S", new Vector3(26f, 0.8f, -17.5f), new Vector3(13.2f, 0.1f, 0.08f), Quaternion.identity, m.wood);
            CreateBlock(farm, "Fence Rail N", new Vector3(26f, 0.8f, -3.9f), new Vector3(13.2f, 0.1f, 0.08f), Quaternion.identity, m.wood);

            // Стога под снежными шапками
            Haystack(farm, new Vector3(17f, 0, -2.6f), 1.6f, m);
            Haystack(farm, new Vector3(34f, 0, -1.8f), 1.8f, m);
            Haystack(farm, new Vector3(35.5f, 0, -5f), 1.5f, m);

            // Пугало в снегу
            CreateBlock(farm, "Scarecrow Pole", new Vector3(27f, 1.1f, -10f), new Vector3(0.12f, 2.2f, 0.12f), Quaternion.identity, m.darkWood);
            DecoBlock(farm, "Scarecrow Arms", new Vector3(27f, 1.7f, -10f), new Vector3(1.4f, 0.1f, 0.1f), Quaternion.identity, m.darkWood);
            DecoBlock(farm, "Scarecrow Arms Snow", new Vector3(27f, 1.78f, -10f), new Vector3(1.3f, 0.06f, 0.12f), Quaternion.identity, m.snow);
            Deco(farm, PrimitiveType.Sphere, "Scarecrow Head", new Vector3(27f, 2.35f, -10f), Vector3.one * 0.45f, Quaternion.identity, m.hay);
            Cone(farm, "Scarecrow Hat", new Vector3(27f, 2.5f, -10f), new Vector3(0.5f, 0.4f, 0.5f), Quaternion.identity, m.fur);

            // Пустой загон (овец унесли волки)
            Transform pen = Group(farm, "Empty Pen");
            pen.localPosition = new Vector3(24.5f, 0, 11.5f);
            CreateBlock(pen, "Pen W", new Vector3(-2.5f, 0.5f, 0), new Vector3(0.12f, 1f, 5f), Quaternion.identity, m.wood);
            CreateBlock(pen, "Pen E", new Vector3(2.5f, 0.5f, 0), new Vector3(0.12f, 1f, 5f), Quaternion.identity, m.wood);
            CreateBlock(pen, "Pen N", new Vector3(0, 0.5f, 2.5f), new Vector3(5f, 1f, 0.12f), Quaternion.identity, m.wood);
            DecoBlock(pen, "Pen W Snow", new Vector3(-2.5f, 1.03f, 0), new Vector3(0.16f, 0.06f, 5f), Quaternion.identity, m.snow);
            DecoBlock(pen, "Pen E Snow", new Vector3(2.5f, 1.03f, 0), new Vector3(0.16f, 0.06f, 5f), Quaternion.identity, m.snow);
            DecoBlock(pen, "Pen N Snow", new Vector3(0, 1.03f, 2.5f), new Vector3(5f, 0.06f, 0.16f), Quaternion.identity, m.snow);

            Longhouse(farm, "Farmhouse", new Vector3(32f, 0, 4f), 180, 9f, 7f, 2.8f, m);
        }

        static void Haystack(Transform parent, Vector3 position, float size, VillageMaterials m)
        {
            Transform stack = Group(parent, "Haystack");
            stack.localPosition = position;
            Prim(stack, PrimitiveType.Cylinder, "Base", new Vector3(0, 0.6f, 0), new Vector3(size, 0.6f, size), Quaternion.identity, m.hay);
            Deco(stack, PrimitiveType.Sphere, "Top", new Vector3(0, 1.2f, 0), new Vector3(size, size * 0.62f, size), Quaternion.identity, m.hay);
            Deco(stack, PrimitiveType.Sphere, "Snow Cap", new Vector3(0, 1.38f, 0), new Vector3(size * 0.92f, size * 0.42f, size * 0.92f), Quaternion.identity, m.snow);
        }

        // ---------- Великий чертог и трон Королевы ----------

        static void BuildGreatHall(Transform env, VillageMaterials m)
        {
            Transform yard = Group(env, "Great Hall");
            CreateBlock(yard, "Yard Flagstones", new Vector3(0, 0.009f, 26f), new Vector3(20, 0.01f, 12), Quaternion.identity, m.stone);
            CreateBlock(yard, "Stone Path", new Vector3(0, 0.012f, 14.5f), new Vector3(3f, 0.01f, 13f), Quaternion.identity, m.stone);

            Longhouse(yard, "Hall", new Vector3(0, 0, 38.5f), 180, 26f, 12f, 4.6f, m, 2.6f, 3.6f);
            // Знамёна и жаровни у входа
            for (int s = -1; s <= 1; s += 2)
            {
                DecoBlock(yard, "Hall Banner", new Vector3(s * 6.5f, 3.4f, 32.42f), new Vector3(1.6f, 3.2f, 0.05f), Quaternion.identity, m.carpet);
                DecoBlock(yard, "Hall Banner Trim", new Vector3(s * 6.5f, 1.85f, 32.4f), new Vector3(1.6f, 0.12f, 0.06f), Quaternion.identity, m.gold);
                DecoBlock(yard, "Hall Banner Pole", new Vector3(s * 6.5f, 5.05f, 32.38f), new Vector3(1.9f, 0.1f, 0.1f), Quaternion.identity, m.darkWood);
                Brazier(yard, new Vector3(s * 2.8f, 0f, 31.6f), m);
            }

            // Помост и ступень
            CreateBlock(yard, "Dais Step", new Vector3(0, 0.125f, 22.4f), new Vector3(8f, 0.25f, 0.8f), Quaternion.identity, m.stone);
            CreateBlock(yard, "Dais", new Vector3(0, 0.25f, 26f), new Vector3(8f, 0.5f, 6.4f), Quaternion.identity, m.stone);
            DecoBlock(yard, "Fur Rug", new Vector3(0, 0.51f, 25f), new Vector3(2.4f, 0.02f, 3.4f), Quaternion.identity, m.fur);

            // Резной деревянный трон
            Transform throne = Group(yard, "Throne");
            throne.localPosition = new Vector3(0, 0.5f, 27.6f);
            CreateBlock(throne, "Seat", new Vector3(0, 0.45f, 0), new Vector3(1.5f, 0.9f, 1.2f), Quaternion.identity, m.darkWood);
            CreateBlock(throne, "Back", new Vector3(0, 1.8f, 0.55f), new Vector3(1.6f, 2.8f, 0.22f), Quaternion.identity, m.darkWood);
            for (int s = -1; s <= 1; s += 2)
            {
                DecoBlock(throne, "Armrest", new Vector3(s * 0.7f, 1.1f, 0f), new Vector3(0.18f, 0.12f, 1.1f), Quaternion.identity, m.darkWood);
                Cone(throne, "Carved Horn", new Vector3(s * 0.7f, 3.15f, 0.55f), new Vector3(0.2f, 0.7f, 0.2f), Quaternion.Euler(0, 0, -s * 25f), m.darkWood);
            }
            DecoBlock(throne, "Fur", new Vector3(0, 0.93f, 0), new Vector3(1.3f, 0.07f, 1.05f), Quaternion.identity, m.fur);
            DecoBlock(throne, "Back Fur", new Vector3(0, 1.7f, 0.43f), new Vector3(1.2f, 1.6f, 0.04f), Quaternion.identity, m.snow);
            Deco(throne, PrimitiveType.Sphere, "Gold Crest", new Vector3(0, 3.3f, 0.55f), Vector3.one * 0.3f, Quaternion.identity, m.gold);

            // Навес над троном на резных столбах
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = 0; sz < 2; sz++)
                    CreateBlock(yard, "Canopy Post", new Vector3(sx * 4.3f, 2.5f, sz == 0 ? 23.3f : 29f), new Vector3(0.35f, 4f, 0.35f), Quaternion.identity, m.darkWood);
            for (int s = -1; s <= 1; s += 2)
                DecoBlock(yard, "Canopy Beam", new Vector3(s * 4.3f, 4.55f, 26.15f), new Vector3(0.3f, 0.3f, 6.3f), Quaternion.identity, m.darkWood);
            DecoBlock(yard, "Canopy Beam", new Vector3(0, 4.55f, 23.3f), new Vector3(9f, 0.3f, 0.3f), Quaternion.identity, m.darkWood);
            DecoBlock(yard, "Canopy Beam", new Vector3(0, 4.55f, 29f), new Vector3(9f, 0.3f, 0.3f), Quaternion.identity, m.darkWood);
            GableRoof(yard, "Canopy Roof", new Vector3(0, 6.7f, 26.15f), 10f, 3.6f, 30f, m, true);
            for (int s = -1; s <= 1; s += 2)
            {
                DecoBlock(yard, "Canopy Horn", new Vector3(s * 5.1f, 7.2f, 26.15f), new Vector3(0.16f, 0.16f, 1.6f), Quaternion.Euler(35, 0, 0), m.darkWood);
                DecoBlock(yard, "Canopy Horn", new Vector3(s * 5.1f, 7.2f, 26.15f), new Vector3(0.16f, 0.16f, 1.6f), Quaternion.Euler(-35, 0, 0), m.darkWood);
            }

            // Жаровни по бокам трона
            for (int s = -1; s <= 1; s += 2)
                Brazier(yard, new Vector3(s * 3.3f, 0.5f, 23.5f), m);

            // Шесты со знамёнами у двора
            for (int s = -1; s <= 1; s += 2)
            {
                CreateBlock(yard, "Banner Pole", new Vector3(s * 8f, 3.5f, 21.5f), new Vector3(0.2f, 7f, 0.2f), Quaternion.identity, m.darkWood);
                DecoBlock(yard, "Banner", new Vector3(s * 8f + s * 0.75f, 5.6f, 21.5f), new Vector3(1.4f, 2.4f, 0.04f), Quaternion.identity, m.carpet);
                Cone(yard, "Pole Tip", new Vector3(s * 8f, 7f, 21.5f), new Vector3(0.22f, 0.4f, 0.22f), Quaternion.identity, m.gold);
            }
        }

        static void Brazier(Transform parent, Vector3 position, VillageMaterials m)
        {
            Transform brazier = Group(parent, "Brazier");
            brazier.localPosition = position;
            Prim(brazier, PrimitiveType.Cylinder, "Stand", new Vector3(0, 0.45f, 0), new Vector3(0.18f, 0.45f, 0.18f), Quaternion.identity, m.iron);
            Deco(brazier, PrimitiveType.Cylinder, "Bowl", new Vector3(0, 0.95f, 0), new Vector3(0.75f, 0.1f, 0.75f), Quaternion.identity, m.iron);
            Fire(brazier, "Flame", new Vector3(0, 1.05f, 0), 0.8f, true);
        }

        // ---------- Ристалище ----------

        static void BuildTrainingGround(Transform env, VillageMaterials m)
        {
            Transform ground = Group(env, "Training Yard");
            CreateBlock(ground, "Trodden Snow", new Vector3(22f, 0.01f, 22f), new Vector3(14, 0.02f, 12), Quaternion.identity, m.path);

            for (int i = 0; i < 3; i++)
            {
                Vector3 p = new Vector3(19f + i * 3.5f, 0, 25f);
                CreateBlock(ground, $"Dummy {i + 1} Post", p + new Vector3(0, 0.9f, 0), new Vector3(0.25f, 1.8f, 0.25f), Quaternion.identity, m.darkWood);
                DecoBlock(ground, $"Dummy {i + 1} Arms", p + new Vector3(0, 1.4f, 0), new Vector3(1.2f, 0.15f, 0.15f), Quaternion.identity, m.darkWood);
                DecoBlock(ground, $"Dummy {i + 1} Arms Snow", p + new Vector3(0, 1.5f, 0), new Vector3(1.1f, 0.06f, 0.16f), Quaternion.identity, m.snow);
                Deco(ground, PrimitiveType.Sphere, $"Dummy {i + 1} Head", p + new Vector3(0, 2f, 0), Vector3.one * 0.4f, Quaternion.identity, m.hay);
                Deco(ground, PrimitiveType.Sphere, $"Dummy {i + 1} Snow", p + new Vector3(0, 2.14f, 0), new Vector3(0.36f, 0.18f, 0.36f), Quaternion.identity, m.snow);
            }

            // Стойка с оружием и щиты на ограде
            CreateBlock(ground, "Weapon Rack", new Vector3(27.5f, 0.9f, 19f), new Vector3(0.2f, 1.8f, 2.6f), Quaternion.identity, m.wood);
            for (int i = 0; i < 3; i++)
                DecoBlock(ground, "Rack Sword " + (i + 1), new Vector3(27.3f, 1f, 18.2f + i * 0.8f), new Vector3(0.05f, 1.6f, 0.12f), Quaternion.Euler(0, 0, 8), m.stone);

            // Бревенчатая ограда; вход с юго-запада, со стороны тропы
            const float x0 = 15f, x1 = 29f, z0 = 16f, z1 = 28f;
            Fence(ground, new Vector3(x0, 0, 19.5f), new Vector3(x0, 0, z1), m);
            Fence(ground, new Vector3(x0, 0, z1), new Vector3(x1, 0, z1), m);
            Fence(ground, new Vector3(x1, 0, z1), new Vector3(x1, 0, z0), m);
            Fence(ground, new Vector3(x1, 0, z0), new Vector3(18.5f, 0, z0), m);
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = new Vector3(x1 + 0.12f, 1.1f, 20.5f + i * 1.5f);
                Deco(ground, PrimitiveType.Cylinder, "Shield " + (i + 1), p, new Vector3(0.9f, 0.04f, 0.9f), Quaternion.Euler(0, 0, 90), i % 2 == 0 ? m.cloth : m.carpet);
                Deco(ground, PrimitiveType.Sphere, "Shield Boss " + (i + 1), p + new Vector3(-0.05f, 0, 0), Vector3.one * 0.16f, Quaternion.identity, m.gold);
            }

            // Мишень для лучников
            Transform target = Group(ground, "Archery Target");
            target.localPosition = new Vector3(25.5f, 0, 27f);
            DecoBlock(target, "Leg L", new Vector3(-0.4f, 0.8f, 0.2f), new Vector3(0.1f, 1.7f, 0.1f), Quaternion.Euler(-10, 0, 0), m.darkWood);
            DecoBlock(target, "Leg R", new Vector3(0.4f, 0.8f, 0.2f), new Vector3(0.1f, 1.7f, 0.1f), Quaternion.Euler(-10, 0, 0), m.darkWood);
            Deco(target, PrimitiveType.Cylinder, "Target", new Vector3(0, 1.3f, 0f), new Vector3(1.4f, 0.08f, 1.4f), Quaternion.Euler(80, 0, 0), m.hay);
            Deco(target, PrimitiveType.Cylinder, "Bullseye", new Vector3(0, 1.3f, -0.09f), new Vector3(0.45f, 0.02f, 0.45f), Quaternion.Euler(80, 0, 0), m.carpet);
        }

        static void Fence(Transform parent, Vector3 from, Vector3 to, VillageMaterials m)
        {
            Vector3 dir = to - from;
            int posts = Mathf.Max(1, Mathf.RoundToInt(dir.magnitude / 2f));
            for (int i = 0; i <= posts; i++)
            {
                Vector3 p = from + dir * i / posts;
                CreateBlock(parent, "Fence Post", p + Vector3.up * 0.6f, new Vector3(0.18f, 1.2f, 0.18f), Quaternion.identity, m.darkWood);
                DecoBlock(parent, "Post Snow", p + Vector3.up * 1.24f, new Vector3(0.22f, 0.08f, 0.22f), Quaternion.identity, m.snow);
            }
            Quaternion along = Quaternion.LookRotation(dir.normalized);
            Vector3 mid = (from + to) / 2f;
            CreateBlock(parent, "Fence Rail", mid + Vector3.up * 0.85f, new Vector3(0.1f, 0.12f, dir.magnitude), along, m.wood);
            DecoBlock(parent, "Fence Rail Low", mid + Vector3.up * 0.45f, new Vector3(0.1f, 0.12f, dir.magnitude), along, m.wood);
            DecoBlock(parent, "Rail Snow", mid + Vector3.up * 0.94f, new Vector3(0.12f, 0.05f, dir.magnitude), along, m.snow);
        }

        // ---------- Ельник ----------

        static void BuildForest(Transform env, VillageMaterials m)
        {
            Transform forest = Group(env, "Pine Forest");

            // Внутри деревни: у подножия скал и несколько елей между домами
            for (int a = 0; a < 360; a += 9)
            {
                float rad = (a + Rnd(-3f, 3f)) * Mathf.Deg2Rad, r = Rnd(33.5f, 38f);
                Vector3 p = new Vector3(Mathf.Sin(rad) * r, 0, Mathf.Cos(rad) * r);
                if (IsOpenGround(p))
                    Pine(forest, p, Rnd(0.8f, 1.25f), m);
            }
            Vector3[] inner =
            {
                new Vector3(-26, 0, -8), new Vector3(-10, 0, -26), new Vector3(15.5f, 0, -30), new Vector3(-12, 0, 24),
                new Vector3(14, 0, 4), new Vector3(-34, 0, 13.5f), new Vector3(9, 0, 27), new Vector3(-31, 0, -3),
            };
            foreach (Vector3 p in inner)
                Pine(forest, p, Rnd(0.9f, 1.2f), m);

            // Снаружи, за скалами — густой ельник, верхушки видны над утёсами
            for (int a = 0; a < 360; a += 5)
            {
                float rad = (a + Rnd(-2f, 2f)) * Mathf.Deg2Rad, r = Rnd(48f, 60f);
                Pine(forest, new Vector3(Mathf.Sin(rad) * r, 0, Mathf.Cos(rad) * r), Rnd(1.3f, 2f), m);
            }
        }

        static void Pine(Transform parent, Vector3 position, float scale, VillageMaterials m)
        {
            Transform tree = Group(parent, "Pine");
            tree.localPosition = position;
            tree.localRotation = Quaternion.Euler(0, Rnd(0f, 360f), 0);
            Prim(tree, PrimitiveType.Cylinder, "Trunk", new Vector3(0, 1.3f * scale, 0), new Vector3(0.38f, 1.3f, 0.38f) * scale, Quaternion.identity, m.trunk);
            for (int k = 0; k < 4; k++)
            {
                float d = (3.8f - 0.8f * k) * scale, h = (2.6f - 0.25f * k) * scale, y = (1.1f + 1.15f * k) * scale;
                Quaternion yaw = Quaternion.Euler(0, k * 17f, 0);
                Cone(tree, "Needles " + k, new Vector3(0, y, 0), new Vector3(d, h, d), yaw, m.pine);
                const float cap = 0.5f;
                Cone(tree, "Snow " + k, new Vector3(0, y + h * (1f - cap), 0), new Vector3(d * cap * 1.04f, h * cap, d * cap * 1.04f), yaw, m.snow);
            }
        }

        // ---------- Фонари ----------

        static void BuildLanterns(Transform env, VillageMaterials m)
        {
            Transform lanterns = Group(env, "Lanterns");
            Vector3[] spots =
            {
                new Vector3(2.6f, 0, -22f), new Vector3(-2.6f, 0, -12f), new Vector3(-2.6f, 0, 15f), new Vector3(2.6f, 0, 19f),
                new Vector3(-4.5f, 0, -34f), new Vector3(10f, 0, -2.2f), new Vector3(-12f, 0, 2.2f), new Vector3(16.5f, 0, 2.2f),
            };
            foreach (Vector3 p in spots)
            {
                Transform lantern = Group(lanterns, "Lantern");
                lantern.localPosition = p;
                float side = p.x >= 0 ? -1f : 1f; // лампа висит над дорогой
                CreateBlock(lantern, "Post", new Vector3(0, 1.4f, 0), new Vector3(0.16f, 2.8f, 0.16f), Quaternion.identity, m.darkWood);
                DecoBlock(lantern, "Post Snow", new Vector3(0, 2.84f, 0), new Vector3(0.2f, 0.08f, 0.2f), Quaternion.identity, m.snow);
                DecoBlock(lantern, "Arm", new Vector3(side * 0.35f, 2.7f, 0), new Vector3(0.7f, 0.1f, 0.1f), Quaternion.identity, m.darkWood);
                DecoBlock(lantern, "Lamp", new Vector3(side * 0.62f, 2.42f, 0), new Vector3(0.22f, 0.3f, 0.22f), Quaternion.identity, m.lamp);
                DecoBlock(lantern, "Lamp Cap", new Vector3(side * 0.62f, 2.6f, 0), new Vector3(0.3f, 0.06f, 0.3f), Quaternion.identity, m.iron);
                PointLight(lantern, "Light", new Vector3(side * 0.62f, 2.3f, 0), new Color(1f, 0.7f, 0.4f), 6f, 1.3f);
            }
        }

        // ---------- Спуск в подземелье ----------

        // Каменный проём в скальном холме на северо-западе, у тропы от Великого чертога.
        // Внутри темнота и ступени вниз; подойти вплотную — переход в пыточную (Dungeon, у дубовой двери).
        // Выход из пыточной (лестница наверх) приводит обратно сюда.
        static readonly Vector3 DungeonEntrancePosition = new Vector3(-30f, 0f, 21f);

        static void BuildDungeonEntrance(Transform env, VillageMaterials m)
        {
            Material darkness = WinterMat("M_Winter_Darkness", Color.black, 0f);
            Transform root = Group(env, "Dungeon Entrance");
            root.localPosition = DungeonEntrancePosition;
            root.localRotation = Quaternion.Euler(0f, 90f, 0f); // проём смотрит на восток, к деревне

            // Скальный холм с вырезанным проходом
            GameObject left = CreateBlock(root, "Mound Left", new Vector3(-2.7f, 2.1f, -2.2f), new Vector3(3.2f, 4.2f, 6.5f), Quaternion.Euler(0, 4, -3), m.rock);
            SnowTop(left, 4.2f, m);
            GameObject right = CreateBlock(root, "Mound Right", new Vector3(2.7f, 2.3f, -2.4f), new Vector3(3.2f, 4.6f, 6.8f), Quaternion.Euler(0, -5, 3), m.rock);
            SnowTop(right, 4.6f, m);
            GameObject top = CreateBlock(root, "Mound Top", new Vector3(0f, 4.1f, -2.6f), new Vector3(2.6f, 1.8f, 6.2f), Quaternion.identity, m.rock);
            SnowTop(top, 1.8f, m);
            CreateBlock(root, "Mound Back", new Vector3(0f, 2f, -5.4f), new Vector3(8.5f, 4.4f, 1.2f), Quaternion.identity, m.rock);

            // Каменная арка
            for (int sx = -1; sx <= 1; sx += 2)
            {
                CreateBlock(root, "Arch Pillar", new Vector3(sx * 1.3f, 1.45f, 0.75f), new Vector3(0.55f, 2.9f, 0.6f), Quaternion.identity, m.stone);
                DecoBlock(root, "Pillar Snow", new Vector3(sx * 1.3f, 2.93f, 0.75f), new Vector3(0.6f, 0.08f, 0.65f), Quaternion.identity, m.snow);
            }
            CreateBlock(root, "Arch Lintel", new Vector3(0f, 3.15f, 0.75f), new Vector3(3.3f, 0.5f, 0.7f), Quaternion.identity, m.stone);
            DecoBlock(root, "Lintel Snow", new Vector3(0f, 3.43f, 0.75f), new Vector3(3.35f, 0.1f, 0.75f), Quaternion.identity, m.snow);
            for (int i = 0; i < 3; i++)
                DecoBlock(root, "Icicle", new Vector3(-0.8f + i * 0.75f, 2.8f, 1.08f), new Vector3(0.06f, 0.35f, 0.06f), Quaternion.identity, m.ice);

            // Темнота внутри и ступени, уходящие вниз
            DecoBlock(root, "Darkness Floor", new Vector3(0f, 0.012f, -1.9f), new Vector3(2.1f, 0.01f, 5f), Quaternion.identity, darkness);
            DecoBlock(root, "Darkness Back", new Vector3(0f, 1.6f, -4.7f), new Vector3(2.1f, 3.2f, 0.1f), Quaternion.identity, darkness);
            DecoBlock(root, "Darkness Ceiling", new Vector3(0f, 3.0f, -1.9f), new Vector3(2.1f, 0.05f, 5f), Quaternion.identity, darkness);
            for (int i = 0; i < 4; i++)
                DecoBlock(root, "Step " + (i + 1), new Vector3(0f, 0.03f, 0.2f - i * 0.55f), new Vector3(2f, 0.05f, 0.08f), Quaternion.identity, m.stone);
            PointLight(root, "Glow Below", new Vector3(0f, 0.6f, -3.2f), new Color(1f, 0.45f, 0.2f), 4f, 0.8f);

            // Решётка поднята, рядом жаровни и предупреждающая табличка
            DecoBlock(root, "Raised Grate", new Vector3(0f, 2.75f, 0.42f), new Vector3(2.1f, 0.12f, 0.08f), Quaternion.identity, m.iron);
            for (int sx = -1; sx <= 1; sx += 2)
                Brazier(root, new Vector3(sx * 2.2f, 0f, 1.7f), m);
            Transform sign = Group(root, "Sign");
            sign.localPosition = new Vector3(-2.9f, 0f, 2.6f);
            sign.localRotation = Quaternion.Euler(0, 15, 0);
            CreateBlock(sign, "Post", new Vector3(0, 0.75f, 0), new Vector3(0.12f, 1.5f, 0.12f), Quaternion.identity, m.darkWood);
            DecoBlock(sign, "Board", new Vector3(0, 1.35f, 0.08f), new Vector3(0.9f, 0.4f, 0.05f), Quaternion.identity, m.wood);
            DecoBlock(sign, "Board Snow", new Vector3(0, 1.57f, 0.08f), new Vector3(0.92f, 0.05f, 0.07f), Quaternion.identity, m.snow);
            Deco(sign, PrimitiveType.Sphere, "Skull Mark", new Vector3(0, 1.36f, 0.12f), new Vector3(0.16f, 0.16f, 0.04f), Quaternion.identity, m.snow);

            // Тропа от двора чертога
            CreateBlock(root, "Path To Entrance", new Vector3(0f, 0.004f, 10.5f), new Vector3(2.2f, 0.01f, 19f), Quaternion.identity, m.path);

            // Переход и точка, где Эйден появится, поднявшись из пыточной
            GameObject portal = new GameObject("Portal To Dungeon");
            portal.transform.SetParent(root, false);
            portal.transform.localPosition = new Vector3(0f, 0f, -0.4f);
            LevelPortal lp = portal.AddComponent<LevelPortal>();
            lp.targetScene = "Dungeon";
            lp.targetSpawn = DungeonFromVillageSpawn;
            lp.radius = 1.3f;
            lp.hint = "Спуститься в подземелье";
            SpawnPoint(root, VillageFromDungeonSpawn, root.TransformPoint(new Vector3(0f, 0f, 4.2f)), 90f);
        }

        // ---------- Частицы: снег, огонь, дым ----------

        static void BuildSnowfall(Transform parent)
        {
            GameObject go = new GameObject("Snowfall");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = VillagePlayerStart + Vector3.up * 13f;
            go.AddComponent<FollowCameraXZ>().height = 11f;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = 9f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
            main.startColor = new Color(1f, 1f, 1f, 0.95f);
            main.maxParticles = 12000;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = 1100f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(46f, 1f, 46f);

            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.35f, 0.45f);
            velocity.y = new ParticleSystem.MinMaxCurve(-1.7f, -1.1f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);

            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = ParticleMat("M_Winter_FX_Snow", Color.white, false);
        }

        static void Fire(Transform parent, string name, Vector3 localPosition, float size, bool withLight)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f * size, 1.4f * size);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f * size, 0.7f * size);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.18f, 0.9f), new Color(1f, 0.8f, 0.35f, 0.9f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 200;

            var emission = ps.emission;
            emission.rateOverTime = 28f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = 0.22f * size;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var color = ps.colorOverLifetime;
            color.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.85f, 0.5f), 0f), new GradientColorKey(new Color(1f, 0.35f, 0.1f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.15f), new GradientAlphaKey(0f, 1f) });
            color.color = g;

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));

            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = ParticleMat("M_Winter_FX_Fire", Color.white, true);

            if (withLight)
                PointLight(go.transform, "Fire Light", new Vector3(0, 0.5f, 0), new Color(1f, 0.6f, 0.28f), 5f + 3f * size, 2f)
                    .gameObject.AddComponent<FlickerLight>();
        }

        static void Smoke(Transform parent, Vector3 localPosition)
        {
            GameObject go = new GameObject("Chimney Smoke");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startColor = new Color(0.75f, 0.76f, 0.8f, 1f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 60;

            var emission = ps.emission;
            emission.rateOverTime = 5f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 8f;
            shape.radius = 0.2f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(0.3f);
            velocity.y = new ParticleSystem.MinMaxCurve(0f);
            velocity.z = new ParticleSystem.MinMaxCurve(0.12f);

            var color = ps.colorOverLifetime;
            color.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.35f, 0.2f), new GradientAlphaKey(0f, 1f) });
            color.color = g;

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 3f));

            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = ParticleMat("M_Winter_FX_Smoke", Color.white, false);
        }

        static Light PointLight(Transform parent, string name, Vector3 localPosition, Color color, float range, float intensity)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            Light light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            return light;
        }

        // ---------- Диалоги ----------

        static void BuildVillageDialogue(Transform parent, YarnProject project)
        {
            GameObject go = new GameObject("Village Dialogue");
            go.transform.SetParent(parent, false);

            SeraphimaDialoguePresenter presenter = go.AddComponent<SeraphimaDialoguePresenter>();
            presenter.showChoices = true;
            presenter.centered = true;
            presenter.position = new Vector2(0f, 70f);
            presenter.nameFont = AssetDatabase.LoadAssetAtPath<Font>(VillageFontsRoot + "EBGaramond-Bold.ttf");
            presenter.textFont = AssetDatabase.LoadAssetAtPath<Font>(VillageFontsRoot + "EBGaramond-SemiBold.ttf");
            presenter.sortingOrder = 60;
            presenter.portraits = VillageAccents.Select(a => Portrait(a.Key, a.Value)).ToList();
            EditorUtility.SetDirty(presenter);

            VillageBarks barks = go.AddComponent<VillageBarks>();
            barks.nameFont = presenter.nameFont;
            barks.textFont = presenter.textFont;

            DialogueRunner runner = go.AddComponent<DialogueRunner>();
            var so = new SerializedObject(runner);
            so.FindProperty("yarnProject").objectReferenceValue = project;
            SerializedProperty auto = so.FindProperty("autoStart");
            if (auto != null)
                auto.boolValue = false;
            SerializedProperty presenters = so.FindProperty("dialoguePresenters");
            presenters.arraySize = 1;
            presenters.GetArrayElementAtIndex(0).objectReferenceValue = presenter;
            so.ApplyModifiedPropertiesWithoutUndo();

            VillageDialogue village = go.AddComponent<VillageDialogue>();
            village.runner = runner;
        }

        static SeraphimaDialoguePresenter.CharacterPortrait Portrait(string name, Color accent)
        {
            return new SeraphimaDialoguePresenter.CharacterPortrait { characterName = name, accent = accent };
        }

        // ---------- Жители ----------

        static void BuildVillagers(VillageMaterials m)
        {
            RuntimeAnimatorController controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
            Transform root = new GameObject("Villagers").transform;

            GameObject guard = Villager(root, controller, "Стражник Бран", "Guard", "Guard", new Vector3(3.6f, 0, -33f), -30f, 1f,
                new Color(0.45f, 0.48f, 0.55f));
            Hat(guard, PrimitiveType.Sphere, new Vector3(0.36f, 0.24f, 0.36f), 0.06f, m.iron);
            Prop(guard, PrimitiveType.Cylinder, "Spear", new Vector3(0.45f, 1.2f, 0.15f), new Vector3(0.05f, 1.2f, 0.05f), m.darkWood);
            Prop(guard, PrimitiveType.Sphere, "Spear Tip", new Vector3(0.45f, 2.42f, 0.15f), new Vector3(0.08f, 0.22f, 0.08f), m.stone);

            GameObject merchant = Villager(root, controller, "Купец Савва", "Merchant", "Merchant", new Vector3(-7.6f, 0, -4.5f), 90f, 1f,
                new Color(0.25f, 0.35f, 0.6f));
            Hat(merchant, PrimitiveType.Cylinder, new Vector3(0.32f, 0.12f, 0.32f), 0.08f, m.fur);

            GameObject farmer = Villager(root, controller, "Фермер Микула", "Farmer", "Farmer", new Vector3(17.6f, 0, -10f), -90f, 1f,
                new Color(0.5f, 0.42f, 0.3f));
            Hat(farmer, PrimitiveType.Cylinder, new Vector3(0.34f, 0.13f, 0.34f), 0.06f, m.fur);
            Prop(farmer, PrimitiveType.Cylinder, "Pitchfork", new Vector3(-0.45f, 0.9f, 0.1f), new Vector3(0.04f, 0.9f, 0.04f), m.wood);

            GameObject girl = Villager(root, controller, "Мила", "Kids", "Girl", new Vector3(-12.4f, 0, -11.6f), 120f, 0.62f, new Color(0.85f, 0.45f, 0.55f));
            Hat(girl, PrimitiveType.Sphere, new Vector3(0.3f, 0.2f, 0.3f), 0.02f, m.carpet);
            GameObject boy = Villager(root, controller, "Тим", "Kids", "Boy", new Vector3(-11.2f, 0, -12.3f), 150f, 0.66f, new Color(0.35f, 0.6f, 0.35f));
            Hat(boy, PrimitiveType.Sphere, new Vector3(0.3f, 0.2f, 0.3f), 0.02f, m.cloth);

            GameObject queen = Villager(root, controller, "Королева", "Queen", "Queen", new Vector3(0f, 0.5f, 25.6f), 180f, 1.02f,
                new Color(0.55f, 0.1f, 0.16f));
            Hat(queen, PrimitiveType.Cylinder, new Vector3(0.22f, 0.07f, 0.22f), 0.1f, m.gold);

            GameObject sister = Villager(root, controller, "Сестра", "Sister", "Sister", new Vector3(-6f, 0f, 20.5f), 60f, 0.96f,
                new Color(0.8f, 0.82f, 0.9f));
            Hat(sister, PrimitiveType.Cylinder, new Vector3(0.2f, 0.02f, 0.2f), 0.06f, m.stone);

            GameObject mentor = Villager(root, controller, "Наставник Ольгерд", "Mentor", "Mentor", new Vector3(17.5f, 0, 19f), 225f, 1.05f,
                new Color(0.3f, 0.3f, 0.32f));
            Prop(mentor, PrimitiveType.Cube, "Sheathed Sword", new Vector3(-0.22f, 0.85f, -0.05f), new Vector3(0.06f, 0.9f, 0.1f), m.darkWood);
        }

        static GameObject Villager(Transform parent, RuntimeAnimatorController controller, string displayName, string node, string materialKey,
            Vector3 position, float yaw, float scale, Color clothes, string barksPath = VillageBarksPath, string barkAudioFolder = VillageBarkAudioFolder)
        {
            GameObject npc = new GameObject("NPC " + displayName);
            npc.transform.SetParent(parent, false);
            npc.transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            npc.tag = "Interactable";

            // Твёрдое тело (Эйден не проходит насквозь) и зона разговора
            CapsuleCollider body = npc.AddComponent<CapsuleCollider>();
            body.center = new Vector3(0, 0.9f * scale, 0);
            body.height = 1.8f * scale;
            body.radius = 0.3f;
            SphereCollider talkZone = npc.AddComponent<SphereCollider>();
            talkZone.isTrigger = true;
            talkZone.center = new Vector3(0, 1f, 0);
            talkZone.radius = 1.4f;

            GameObject model = AddModel(npc, controller);
            model.transform.localScale = Vector3.one * scale;
            Material material = GetOrCreateMaterial("M_NPC_" + materialKey, clothes);
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
                r.sharedMaterials = Enumerable.Repeat(material, r.sharedMaterials.Length).ToArray();

            VillagerInteractable villager = npc.AddComponent<VillagerInteractable>();
            villager.dialogueNode = node;
            villager.displayName = displayName;
            villager.radius = 1.4f;
            SetupBarks(villager, materialKey.ToLowerInvariant(), barksPath, barkAudioFolder);
            return npc;
        }

        // Фразы из VillageBarks.json и, если сгенерированы, голоса: Audio/Barks/<key>_before_<n>.wav, <key>_after_<n>.wav
        static void SetupBarks(VillagerInteractable villager, string key, string barksPath, string audioFolder)
        {
            if (!barkFiles.TryGetValue(barksPath, out BarkFile file) && File.Exists(barksPath))
                barkFiles[barksPath] = file = JsonUtility.FromJson<BarkFile>(File.ReadAllText(barksPath));
            BarkNpc data = file?.npcs?.FirstOrDefault(n => n.key == key);
            if (data == null)
            {
                Debug.LogWarning("[Village] Нет реплик на ходу для " + key);
                return;
            }

            villager.barks = data.before ?? new string[0];
            villager.barksAfterTalk = data.after ?? new string[0];
            villager.barkClips = villager.barks.Select((_, i) => LoadBarkClip(audioFolder, key, "before", i)).ToArray();
            villager.barkAfterTalkClips = villager.barksAfterTalk.Select((_, i) => LoadBarkClip(audioFolder, key, "after", i)).ToArray();
            villager.talkedVariable = data.talkedVariable;
            if (VillageAccents.TryGetValue(villager.displayName, out Color accent))
                villager.barkColor = accent;
        }

        static AudioClip LoadBarkClip(string folder, string key, string set, int index)
        {
            return AssetDatabase.LoadAssetAtPath<AudioClip>($"{folder}/{key}_{set}_{index + 1}.wav");
        }

        // Головной убор: крепится к кости головы, чтобы двигаться вместе с ней
        static void Hat(GameObject npc, PrimitiveType type, Vector3 size, float lift, Material material)
        {
            Transform head = npc.GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(t => t.name.ToLowerInvariant() == "head" || t.name.ToLowerInvariant().EndsWith("head"));
            if (head == null)
            {
                Debug.LogWarning("[Village] Не найдена кость головы у " + npc.name);
                return;
            }

            GameObject hat = GameObject.CreatePrimitive(type);
            hat.name = "Hat";
            Object.DestroyImmediate(hat.GetComponent<Collider>());
            hat.GetComponent<Renderer>().sharedMaterial = material;
            float scale = npc.GetComponentInChildren<Animator>().transform.lossyScale.y;
            hat.transform.position = head.position + Vector3.up * (0.14f * scale + lift * scale);
            hat.transform.rotation = Quaternion.identity;
            hat.transform.localScale = size * scale;
            hat.transform.SetParent(head, true);
        }

        static void Prop(GameObject npc, PrimitiveType type, string name, Vector3 localPosition, Vector3 size, Material material)
        {
            GameObject prop = GameObject.CreatePrimitive(type);
            prop.name = name;
            Object.DestroyImmediate(prop.GetComponent<Collider>());
            prop.GetComponent<Renderer>().sharedMaterial = material;
            prop.transform.SetParent(npc.transform, false);
            prop.transform.localPosition = localPosition;
            prop.transform.localScale = size;
        }

        // ---------- Помощники ----------

        static float Rnd(float min, float max) => min + (float)villageRng.NextDouble() * (max - min);

        static Transform Group(Transform parent, string name)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        static GameObject Prim(Transform parent, PrimitiveType type, string name, Vector3 position, Vector3 scale, Quaternion rotation, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.layer = EnvironmentLayer;
            go.isStatic = true;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        // Декор без коллайдера (сугробы, снежные шапки, мелочи)
        static GameObject Deco(Transform parent, PrimitiveType type, string name, Vector3 position, Vector3 scale, Quaternion rotation, Material material)
        {
            GameObject go = Prim(parent, type, name, position, scale, rotation, material);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        static GameObject DecoBlock(Transform parent, string name, Vector3 position, Vector3 scale, Quaternion rotation, Material material)
        {
            return Deco(parent, PrimitiveType.Cube, name, position, scale, rotation, material);
        }

        // Конус (основание в точке опоры, вершина — вверх на scale.y): ели, горы, острия частокола, сосульки
        static GameObject Cone(Transform parent, string name, Vector3 basePosition, Vector3 scale, Quaternion rotation, Material material)
        {
            GameObject go = new GameObject(name);
            go.layer = EnvironmentLayer;
            go.isStatic = true;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = basePosition;
            go.transform.localRotation = rotation;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = ConeMesh();
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        // Гранёный конус: диаметр 1, высота 1, основание на y = 0. Сохраняется ассетом, чтобы сцена на него ссылалась.
        static Mesh ConeMesh()
        {
            if (villageCone != null)
                return villageCone;
            villageCone = AssetDatabase.LoadAssetAtPath<Mesh>(VillageConeMeshPath);
            if (villageCone != null)
                return villageCone;

            const int sides = 10;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            Vector3 tip = new Vector3(0f, 1f, 0f);
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 b0 = new Vector3(Mathf.Cos(a0) * 0.5f, 0f, Mathf.Sin(a0) * 0.5f);
                Vector3 b1 = new Vector3(Mathf.Cos(a1) * 0.5f, 0f, Mathf.Sin(a1) * 0.5f);
                int k = vertices.Count;
                vertices.Add(b0); vertices.Add(tip); vertices.Add(b1);
                triangles.Add(k); triangles.Add(k + 1); triangles.Add(k + 2);
                k = vertices.Count;
                vertices.Add(Vector3.zero); vertices.Add(b0); vertices.Add(b1);
                triangles.Add(k); triangles.Add(k + 1); triangles.Add(k + 2);
            }

            Mesh mesh = new Mesh { name = "Village_Cone" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            EnsureFolder(VillageMeshesFolder);
            AssetDatabase.CreateAsset(mesh, VillageConeMeshPath);
            villageCone = mesh;
            return mesh;
        }

        // Материал URP Lit; цвет и гладкость обновляются при каждой сборке
        static Material WinterMat(string name, Color color, float smoothness, Color emission = default)
        {
            Material material = GetOrCreateMaterial(name, color);
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            if (emission.maxColorComponent > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emission);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        // Полупрозрачный материал частиц (URP Particles/Unlit) с мягкой круглой текстурой
        static Material ParticleMat(string name, Color color, bool additive)
        {
            EnsureFolder(MaterialsFolder);
            string path = $"{MaterialsFolder}/{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (shader == null)
                    shader = Shader.Find("Sprites/Default");
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            Texture2D soft = AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd");
            if (soft != null)
                material.SetTexture("_BaseMap", soft);
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", additive ? 2f : 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            return material;
        }

        // В конец списка сцен (TestLocation остаётся первой)
        static void AppendSceneToBuildSettings(string path)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(s => s.path == path))
                return;
            scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
