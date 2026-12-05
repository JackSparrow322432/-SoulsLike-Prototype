using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Yarn.Unity;

namespace SG
{
    // Отдельный уровень «Деревня»: тот же Эйден (Player.prefab, Camera Holder, HUD), жители с диалогами
    // и выбором ответа. Разговоры — Gameplay/Village/Dialogue/Village.yarn.
    //   Tools ▸ SoulsLike ▸ Build Village — пересоздаёт сцену Assets/_Project/Scenes/Village.unity
    // Карта (север — +Z): ворота со стражником на юге, площадь с колодцем и лавкой купца в центре,
    // поле фермера на востоке, дома и дети на западе, двор замка с троном Королевы на севере,
    // ристалище наставника на северо-востоке.
    public static partial class PlayerSetupBuilder
    {
        const string VillageScenePath = "Assets/_Project/Scenes/Village.unity";
        const string VillageYarnProjectPath = "Assets/_Project/Gameplay/Village/Dialogue/Village.yarnproject";
        const string VillageFontsRoot = "Assets/_ThirdParty/Fonts/EBGaramond/";

        static readonly Vector3 VillagePlayerStart = new Vector3(0f, 0f, -28f);

        class VillageMaterials
        {
            public Material grass, dirt, wood, darkWood, roof, stone, field, hay, leaves, trunk, gold, carpet, sand, cloth, water, window;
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

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            GameObject defaultCamera = GameObject.Find("Main Camera");
            if (defaultCamera != null)
                Object.DestroyImmediate(defaultCamera);
            SetupVillageLighting();

            VillageMaterials m = CreateVillageMaterials();
            GameObject environment = new GameObject("Environment");
            Transform env = environment.transform;

            BuildGroundAndRoads(env, m);
            BuildWalls(env, m);
            BuildSquare(env, m);
            BuildHouses(env, m);
            BuildFarm(env, m);
            BuildCastleYard(env, m);
            BuildTrainingGround(env, m);
            BuildTrees(env, m);

            GameObject player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            player.transform.SetPositionAndRotation(VillagePlayerStart, Quaternion.identity);
            PrefabUtility.InstantiatePrefab(cameraPrefab);

            GameObject systems = new GameObject("Village Systems");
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

        // ---------- Свет ----------

        static void SetupVillageLighting()
        {
            Light sun = Object.FindFirstObjectByType<Light>();
            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
                sun.color = new Color(1f, 0.93f, 0.8f);
                sun.intensity = 1.3f;
                sun.shadows = LightShadows.Soft;
            }

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.72f, 0.76f, 0.8f);
            RenderSettings.fogDensity = 0.012f;
        }

        static VillageMaterials CreateVillageMaterials()
        {
            return new VillageMaterials
            {
                grass = GetOrCreateMaterial("M_Village_Grass", new Color(0.33f, 0.45f, 0.22f)),
                dirt = GetOrCreateMaterial("M_Village_Dirt", new Color(0.45f, 0.36f, 0.25f)),
                wood = GetOrCreateMaterial("M_Village_Wood", new Color(0.55f, 0.4f, 0.26f)),
                darkWood = GetOrCreateMaterial("M_Village_DarkWood", new Color(0.3f, 0.21f, 0.14f)),
                roof = GetOrCreateMaterial("M_Village_Roof", new Color(0.52f, 0.2f, 0.14f)),
                stone = GetOrCreateMaterial("M_Village_Stone", new Color(0.6f, 0.58f, 0.55f)),
                field = GetOrCreateMaterial("M_Village_Field", new Color(0.36f, 0.27f, 0.17f)),
                hay = GetOrCreateMaterial("M_Village_Hay", new Color(0.85f, 0.72f, 0.38f)),
                leaves = GetOrCreateMaterial("M_Village_Leaves", new Color(0.2f, 0.38f, 0.17f)),
                trunk = GetOrCreateMaterial("M_Village_Trunk", new Color(0.35f, 0.25f, 0.17f)),
                gold = GetOrCreateMaterial("M_Village_Gold", new Color(0.95f, 0.75f, 0.25f)),
                carpet = GetOrCreateMaterial("M_Village_Carpet", new Color(0.55f, 0.08f, 0.1f)),
                sand = GetOrCreateMaterial("M_Village_Sand", new Color(0.78f, 0.7f, 0.52f)),
                cloth = GetOrCreateMaterial("M_Village_Cloth", new Color(0.25f, 0.4f, 0.65f)),
                water = GetOrCreateMaterial("M_Village_Water", new Color(0.15f, 0.3f, 0.4f)),
                window = GetOrCreateMaterial("M_Village_Window", new Color(0.12f, 0.1f, 0.08f)),
            };
        }

        // ---------- Геометрия ----------

        static void BuildGroundAndRoads(Transform env, VillageMaterials m)
        {
            CreateBlock(env, "Ground", new Vector3(0, -0.5f, 0), new Vector3(100, 1, 100), Quaternion.identity, m.grass);
            Transform roads = Group(env, "Roads");
            // Дороги чуть выше травы: от ворот к замку и с запада на восток
            CreateBlock(roads, "Road North-South", new Vector3(0, 0.005f, -9f), new Vector3(4, 0.01f, 58), Quaternion.identity, m.dirt);
            CreateBlock(roads, "Road West-East", new Vector3(0, 0.006f, 0), new Vector3(62, 0.01f, 4), Quaternion.identity, m.dirt);
            CreateBlock(roads, "Path To Training", new Vector3(10f, 0.007f, 14f), new Vector3(3, 0.01f, 26), Quaternion.Euler(0, 45, 0), m.dirt);
        }

        static void BuildWalls(Transform env, VillageMaterials m)
        {
            Transform walls = Group(env, "Palisade");
            const float h = 3.5f, size = 84f, half = size / 2f;
            CreateBlock(walls, "Wall North", new Vector3(0, h / 2, half), new Vector3(size, h, 0.8f), Quaternion.identity, m.darkWood);
            CreateBlock(walls, "Wall West", new Vector3(-half, h / 2, 0), new Vector3(0.8f, h, size), Quaternion.identity, m.darkWood);
            CreateBlock(walls, "Wall East", new Vector3(half, h / 2, 0), new Vector3(0.8f, h, size), Quaternion.identity, m.darkWood);
            // Юг — с проёмом ворот (закрыты брусом: «ворота закрыты по приказу Королевы»)
            float gateHalf = 3f, sideLen = half - gateHalf;
            CreateBlock(walls, "Wall South West", new Vector3(-(gateHalf + sideLen / 2), h / 2, -half), new Vector3(sideLen, h, 0.8f), Quaternion.identity, m.darkWood);
            CreateBlock(walls, "Wall South East", new Vector3(gateHalf + sideLen / 2, h / 2, -half), new Vector3(sideLen, h, 0.8f), Quaternion.identity, m.darkWood);
            CreateBlock(walls, "Gate Tower West", new Vector3(-gateHalf - 1f, 2.75f, -half), new Vector3(2f, 5.5f, 2f), Quaternion.identity, m.stone);
            CreateBlock(walls, "Gate Tower East", new Vector3(gateHalf + 1f, 2.75f, -half), new Vector3(2f, 5.5f, 2f), Quaternion.identity, m.stone);
            CreateBlock(walls, "Gate", new Vector3(0, 1.75f, -half), new Vector3(gateHalf * 2, 3.5f, 0.4f), Quaternion.identity, m.wood);
            CreateBlock(walls, "Gate Bar", new Vector3(0, 1.8f, -half + 0.35f), new Vector3(gateHalf * 2 + 0.6f, 0.35f, 0.3f), Quaternion.identity, m.darkWood);
        }

        static void BuildSquare(Transform env, VillageMaterials m)
        {
            Transform square = Group(env, "Market Square");
            CreateBlock(square, "Square", new Vector3(0, 0.008f, 0), new Vector3(14, 0.01f, 14), Quaternion.identity, m.stone);

            // Колодец
            Prim(square, PrimitiveType.Cylinder, "Well", new Vector3(3.5f, 0.45f, 3.5f), new Vector3(2.2f, 0.45f, 2.2f), Quaternion.identity, m.stone);
            Prim(square, PrimitiveType.Cylinder, "Well Water", new Vector3(3.5f, 0.91f, 3.5f), new Vector3(1.7f, 0.01f, 1.7f), Quaternion.identity, m.water);
            CreateBlock(square, "Well Post A", new Vector3(2.6f, 1.6f, 3.5f), new Vector3(0.2f, 1.5f, 0.2f), Quaternion.identity, m.wood);
            CreateBlock(square, "Well Post B", new Vector3(4.4f, 1.6f, 3.5f), new Vector3(0.2f, 1.5f, 0.2f), Quaternion.identity, m.wood);
            CreateBlock(square, "Well Roof", new Vector3(3.5f, 2.45f, 3.5f), new Vector3(2.6f, 0.9f, 0.9f), Quaternion.Euler(45, 0, 0), m.roof);

            // Лавка купца: прилавок, навес, товары
            Transform stall = Group(square, "Merchant Stall");
            stall.localPosition = new Vector3(-6.5f, 0, -4.5f);
            stall.localRotation = Quaternion.Euler(0, 90, 0);
            CreateBlock(stall, "Counter", new Vector3(0, 0.5f, 0), new Vector3(3.2f, 1f, 0.8f), Quaternion.identity, m.wood);
            CreateBlock(stall, "Post L", new Vector3(-1.5f, 1.3f, -1.4f), new Vector3(0.15f, 2.6f, 0.15f), Quaternion.identity, m.darkWood);
            CreateBlock(stall, "Post R", new Vector3(1.5f, 1.3f, -1.4f), new Vector3(0.15f, 2.6f, 0.15f), Quaternion.identity, m.darkWood);
            CreateBlock(stall, "Post L Front", new Vector3(-1.5f, 1.1f, 0.4f), new Vector3(0.15f, 2.2f, 0.15f), Quaternion.identity, m.darkWood);
            CreateBlock(stall, "Post R Front", new Vector3(1.5f, 1.1f, 0.4f), new Vector3(0.15f, 2.2f, 0.15f), Quaternion.identity, m.darkWood);
            CreateBlock(stall, "Awning", new Vector3(0, 2.45f, -0.5f), new Vector3(3.6f, 0.08f, 2.3f), Quaternion.Euler(-12, 0, 0), m.cloth);
            for (int i = 0; i < 4; i++)
                Prim(stall, PrimitiveType.Sphere, "Goods " + (i + 1), new Vector3(-1.1f + i * 0.7f, 1.12f, 0.05f), Vector3.one * 0.25f, Quaternion.identity, i % 2 == 0 ? m.gold : m.hay);
            Prim(stall, PrimitiveType.Cylinder, "Barrel", new Vector3(2.2f, 0.5f, -0.6f), new Vector3(0.7f, 0.5f, 0.7f), Quaternion.identity, m.wood);
            Prim(stall, PrimitiveType.Cylinder, "Barrel 2", new Vector3(-2.2f, 0.5f, -0.9f), new Vector3(0.7f, 0.5f, 0.7f), Quaternion.identity, m.wood);
        }

        static void BuildHouses(Transform env, VillageMaterials m)
        {
            Transform houses = Group(env, "Houses");
            House(houses, "House 1", new Vector3(-16, 0, -20), 90, new Vector3(6, 3, 5), m);
            House(houses, "House 2", new Vector3(-18, 0, -6), 90, new Vector3(5, 3, 5), m);
            House(houses, "House 3", new Vector3(-17, 0, 8), 90, new Vector3(7, 3.2f, 5), m);
            House(houses, "House 4", new Vector3(-6, 0, 12), 180, new Vector3(5, 3, 4.5f), m);
            House(houses, "House 5", new Vector3(10, 0, -20), -90, new Vector3(6, 3, 5), m);
            House(houses, "House 6", new Vector3(-28, 0, -24), 45, new Vector3(5, 2.8f, 4), m);
            House(houses, "Farmhouse", new Vector3(30, 0, 6), 180, new Vector3(7, 3.4f, 6), m);

            // Детская «крепость» из ящиков у дома
            Transform play = Group(houses, "Kids Fort");
            play.localPosition = new Vector3(-11f, 0, -13.5f);
            CreateBlock(play, "Crate 1", new Vector3(0, 0.35f, 0), Vector3.one * 0.7f, Quaternion.Euler(0, 12, 0), m.wood);
            CreateBlock(play, "Crate 2", new Vector3(0.8f, 0.35f, 0.2f), Vector3.one * 0.7f, Quaternion.Euler(0, -8, 0), m.wood);
            CreateBlock(play, "Crate 3", new Vector3(0.4f, 1.05f, 0.1f), Vector3.one * 0.7f, Quaternion.Euler(0, 30, 0), m.wood);
            CreateBlock(play, "Wooden Sword", new Vector3(-0.8f, 0.05f, 0.6f), new Vector3(0.08f, 0.05f, 0.9f), Quaternion.Euler(0, 40, 0), m.wood);
        }

        static void House(Transform parent, string name, Vector3 position, float yaw, Vector3 size, VillageMaterials m)
        {
            Transform house = Group(parent, name);
            house.localPosition = position;
            house.localRotation = Quaternion.Euler(0, yaw, 0);
            // Стены; фасад (дверь) смотрит в +Z дома
            CreateBlock(house, "Walls", new Vector3(0, size.y / 2, 0), size, Quaternion.identity, m.wood);
            // Двускатная крыша: куб, повёрнутый на 45° по X — над стенами торчит треугольник
            float r = size.z / 1.414f + 0.35f;
            CreateBlock(house, "Roof", new Vector3(0, size.y, 0), new Vector3(size.x + 0.6f, r, r), Quaternion.Euler(45, 0, 0), m.roof);
            CreateBlock(house, "Door", new Vector3(0, 1f, size.z / 2 + 0.03f), new Vector3(1.1f, 2f, 0.1f), Quaternion.identity, m.darkWood);
            CreateBlock(house, "Window L", new Vector3(-size.x / 3.2f, 1.7f, size.z / 2 + 0.03f), new Vector3(0.8f, 0.7f, 0.08f), Quaternion.identity, m.window);
            CreateBlock(house, "Window R", new Vector3(size.x / 3.2f, 1.7f, size.z / 2 + 0.03f), new Vector3(0.8f, 0.7f, 0.08f), Quaternion.identity, m.window);
            CreateBlock(house, "Chimney", new Vector3(size.x / 3f, size.y + size.z / 2.6f, -size.z / 5f), new Vector3(0.6f, 1.6f, 0.6f), Quaternion.identity, m.stone);
        }

        static void BuildFarm(Transform env, VillageMaterials m)
        {
            Transform farm = Group(env, "Farm");
            // Поле: грядки
            for (int i = 0; i < 7; i++)
                CreateBlock(farm, "Furrow " + (i + 1), new Vector3(26f, 0.12f, -16f + i * 1.6f), new Vector3(12f, 0.25f, 0.9f), Quaternion.identity, m.field);
            // Ограда вокруг поля, проход со стороны дороги
            for (int i = 0; i <= 8; i++)
            {
                float z = -17.5f + i * 1.6f;
                CreateBlock(farm, "Fence Post W " + i, new Vector3(19.4f, 0.6f, z), new Vector3(0.15f, 1.2f, 0.15f), Quaternion.identity, m.darkWood);
            }
            CreateBlock(farm, "Fence Rail W (south)", new Vector3(19.4f, 0.8f, -15.1f), new Vector3(0.08f, 0.1f, 4.8f), Quaternion.identity, m.wood);
            CreateBlock(farm, "Fence Rail W (north)", new Vector3(19.4f, 0.8f, -6.3f), new Vector3(0.08f, 0.1f, 4.8f), Quaternion.identity, m.wood);
            CreateBlock(farm, "Fence Rail S", new Vector3(26f, 0.8f, -17.5f), new Vector3(13.2f, 0.1f, 0.08f), Quaternion.identity, m.wood);
            CreateBlock(farm, "Fence Rail N", new Vector3(26f, 0.8f, -3.9f), new Vector3(13.2f, 0.1f, 0.08f), Quaternion.identity, m.wood);
            // Стога и пугало
            Prim(farm, PrimitiveType.Cylinder, "Haystack 1", new Vector3(17f, 0.6f, -3.5f), new Vector3(1.6f, 0.6f, 1.6f), Quaternion.identity, m.hay);
            Prim(farm, PrimitiveType.Sphere, "Haystack 1 Top", new Vector3(17f, 1.2f, -3.5f), new Vector3(1.6f, 1f, 1.6f), Quaternion.identity, m.hay);
            Prim(farm, PrimitiveType.Cylinder, "Haystack 2", new Vector3(33f, 0.6f, -2f), new Vector3(1.8f, 0.6f, 1.8f), Quaternion.identity, m.hay);
            Prim(farm, PrimitiveType.Sphere, "Haystack 2 Top", new Vector3(33f, 1.2f, -2f), new Vector3(1.8f, 1.1f, 1.8f), Quaternion.identity, m.hay);
            CreateBlock(farm, "Scarecrow Pole", new Vector3(27f, 1.1f, -10f), new Vector3(0.12f, 2.2f, 0.12f), Quaternion.identity, m.darkWood);
            CreateBlock(farm, "Scarecrow Arms", new Vector3(27f, 1.7f, -10f), new Vector3(1.4f, 0.1f, 0.1f), Quaternion.identity, m.darkWood);
            Prim(farm, PrimitiveType.Sphere, "Scarecrow Head", new Vector3(27f, 2.35f, -10f), Vector3.one * 0.45f, Quaternion.identity, m.hay);
            // Пустой загон для овец (волки!)
            CreateBlock(farm, "Pen W", new Vector3(24f, 0.5f, 10f), new Vector3(0.12f, 1f, 5f), Quaternion.identity, m.wood);
            CreateBlock(farm, "Pen E", new Vector3(29f, 0.5f, 10f), new Vector3(0.12f, 1f, 5f), Quaternion.identity, m.wood);
            CreateBlock(farm, "Pen N", new Vector3(26.5f, 0.5f, 12.5f), new Vector3(5f, 1f, 0.12f), Quaternion.identity, m.wood);
        }

        static void BuildCastleYard(Transform env, VillageMaterials m)
        {
            Transform yard = Group(env, "Castle Yard");
            CreateBlock(yard, "Yard Floor", new Vector3(0, 0.009f, 27f), new Vector3(22, 0.01f, 14), Quaternion.identity, m.stone);
            CreateBlock(yard, "Keep", new Vector3(0, 7f, 38f), new Vector3(24, 14, 6), Quaternion.identity, m.stone);
            CreateBlock(yard, "Tower West", new Vector3(-13.5f, 8.5f, 37f), new Vector3(5, 17, 5), Quaternion.identity, m.stone);
            CreateBlock(yard, "Tower East", new Vector3(13.5f, 8.5f, 37f), new Vector3(5, 17, 5), Quaternion.identity, m.stone);
            CreateBlock(yard, "Keep Door", new Vector3(0, 2.2f, 34.97f), new Vector3(3.2f, 4.4f, 0.1f), Quaternion.identity, m.darkWood);
            CreateBlock(yard, "Banner West", new Vector3(-6f, 7f, 34.95f), new Vector3(2f, 5f, 0.06f), Quaternion.identity, m.carpet);
            CreateBlock(yard, "Banner East", new Vector3(6f, 7f, 34.95f), new Vector3(2f, 5f, 0.06f), Quaternion.identity, m.carpet);

            // Ковёр от площади к трону, ступень и помост
            CreateBlock(yard, "Carpet", new Vector3(0, 0.012f, 15f), new Vector3(2.2f, 0.01f, 14f), Quaternion.identity, m.carpet);
            CreateBlock(yard, "Dais Step", new Vector3(0, 0.125f, 22.4f), new Vector3(8f, 0.25f, 0.8f), Quaternion.identity, m.stone);
            CreateBlock(yard, "Dais", new Vector3(0, 0.25f, 26f), new Vector3(8f, 0.5f, 6.4f), Quaternion.identity, m.stone);
            CreateBlock(yard, "Dais Carpet", new Vector3(0, 0.505f, 25f), new Vector3(2.2f, 0.01f, 4.4f), Quaternion.identity, m.carpet);
            // Трон
            Transform throne = Group(yard, "Throne");
            throne.localPosition = new Vector3(0, 0.5f, 27.6f);
            CreateBlock(throne, "Seat", new Vector3(0, 0.45f, 0), new Vector3(1.4f, 0.9f, 1.2f), Quaternion.identity, m.darkWood);
            CreateBlock(throne, "Back", new Vector3(0, 1.6f, 0.5f), new Vector3(1.4f, 2.4f, 0.2f), Quaternion.identity, m.darkWood);
            CreateBlock(throne, "Cushion", new Vector3(0, 0.92f, 0), new Vector3(1.2f, 0.06f, 1f), Quaternion.identity, m.carpet);
            Prim(throne, PrimitiveType.Sphere, "Finial L", new Vector3(-0.6f, 2.9f, 0.5f), Vector3.one * 0.25f, Quaternion.identity, m.gold);
            Prim(throne, PrimitiveType.Sphere, "Finial R", new Vector3(0.6f, 2.9f, 0.5f), Vector3.one * 0.25f, Quaternion.identity, m.gold);
            // Жаровни по бокам помоста
            for (int s = -1; s <= 1; s += 2)
            {
                Prim(yard, PrimitiveType.Cylinder, "Brazier " + (s < 0 ? "W" : "E"), new Vector3(s * 3.3f, 1f, 23.5f), new Vector3(0.6f, 0.5f, 0.6f), Quaternion.identity, m.stone);
                GameObject fire = new GameObject("Brazier Light " + (s < 0 ? "W" : "E"));
                fire.transform.SetParent(yard, false);
                fire.transform.localPosition = new Vector3(s * 3.3f, 1.9f, 23.5f);
                Light light = fire.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.6f, 0.25f);
                light.range = 7f;
                light.intensity = 2.5f;
            }
        }

        static void BuildTrainingGround(Transform env, VillageMaterials m)
        {
            Transform ground = Group(env, "Training Ground");
            CreateBlock(ground, "Sand", new Vector3(22f, 0.01f, 22f), new Vector3(14, 0.02f, 12), Quaternion.identity, m.sand);
            for (int i = 0; i < 3; i++)
            {
                Vector3 p = new Vector3(19f + i * 3.5f, 0, 25f);
                CreateBlock(ground, $"Dummy {i + 1} Post", p + new Vector3(0, 0.9f, 0), new Vector3(0.25f, 1.8f, 0.25f), Quaternion.identity, m.darkWood);
                CreateBlock(ground, $"Dummy {i + 1} Arms", p + new Vector3(0, 1.4f, 0), new Vector3(1.2f, 0.15f, 0.15f), Quaternion.identity, m.darkWood);
                Prim(ground, PrimitiveType.Sphere, $"Dummy {i + 1} Head", p + new Vector3(0, 2f, 0), Vector3.one * 0.4f, Quaternion.identity, m.hay);
            }
            // Стойка с оружием
            CreateBlock(ground, "Weapon Rack", new Vector3(27.5f, 0.9f, 19f), new Vector3(0.2f, 1.8f, 2.6f), Quaternion.identity, m.wood);
            for (int i = 0; i < 3; i++)
                CreateBlock(ground, "Rack Sword " + (i + 1), new Vector3(27.3f, 1f, 18.2f + i * 0.8f), new Vector3(0.05f, 1.6f, 0.12f), Quaternion.Euler(0, 0, 8), m.stone);
        }

        static void BuildTrees(Transform env, VillageMaterials m)
        {
            Transform trees = Group(env, "Trees");
            Vector3[] spots =
            {
                new Vector3(-36, 0, -36), new Vector3(-30, 0, -14), new Vector3(-35, 0, 6), new Vector3(-33, 0, 24),
                new Vector3(-24, 0, 34), new Vector3(-26, 0, 14), new Vector3(36, 0, -34), new Vector3(36, 0, -12),
                new Vector3(37, 0, 18), new Vector3(34, 0, 34), new Vector3(-8, 0, -34), new Vector3(9, 0, -33),
                new Vector3(-22, 0, -32), new Vector3(20, 0, -30), new Vector3(-12, 0, 24), new Vector3(14, 0, 4),
            };
            for (int i = 0; i < spots.Length; i++)
            {
                float s = 0.85f + (i * 37 % 10) / 20f;
                Prim(trees, PrimitiveType.Cylinder, $"Tree {i + 1} Trunk", spots[i] + new Vector3(0, 1.6f * s, 0), new Vector3(0.45f, 1.6f, 0.45f) * s, Quaternion.identity, m.trunk);
                Prim(trees, PrimitiveType.Sphere, $"Tree {i + 1} Crown", spots[i] + new Vector3(0, 4.2f * s, 0), new Vector3(3.4f, 3f, 3.4f) * s, Quaternion.identity, m.leaves);
            }
        }

        // ---------- Диалоги ----------

        static void BuildVillageDialogue(Transform parent, YarnProject project)
        {
            GameObject go = new GameObject("Village Dialogue");
            go.transform.SetParent(parent, false);

            SeraphimaDialoguePresenter presenter = go.AddComponent<SeraphimaDialoguePresenter>();
            presenter.showChoices = true;
            presenter.nameFont = AssetDatabase.LoadAssetAtPath<Font>(VillageFontsRoot + "EBGaramond-Bold.ttf");
            presenter.textFont = AssetDatabase.LoadAssetAtPath<Font>(VillageFontsRoot + "EBGaramond-SemiBold.ttf");
            presenter.sortingOrder = 60;
            presenter.portraits = new List<SeraphimaDialoguePresenter.CharacterPortrait>
            {
                Portrait("Эйден", new Color(0.78f, 0.16f, 0.16f)),
                Portrait("Фермер Микула", new Color(0.62f, 0.5f, 0.3f)),
                Portrait("Стражник Бран", new Color(0.55f, 0.6f, 0.68f)),
                Portrait("Купец Савва", new Color(0.35f, 0.55f, 0.85f)),
                Portrait("Мила", new Color(0.95f, 0.6f, 0.7f)),
                Portrait("Тим", new Color(0.5f, 0.8f, 0.45f)),
                Portrait("Королева", new Color(0.95f, 0.78f, 0.3f)),
                Portrait("Сестра", new Color(0.82f, 0.86f, 0.95f)),
                Portrait("Голос договора", new Color(0.45f, 0.2f, 0.65f)),
                Portrait("Наставник Ольгерд", new Color(0.7f, 0.7f, 0.7f)),
            };
            EditorUtility.SetDirty(presenter);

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

            GameObject guard = Villager(root, controller, "Стражник Бран", "Guard", "Guard", new Vector3(3.6f, 0, -31.5f), -30f, 1f,
                new Color(0.45f, 0.48f, 0.55f));
            Hat(guard, PrimitiveType.Sphere, new Vector3(0.36f, 0.24f, 0.36f), 0.06f, m.stone);
            Prop(guard, PrimitiveType.Cylinder, "Spear", new Vector3(0.45f, 1.2f, 0.15f), new Vector3(0.05f, 1.2f, 0.05f), m.darkWood);
            Prop(guard, PrimitiveType.Sphere, "Spear Tip", new Vector3(0.45f, 2.42f, 0.15f), new Vector3(0.08f, 0.22f, 0.08f), m.stone);

            GameObject merchant = Villager(root, controller, "Купец Савва", "Merchant", "Merchant", new Vector3(-7.6f, 0, -4.5f), 90f, 1f,
                new Color(0.25f, 0.35f, 0.6f));
            Hat(merchant, PrimitiveType.Cylinder, new Vector3(0.3f, 0.09f, 0.3f), 0.08f, m.carpet);

            GameObject farmer = Villager(root, controller, "Фермер Микула", "Farmer", "Farmer", new Vector3(17.6f, 0, -10f), -90f, 1f,
                new Color(0.5f, 0.42f, 0.3f));
            Hat(farmer, PrimitiveType.Cylinder, new Vector3(0.55f, 0.03f, 0.55f), 0.06f, m.hay);
            Prop(farmer, PrimitiveType.Cylinder, "Pitchfork", new Vector3(-0.45f, 0.9f, 0.1f), new Vector3(0.04f, 0.9f, 0.04f), m.wood);

            Villager(root, controller, "Мила", "Kids", "Girl", new Vector3(-12.4f, 0, -11.6f), 120f, 0.62f, new Color(0.85f, 0.45f, 0.55f));
            Villager(root, controller, "Тим", "Kids", "Boy", new Vector3(-11.2f, 0, -12.3f), 150f, 0.66f, new Color(0.35f, 0.6f, 0.35f));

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
            Vector3 position, float yaw, float scale, Color clothes)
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
            return npc;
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
