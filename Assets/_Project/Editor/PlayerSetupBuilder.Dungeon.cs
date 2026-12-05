using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Yarn.Unity;

namespace SG
{
    // Отдельный уровень «Пыточная»: подземелье, где хозяйничает Dungeon Master.
    //   Tools ▸ SoulsLike ▸ Build Dungeon — пересоздаёт сцену Assets/_Project/Scenes/Dungeon.unity
    // Эйден входит через дубовую дверь (юг). В центре зала — Dungeon Master у высокого табурета, рычаг у восточной
    // стены, стеллаж с инструментами у западной, цепи под потолком. Решётка на севере поднимается после разговора;
    // дальше коридор прямо до глухой решётки, там налево — лестница наверх, выход в деревню.
    // Разговор — Gameplay/Dungeon/Dialogue/Dungeon.yarn, озвучка — Gameplay/Dungeon/Audio/Voice/<метка #line>.wav.
    public static partial class PlayerSetupBuilder
    {
        const string DungeonScenePath = "Assets/_Project/Scenes/Dungeon.unity";
        const string DungeonYarnProjectPath = "Assets/_Project/Gameplay/Dungeon/Dialogue/Dungeon.yarnproject";
        const string DungeonBarksPath = "Assets/_Project/Gameplay/Dungeon/Dialogue/DungeonBarks.json";
        const string DungeonBarkAudioFolder = "Assets/_Project/Gameplay/Dungeon/Audio/Barks";
        // Своя модель Dungeon Master'а (статичная, без скелета). Если файла нет — гуманоид с костюмом из примитивов
        const string DungeonMasterModelPath = "Assets/_Project/Art/Models/DungeonMaster/DM.fbx";
        const float DungeonMasterHeight = 2.0f;
        const string DungeonVoiceFolder = "Assets/_Project/Gameplay/Dungeon/Audio/Voice";

        static readonly Vector3 DungeonPlayerStart = new Vector3(0f, 0f, -5.2f);
        // Id точек появления: вход из деревни в пыточную и выход из пыточной в деревню
        const string DungeonFromVillageSpawn = "from_village";
        const string VillageFromDungeonSpawn = "from_dungeon";

        const float RoomHalfX = 8f, RoomHalfZ = 7f, RoomHeight = 6f, Wall = 1f;
        const float CorridorHalf = 1.75f, CorridorHeight = 4f, CorridorEndZ = 26f;
        const float SideZ0 = 21.5f, SideZ1 = 25f, SideEndX = -15f;

        class DungeonMaterials
        {
            public Material stone, floor, wood, darkWood, iron, rust, leather, straw, water, skin, rope, coal;
        }

        [MenuItem("Tools/SoulsLike/Build Dungeon")]
        static void BuildDungeon()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            SetupLayers();
            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (playerPrefab == null)
                playerPrefab = BuildPlayerPrefab();
            GameObject cameraPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CameraPrefabPath);
            if (cameraPrefab == null)
            {
                Debug.LogError("[Dungeon] Не найден " + CameraPrefabPath);
                return;
            }

            villageRng = new System.Random(666);
            barkFiles.Clear();
            AssetDatabase.Refresh();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            foreach (string name in new[] { "Main Camera", "Directional Light" })
            {
                GameObject go = GameObject.Find(name);
                if (go != null)
                    Object.DestroyImmediate(go);
            }
            SetupDungeonLighting();

            DungeonMaterials m = CreateDungeonMaterials();
            Transform env = new GameObject("Environment").transform;
            BuildChamber(env, m);
            BuildCorridors(env, m);
            DungeonScene logic = BuildChamberProps(env, m);
            BuildDungeonTorches(env, m);

            GameObject player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            player.transform.SetPositionAndRotation(DungeonPlayerStart, Quaternion.identity);
            // Сюда приводит спуск из деревни: у дубовой двери, лицом к Dungeon Master'у
            SpawnPoint(env, DungeonFromVillageSpawn, DungeonPlayerStart, 0f);
            PrefabUtility.InstantiatePrefab(cameraPrefab);

            // Диалоги: тот же движок, что в деревне (окно по центру, выбор ответа, реплики сбоку)
            Transform systems = new GameObject("Dungeon Systems").transform;
            AssetDatabase.ImportAsset(DungeonYarnProjectPath, ImportAssetOptions.ForceSynchronousImport);
            YarnProject yarnProject = AssetDatabase.LoadAssetAtPath<YarnProject>(DungeonYarnProjectPath);
            if (yarnProject == null || yarnProject.Program == null)
                Debug.LogError("[Dungeon] Dungeon.yarnproject не скомпилирован — проверьте ошибки в Dungeon.yarn");
            BuildVillageDialogue(systems, yarnProject);
            SeraphimaDialoguePresenter presenter = systems.GetComponentInChildren<SeraphimaDialoguePresenter>();
            presenter.portraits.Add(Portrait("Dungeon Master", new Color(0.75f, 0.2f, 0.25f)));
            presenter.voiceClips = LoadVoiceClips(DungeonVoiceFolder);
            EditorUtility.SetDirty(presenter);
            logic.runner = systems.GetComponentInChildren<DialogueRunner>();

            BuildDungeonMaster(m);

            HUDBuilder.Build();

            EnsureFolder(Path.GetDirectoryName(DungeonScenePath));
            EditorSceneManager.SaveScene(scene, DungeonScenePath);
            AppendSceneToBuildSettings(DungeonScenePath);
            AppendSceneToBuildSettings(VillageScenePath);
            Debug.Log($"[Dungeon] Сцена собрана: {DungeonScenePath}, озвучено строк: {presenter.voiceClips.Count}");
        }

        static void SetupDungeonLighting()
        {
            RenderSettings.skybox = null;
            RenderSettings.sun = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.1f, 0.085f, 0.08f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.04f, 0.03f, 0.03f);
            RenderSettings.fogDensity = 0.035f;
        }

        static DungeonMaterials CreateDungeonMaterials()
        {
            return new DungeonMaterials
            {
                stone = WinterMat("M_Dungeon_Stone", new Color(0.3f, 0.29f, 0.28f), 0.1f),
                floor = WinterMat("M_Dungeon_Floor", new Color(0.22f, 0.2f, 0.19f), 0.25f),
                wood = WinterMat("M_Dungeon_Wood", new Color(0.36f, 0.25f, 0.16f), 0.1f),
                darkWood = WinterMat("M_Dungeon_DarkWood", new Color(0.18f, 0.12f, 0.09f), 0.1f),
                iron = WinterMat("M_Dungeon_Iron", new Color(0.16f, 0.16f, 0.17f), 0.6f),
                rust = WinterMat("M_Dungeon_Rust", new Color(0.36f, 0.2f, 0.11f), 0.2f),
                leather = WinterMat("M_Dungeon_Leather", new Color(0.08f, 0.06f, 0.06f), 0.55f),
                straw = WinterMat("M_Dungeon_Straw", new Color(0.62f, 0.52f, 0.3f), 0.05f),
                water = WinterMat("M_Dungeon_Water", new Color(0.06f, 0.06f, 0.07f), 0.95f),
                skin = WinterMat("M_Dungeon_Skin", new Color(0.86f, 0.66f, 0.54f), 0.3f),
                rope = WinterMat("M_Dungeon_Rope", new Color(0.55f, 0.45f, 0.3f), 0.05f),
                coal = WinterMat("M_Dungeon_Coal", new Color(0.9f, 0.3f, 0.08f), 0.2f, new Color(1f, 0.35f, 0.08f) * 2f),
            };
        }

        // ---------- Зал ----------

        static void BuildChamber(Transform env, DungeonMaterials m)
        {
            Transform room = Group(env, "Torture Chamber");
            float x = RoomHalfX, z = RoomHalfZ, h = RoomHeight;
            CreateBlock(room, "Floor", new Vector3(0, -0.5f, 8f), new Vector3(60f, 1f, 60f), Quaternion.identity, m.floor);
            CreateBlock(room, "Ceiling", new Vector3(0, h + 0.5f, 0), new Vector3(x * 2 + Wall * 2, 1f, z * 2 + Wall * 2), Quaternion.identity, m.stone);
            CreateBlock(room, "Wall West", new Vector3(-x - Wall / 2, h / 2, 0), new Vector3(Wall, h, z * 2 + Wall * 2), Quaternion.identity, m.stone);
            CreateBlock(room, "Wall East", new Vector3(x + Wall / 2, h / 2, 0), new Vector3(Wall, h, z * 2 + Wall * 2), Quaternion.identity, m.stone);
            CreateBlock(room, "Wall South", new Vector3(0, h / 2, -z - Wall / 2), new Vector3(x * 2, h, Wall), Quaternion.identity, m.stone);
            // Север — проём в коридор
            float side = x - CorridorHalf;
            CreateBlock(room, "Wall North West", new Vector3(-(CorridorHalf + side / 2), h / 2, z + Wall / 2), new Vector3(side, h, Wall), Quaternion.identity, m.stone);
            CreateBlock(room, "Wall North East", new Vector3(CorridorHalf + side / 2, h / 2, z + Wall / 2), new Vector3(side, h, Wall), Quaternion.identity, m.stone);
            CreateBlock(room, "Wall North Over Arch", new Vector3(0, (CorridorHeight + h) / 2, z + Wall / 2), new Vector3(CorridorHalf * 2, h - CorridorHeight, Wall), Quaternion.identity, m.stone);

            // Колонны и балки под сводом
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    CreateBlock(room, "Pillar", new Vector3(sx * (x - 0.5f), h / 2, sz * (z - 0.5f)), new Vector3(1.1f, h, 1.1f), Quaternion.identity, m.stone);
            for (int i = -1; i <= 1; i++)
                DecoBlock(room, "Ceiling Beam", new Vector3(0, h - 0.25f, i * 4.5f), new Vector3(x * 2, 0.45f, 0.5f), Quaternion.identity, m.darkWood);

            // Неровная кладка: выступающие камни
            for (int i = 0; i < 40; i++)
            {
                int wall = i % 4;
                float u = Rnd(-0.9f, 0.9f), y = Rnd(0.3f, h - 0.6f);
                Vector3 size = new Vector3(Rnd(0.5f, 1.2f), Rnd(0.3f, 0.55f), 0.16f);
                Vector3 p; Quaternion r;
                switch (wall)
                {
                    case 0: p = new Vector3(-x + 0.03f, y, u * z); r = Quaternion.Euler(0, 90, 0); break;
                    case 1: p = new Vector3(x - 0.03f, y, u * z); r = Quaternion.Euler(0, 90, 0); break;
                    case 2: p = new Vector3(u * x, y, -z + 0.03f); r = Quaternion.identity; break;
                    default:
                        if (Mathf.Abs(u * x) < CorridorHalf + 0.8f) continue;
                        p = new Vector3(u * x, y, z - 0.03f); r = Quaternion.identity; break;
                }
                DecoBlock(room, "Rough Stone", p, size, r, m.stone);
            }

            // Дубовая дверь, через которую вошёл Эйден (за спиной)
            Transform door = Group(room, "Oak Door");
            door.localPosition = new Vector3(0, 0, -z + 0.05f);
            CreateBlock(door, "Door", new Vector3(0, 1.5f, 0), new Vector3(2f, 3f, 0.25f), Quaternion.identity, m.wood);
            for (int i = 0; i < 3; i++)
                DecoBlock(door, "Iron Band", new Vector3(0, 0.5f + i * 1f, 0.14f), new Vector3(2.02f, 0.12f, 0.04f), Quaternion.identity, m.iron);
            Deco(door, PrimitiveType.Cylinder, "Ring Handle", new Vector3(0.6f, 1.4f, 0.17f), new Vector3(0.18f, 0.02f, 0.18f), Quaternion.Euler(90, 0, 0), m.iron);
            DecoBlock(door, "Arch", new Vector3(0, 3.15f, 0.05f), new Vector3(2.6f, 0.3f, 0.35f), Quaternion.identity, m.stone);

            // Через эту же дверь можно вернуться в деревню (к спуску в подземелье)
            GameObject back = new GameObject("Exit To Village (Door)");
            back.transform.SetParent(door, false);
            back.transform.localPosition = new Vector3(0f, 0f, 0.6f);
            LevelPortal backPortal = back.AddComponent<LevelPortal>();
            backPortal.targetScene = "Village";
            backPortal.targetSpawn = VillageFromDungeonSpawn;
            backPortal.radius = 1.1f;
            backPortal.hint = "Вернуться в деревню";

            // Пол: решётка слива и лужи
            Deco(room, PrimitiveType.Cylinder, "Drain", new Vector3(0, 0.01f, -1f), new Vector3(0.9f, 0.01f, 0.9f), Quaternion.identity, m.iron);
            Deco(room, PrimitiveType.Cylinder, "Puddle", new Vector3(-2.5f, 0.012f, -3.5f), new Vector3(1.8f, 0.004f, 1.1f), Quaternion.identity, m.water);
            Deco(room, PrimitiveType.Cylinder, "Puddle", new Vector3(3.2f, 0.012f, 2.5f), new Vector3(1.2f, 0.004f, 0.9f), Quaternion.identity, m.water);
        }

        // ---------- Коридоры ----------

        static void BuildCorridors(Transform env, DungeonMaterials m)
        {
            Transform corridor = Group(env, "Corridors");
            float h = CorridorHeight, len = CorridorEndZ - RoomHalfZ - Wall;
            float midZ = RoomHalfZ + Wall + len / 2f;
            // Прямой коридор на север
            CreateBlock(corridor, "Corridor East Wall", new Vector3(CorridorHalf + Wall / 2, h / 2, midZ), new Vector3(Wall, h, len), Quaternion.identity, m.stone);
            float westLen = SideZ0 - (RoomHalfZ + Wall);
            CreateBlock(corridor, "Corridor West Wall", new Vector3(-CorridorHalf - Wall / 2, h / 2, RoomHalfZ + Wall + westLen / 2), new Vector3(Wall, h, westLen), Quaternion.identity, m.stone);
            CreateBlock(corridor, "Corridor West Wall (after turn)", new Vector3(-CorridorHalf - Wall / 2, h / 2, (SideZ1 + CorridorEndZ) / 2), new Vector3(Wall, h, CorridorEndZ - SideZ1), Quaternion.identity, m.stone);
            CreateBlock(corridor, "Corridor Ceiling", new Vector3(0, h + 0.5f, (RoomHalfZ + CorridorEndZ) / 2 + 0.5f), new Vector3(CorridorHalf * 2 + Wall * 2, 1f, CorridorEndZ - RoomHalfZ + 1f), Quaternion.identity, m.stone);
            for (float z = RoomHalfZ + 3f; z < CorridorEndZ; z += 4f)
                DecoBlock(corridor, "Arch Rib", new Vector3(0, h - 0.2f, z), new Vector3(CorridorHalf * 2, 0.4f, 0.4f), Quaternion.identity, m.stone);

            // Глухая решётка в конце коридора: за ней темнота
            Transform deadEnd = Group(corridor, "Dead End Grate");
            deadEnd.localPosition = new Vector3(0, 0, CorridorEndZ);
            Portcullis(deadEnd, CorridorHalf * 2, h, m);
            CreateBlock(corridor, "Behind Grate", new Vector3(0, h / 2, CorridorEndZ + 3f), new Vector3(CorridorHalf * 2 + Wall * 2, h, 1f), Quaternion.identity, m.stone);
            CreateBlock(corridor, "Behind Grate East", new Vector3(CorridorHalf + Wall / 2, h / 2, CorridorEndZ + 1.5f), new Vector3(Wall, h, 3f), Quaternion.identity, m.stone);
            CreateBlock(corridor, "Behind Grate West", new Vector3(-CorridorHalf - Wall / 2, h / 2, CorridorEndZ + 1.5f), new Vector3(Wall, h, 3f), Quaternion.identity, m.stone);
            CreateBlock(corridor, "Behind Grate Ceiling", new Vector3(0, h + 0.5f, CorridorEndZ + 1.5f), new Vector3(CorridorHalf * 2 + Wall * 2, 1f, 3f), Quaternion.identity, m.stone);

            // Поворот налево (на запад) и лестница наверх
            float sideLen = -CorridorHalf - SideEndX, sideMid = (SideZ0 + SideZ1) / 2f, sideHalf = (SideZ1 - SideZ0) / 2f;
            float sideCenterX = (-CorridorHalf + SideEndX) / 2f;
            CreateBlock(corridor, "Side South Wall", new Vector3(sideCenterX - Wall / 2, h / 2, SideZ0 - Wall / 2), new Vector3(sideLen + Wall, h, Wall), Quaternion.identity, m.stone);
            CreateBlock(corridor, "Side North Wall", new Vector3(sideCenterX - Wall / 2, h / 2, SideZ1 + Wall / 2), new Vector3(sideLen + Wall, h, Wall), Quaternion.identity, m.stone);
            CreateBlock(corridor, "Side Ceiling", new Vector3(sideCenterX, h + 0.5f, sideMid), new Vector3(sideLen, 1f, sideHalf * 2 + Wall * 2), Quaternion.identity, m.stone);

            // Ступени вверх (за точкой выхода) и холодный дневной свет сверху
            Transform stairs = Group(corridor, "Stairs Up");
            for (int i = 0; i < 8; i++)
            {
                float stepHeight = 0.22f * (i + 1);
                CreateBlock(stairs, "Step " + (i + 1), new Vector3(-11.5f - i * 0.45f, stepHeight / 2f, sideMid), new Vector3(0.45f, stepHeight, sideHalf * 2), Quaternion.identity, m.stone);
            }
            CreateBlock(corridor, "Side End Wall", new Vector3(SideEndX - Wall / 2, h / 2, sideMid), new Vector3(Wall, h, sideHalf * 2 + Wall * 2), Quaternion.identity, m.stone);
            Light day = PointLight(corridor, "Daylight From Above", new Vector3(-13.5f, 3.6f, sideMid), new Color(0.75f, 0.85f, 1f), 9f, 2.4f);
            day.shadows = LightShadows.Soft;

            // Выход наверх, в деревню: Эйден выходит из погреба у Великого чертога
            GameObject exit = new GameObject("Exit To Village");
            exit.transform.SetParent(corridor, false);
            exit.transform.localPosition = new Vector3(-10.8f, 0f, sideMid);
            LevelPortal portal = exit.AddComponent<LevelPortal>();
            portal.targetScene = "Village";
            portal.targetSpawn = VillageFromDungeonSpawn;
            portal.radius = 1.6f;
            portal.hint = "Наверх, в деревню";
        }

        // Решётка: вертикальные и горизонтальные прутья, один коллайдер
        static void Portcullis(Transform parent, float width, float height, DungeonMaterials m)
        {
            int bars = Mathf.RoundToInt(width / 0.32f);
            for (int i = 0; i <= bars; i++)
                DecoBlock(parent, "Bar", new Vector3(-width / 2 + i * width / bars, height / 2, 0), new Vector3(0.07f, height, 0.07f), Quaternion.identity, m.iron);
            for (float y = 0.5f; y < height; y += 0.9f)
                DecoBlock(parent, "Crossbar", new Vector3(0, y, 0), new Vector3(width, 0.08f, 0.09f), Quaternion.identity, m.iron);
            BoxCollider block = parent.gameObject.AddComponent<BoxCollider>();
            block.center = new Vector3(0, height / 2, 0);
            block.size = new Vector3(width, height, 0.3f);
            parent.gameObject.layer = EnvironmentLayer;
        }

        // ---------- Обстановка пыточной ----------

        static DungeonScene BuildChamberProps(Transform env, DungeonMaterials m)
        {
            Transform props = Group(env, "Chamber Props");
            GameObject logicGo = new GameObject("Dungeon Logic");
            DungeonScene logic = logicGo.AddComponent<DungeonScene>();
            logic.torchFireMaterial = ParticleMat("M_Winter_FX_Fire", Color.white, true);

            // Решётка из зала в коридор: поднимется после разговора
            Transform gate = Group(props, "Exit Gate");
            gate.localPosition = new Vector3(0, 0, RoomHalfZ + Wall / 2);
            Portcullis(gate, CorridorHalf * 2, CorridorHeight, m);
            MakeDynamic(gate);
            logic.exitGate = gate;

            // Высокий табурет Dungeon Master'а
            Transform stool = Group(props, "High Stool");
            stool.localPosition = new Vector3(0, 0, 2.9f);
            Prim(stool, PrimitiveType.Cylinder, "Seat", new Vector3(0, 1f, 0), new Vector3(0.75f, 0.06f, 0.75f), Quaternion.identity, m.wood);
            for (int i = 0; i < 3; i++)
            {
                float a = i * Mathf.PI * 2f / 3f;
                Vector3 foot = new Vector3(Mathf.Cos(a) * 0.4f, 0f, Mathf.Sin(a) * 0.4f);
                Vector3 dir = new Vector3(0, 1f, 0) - foot;
                Deco(stool, PrimitiveType.Cylinder, "Leg", foot + dir / 2f, new Vector3(0.07f, dir.magnitude / 2f, 0.07f), Quaternion.FromToRotation(Vector3.up, dir), m.darkWood);
            }

            // Рычаг у восточной стены, рядом кожаные рукавицы
            Transform leverBase = Group(props, "Lever");
            leverBase.localPosition = new Vector3(RoomHalfX - 0.15f, 1.1f, 0f);
            CreateBlock(leverBase, "Plate", new Vector3(0, 0, 0), new Vector3(0.2f, 1f, 0.7f), Quaternion.identity, m.iron);
            Transform pivot = Group(leverBase, "Handle Pivot");
            pivot.localPosition = new Vector3(-0.15f, -0.2f, 0);
            pivot.localRotation = Quaternion.Euler(-35f, 0, 0);
            Deco(pivot, PrimitiveType.Cylinder, "Handle", new Vector3(0, 0.55f, 0), new Vector3(0.09f, 0.55f, 0.09f), Quaternion.identity, m.darkWood);
            Deco(pivot, PrimitiveType.Sphere, "Grip", new Vector3(0, 1.12f, 0), Vector3.one * 0.18f, Quaternion.identity, m.leather);
            MakeDynamic(pivot);
            logic.lever = pivot;
            Transform crate = Group(props, "Glove Crate");
            crate.localPosition = new Vector3(RoomHalfX - 0.6f, 0, 1.3f);
            CreateBlock(crate, "Crate", new Vector3(0, 0.35f, 0), Vector3.one * 0.7f, Quaternion.Euler(0, 10, 0), m.wood);
            DecoBlock(crate, "Glove L", new Vector3(-0.12f, 0.73f, 0), new Vector3(0.18f, 0.06f, 0.32f), Quaternion.Euler(0, 20, 0), m.leather);
            DecoBlock(crate, "Glove R", new Vector3(0.14f, 0.75f, 0.05f), new Vector3(0.18f, 0.06f, 0.32f), Quaternion.Euler(0, -15, 8), m.leather);

            // Стеллаж с инструментами сомнительного назначения
            Transform rack = Group(props, "Tool Rack");
            rack.localPosition = new Vector3(-RoomHalfX + 0.45f, 0, -1f);
            rack.localRotation = Quaternion.Euler(0, 90, 0);
            for (int s = -1; s <= 1; s += 2)
                CreateBlock(rack, "Upright", new Vector3(s * 1.6f, 1.3f, 0), new Vector3(0.12f, 2.6f, 0.5f), Quaternion.identity, m.darkWood);
            for (int i = 0; i < 3; i++)
            {
                float y = 0.5f + i * 0.85f;
                DecoBlock(rack, "Shelf", new Vector3(0, y, 0), new Vector3(3.2f, 0.06f, 0.5f), Quaternion.identity, m.wood);
                for (float x = -1.3f; x < 1.3f; x += Rnd(0.35f, 0.6f))
                {
                    int kind = villageRng.Next(4);
                    Vector3 p = new Vector3(x, y + 0.03f, Rnd(-0.1f, 0.1f));
                    switch (kind)
                    {
                        case 0: // клещи
                            DecoBlock(rack, "Pincers", p + Vector3.up * 0.03f, new Vector3(0.05f, 0.04f, 0.38f), Quaternion.Euler(0, Rnd(-25f, 25f), 0), m.rust);
                            break;
                        case 1: // молоток
                            Deco(rack, PrimitiveType.Cylinder, "Hammer Handle", p + new Vector3(0, 0.03f, 0), new Vector3(0.04f, 0.18f, 0.04f), Quaternion.Euler(90, 0, 0), m.darkWood);
                            DecoBlock(rack, "Hammer Head", p + new Vector3(0, 0.06f, 0.18f), new Vector3(0.18f, 0.08f, 0.08f), Quaternion.identity, m.iron);
                            break;
                        case 2: // склянка
                            Deco(rack, PrimitiveType.Cylinder, "Jar", p + new Vector3(0, 0.12f, 0), new Vector3(0.14f, 0.12f, 0.14f), Quaternion.identity, m.water);
                            break;
                        default: // пила
                            DecoBlock(rack, "Saw", p + new Vector3(0, 0.15f, 0.2f), new Vector3(0.4f, 0.22f, 0.02f), Quaternion.identity, m.rust);
                            break;
                    }
                }
            }

            // Стол-дыба с валиками и верёвками
            Transform table = Group(props, "Stretching Table");
            table.localPosition = new Vector3(4f, 0, -3.2f);
            CreateBlock(table, "Top", new Vector3(0, 0.85f, 0), new Vector3(2.6f, 0.12f, 1f), Quaternion.identity, m.wood);
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    DecoBlock(table, "Leg", new Vector3(sx * 1.15f, 0.4f, sz * 0.4f), new Vector3(0.14f, 0.8f, 0.14f), Quaternion.identity, m.darkWood);
            for (int s = -1; s <= 1; s += 2)
            {
                Deco(table, PrimitiveType.Cylinder, "Roller", new Vector3(s * 1.35f, 1f, 0), new Vector3(0.16f, 0.55f, 0.16f), Quaternion.Euler(90, 0, 0), m.darkWood);
                Deco(table, PrimitiveType.Cylinder, "Rope", new Vector3(s * 1.35f, 1f, 0), new Vector3(0.18f, 0.2f, 0.18f), Quaternion.Euler(90, 0, 0), m.rope);
                DecoBlock(table, "Crank", new Vector3(s * 1.35f, 1f, 0.62f), new Vector3(0.05f, 0.4f, 0.05f), Quaternion.Euler(0, 0, 30), m.iron);
            }

            // Цепи под потолком: качаются, когда дёргают рычаг
            Vector3[] chainSpots = { new Vector3(-4f, 0, -2f), new Vector3(-2.5f, 0, 4.5f), new Vector3(4.5f, 0, 4f), new Vector3(2.4f, 0, -0.5f) };
            foreach (Vector3 spot in chainSpots)
            {
                Transform chain = Group(props, "Hanging Chain");
                chain.localPosition = new Vector3(spot.x, RoomHeight, spot.z);
                float length = Rnd(2.2f, 3.2f);
                for (float y = 0.12f; y < length; y += 0.16f)
                    DecoBlock(chain, "Link", new Vector3(0, -y, 0), new Vector3(0.05f, 0.18f, 0.12f), Quaternion.Euler(0, y * 600f % 180f < 90f ? 0f : 90f, 0), m.iron);
                Deco(chain, PrimitiveType.Cylinder, "Shackle", new Vector3(0, -length - 0.1f, 0), new Vector3(0.22f, 0.03f, 0.22f), Quaternion.Euler(90, 0, 0), m.rust);
                MakeDynamic(chain);
                logic.chains.Add(chain);
            }

            // Кандалы на стене
            for (int i = 0; i < 2; i++)
            {
                Vector3 p = new Vector3(-RoomHalfX + 0.08f, 2.4f, 3.2f + i * 1.2f);
                DecoBlock(props, "Wall Ring", p, new Vector3(0.1f, 0.12f, 0.12f), Quaternion.identity, m.iron);
                for (int k = 1; k <= 5; k++)
                    DecoBlock(props, "Wall Chain Link", p + new Vector3(0.05f, -k * 0.15f, 0), new Vector3(0.04f, 0.16f, 0.1f), Quaternion.Euler(0, k % 2 == 0 ? 0 : 90, 0), m.iron);
                Deco(props, PrimitiveType.Cylinder, "Cuff", p + new Vector3(0.07f, -0.9f, 0), new Vector3(0.18f, 0.03f, 0.18f), Quaternion.Euler(0, 0, 90), m.rust);
            }

            // Подвешенная клетка
            Transform cage = Group(props, "Hanging Cage");
            cage.localPosition = new Vector3(-5f, 1.4f, -4.6f);
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI * 2f / 12f;
                DecoBlock(cage, "Bar", new Vector3(Mathf.Cos(a) * 0.65f, 1f, Mathf.Sin(a) * 0.65f), new Vector3(0.05f, 2f, 0.05f), Quaternion.identity, m.iron);
            }
            Deco(cage, PrimitiveType.Cylinder, "Bottom", new Vector3(0, 0, 0), new Vector3(1.4f, 0.03f, 1.4f), Quaternion.identity, m.iron);
            Deco(cage, PrimitiveType.Cylinder, "Top", new Vector3(0, 2f, 0), new Vector3(1.4f, 0.03f, 1.4f), Quaternion.identity, m.iron);
            DecoBlock(cage, "Hanger", new Vector3(0, 3.3f, 0), new Vector3(0.05f, 2.6f, 0.05f), Quaternion.identity, m.iron);
            BoxCollider cageBlock = cage.gameObject.AddComponent<BoxCollider>();
            cageBlock.center = new Vector3(0, -0.7f, 0);
            cageBlock.size = new Vector3(1.4f, 1.4f, 1.4f);

            // Жаровня с углями и клеймами
            Transform brazier = Group(props, "Coal Brazier");
            brazier.localPosition = new Vector3(5.5f, 0, 5.2f);
            Prim(brazier, PrimitiveType.Cylinder, "Stand", new Vector3(0, 0.45f, 0), new Vector3(0.3f, 0.45f, 0.3f), Quaternion.identity, m.iron);
            Deco(brazier, PrimitiveType.Cylinder, "Bowl", new Vector3(0, 0.95f, 0), new Vector3(1f, 0.12f, 1f), Quaternion.identity, m.iron);
            Deco(brazier, PrimitiveType.Sphere, "Coals", new Vector3(0, 1.05f, 0), new Vector3(0.85f, 0.18f, 0.85f), Quaternion.identity, m.coal);
            for (int i = 0; i < 2; i++)
                DecoBlock(brazier, "Branding Iron", new Vector3(0.2f - i * 0.4f, 1.3f, 0.3f), new Vector3(0.04f, 0.04f, 0.9f), Quaternion.Euler(-30, i * 30f - 15f, 0), m.iron);
            Fire(brazier, "Embers", new Vector3(0, 1.1f, 0), 0.6f, true);

            // Бочки, вёдра, солома
            Prim(props, PrimitiveType.Cylinder, "Barrel", new Vector3(-6.6f, 0.55f, 5.6f), new Vector3(0.8f, 0.55f, 0.8f), Quaternion.identity, m.wood);
            Prim(props, PrimitiveType.Cylinder, "Barrel", new Vector3(-5.7f, 0.55f, 5.9f), new Vector3(0.8f, 0.55f, 0.8f), Quaternion.identity, m.wood);
            Deco(props, PrimitiveType.Cylinder, "Bucket", new Vector3(-3.2f, 0.2f, -5.8f), new Vector3(0.4f, 0.2f, 0.4f), Quaternion.identity, m.wood);
            Deco(props, PrimitiveType.Sphere, "Straw Pile", new Vector3(6.2f, 0f, -5.6f), new Vector3(2.2f, 0.6f, 1.6f), Quaternion.identity, m.straw);

            return logic;
        }

        static void BuildDungeonTorches(Transform env, DungeonMaterials m)
        {
            Transform torches = Group(env, "Wall Torches");
            float x = RoomHalfX - 0.05f, z = RoomHalfZ - 0.05f;
            (Vector3 pos, float yaw)[] spots =
            {
                (new Vector3(-x, 2.6f, -3f), 90f), (new Vector3(-x, 2.6f, 2.5f), 90f),
                (new Vector3(x, 2.6f, -3f), -90f), (new Vector3(x, 2.6f, 3f), -90f),
                (new Vector3(-2.8f, 2.6f, z), 180f), (new Vector3(2.8f, 2.6f, z), 180f),
                (new Vector3(-2.3f, 2.6f, -z), 0f), (new Vector3(2.3f, 2.6f, -z), 0f),
                (new Vector3(CorridorHalf - 0.05f, 2.4f, 13f), -90f), (new Vector3(-CorridorHalf + 0.05f, 2.4f, 18.5f), 90f),
                (new Vector3(CorridorHalf - 0.05f, 2.4f, 24.5f), -90f), (new Vector3(-6.5f, 2.4f, SideZ0 + 0.05f), 0f),
            };
            foreach (var (pos, yaw) in spots)
            {
                Transform torch = Group(torches, "Wall Torch");
                torch.localPosition = pos;
                torch.localRotation = Quaternion.Euler(0, yaw, 0);
                DecoBlock(torch, "Sconce", new Vector3(0, -0.15f, 0.08f), new Vector3(0.12f, 0.3f, 0.16f), Quaternion.identity, m.iron);
                Deco(torch, PrimitiveType.Cylinder, "Stick", new Vector3(0, 0f, 0.22f), new Vector3(0.07f, 0.28f, 0.07f), Quaternion.Euler(25, 0, 0), m.darkWood);
                Fire(torch, "Flame", new Vector3(0, 0.28f, 0.33f), 0.55f, true);
            }
        }

        // ---------- Dungeon Master ----------

        static void BuildDungeonMaster(DungeonMaterials m)
        {
            RuntimeAnimatorController controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
            Transform root = new GameObject("NPCs").transform;
            GameObject dm = Villager(root, controller, "Dungeon Master", "DungeonMaster", "DungeonMaster", new Vector3(0f, 0f, 2.2f), 180f, 1.12f,
                new Color(0.86f, 0.66f, 0.54f), DungeonBarksPath, DungeonBarkAudioFolder);
            VillagerInteractable villager = dm.GetComponent<VillagerInteractable>();
            villager.barkRadius = 6f;
            villager.barkCooldown = 9f;
            villager.barkColor = new Color(0.75f, 0.2f, 0.25f);

            if (UseCustomDungeonMasterModel(dm))
                return;

            Animator animator = dm.GetComponentInChildren<Animator>();
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            Transform neck = animator.GetBoneTransform(HumanBodyBones.Neck) ?? head;
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            float s = animator.transform.lossyScale.y;
            Vector3 forward = dm.transform.forward;
            if (head == null || hips == null)
            {
                Debug.LogWarning("[Dungeon] Не найдены кости Dungeon Master — образ без деталей");
                return;
            }

            // Кожаная маска и фуражка
            BoneProp(head, PrimitiveType.Sphere, "Leather Mask", head.position + Vector3.up * 0.09f * s, new Vector3(0.21f, 0.24f, 0.23f) * s, Quaternion.identity, m.leather);
            BoneProp(head, PrimitiveType.Cylinder, "Cap", head.position + Vector3.up * 0.2f * s, new Vector3(0.24f, 0.035f, 0.24f) * s, Quaternion.identity, m.leather);
            BoneProp(head, PrimitiveType.Cube, "Cap Visor", head.position + Vector3.up * 0.18f * s + forward * 0.13f * s, new Vector3(0.17f, 0.015f, 0.1f) * s,
                Quaternion.LookRotation(forward), m.leather);
            BoneProp(head, PrimitiveType.Cube, "Cap Chain", head.position + Vector3.up * 0.2f * s + forward * 0.12f * s, new Vector3(0.14f, 0.012f, 0.012f) * s,
                Quaternion.LookRotation(forward), m.iron);

            // Ошейник с шипами
            Vector3 collar = Vector3.Lerp(neck.position, head.position, 0.3f);
            BoneProp(neck, PrimitiveType.Cylinder, "Collar", collar, new Vector3(0.15f, 0.025f, 0.15f) * s, Quaternion.identity, m.leather);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 2f / 8f;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                GameObject spike = BoneProp(neck, PrimitiveType.Cube, "Spike", collar + dir * 0.07f * s, new Vector3(0.022f, 0.045f, 0.022f) * s,
                    Quaternion.FromToRotation(Vector3.up, dir), m.iron);
                spike.GetComponent<MeshFilter>().sharedMesh = ConeMesh();
            }

            // Кожаные шорты
            BoneProp(hips, PrimitiveType.Cube, "Leather Shorts", hips.position + Vector3.down * 0.05f * s, new Vector3(0.36f, 0.2f, 0.24f) * s,
                Quaternion.LookRotation(forward), m.leather);
            foreach (HumanBodyBones leg in new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg })
            {
                Transform upper = animator.GetBoneTransform(leg);
                Transform lower = animator.GetBoneTransform(leg == HumanBodyBones.LeftUpperLeg ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                if (upper == null || lower == null)
                    continue;
                Vector3 dir = lower.position - upper.position;
                BoneProp(upper, PrimitiveType.Cylinder, "Shorts Leg", upper.position + dir * 0.18f, new Vector3(0.17f * s, dir.magnitude * 0.18f, 0.17f * s),
                    Quaternion.FromToRotation(Vector3.up, dir), m.leather);
            }

            // Связка тяжёлых ключей в правой руке
            if (hand != null)
            {
                Vector3 ring = hand.position + Vector3.down * 0.08f * s;
                BoneProp(hand, PrimitiveType.Cylinder, "Key Ring", ring, new Vector3(0.1f, 0.006f, 0.1f) * s, Quaternion.Euler(90, 0, 0), m.iron);
                for (int i = 0; i < 3; i++)
                    BoneProp(hand, PrimitiveType.Cube, "Key", ring + new Vector3((i - 1) * 0.03f, -0.07f, 0) * s, new Vector3(0.015f, 0.1f, 0.006f) * s,
                        Quaternion.Euler(0, 0, (i - 1) * 15f), m.rust);
            }
        }

        // Ставит DM.fbx вместо гуманоида: тело гуманоида прячется (коллайдеры, разговор и реплики остаются),
        // модель масштабируется до DungeonMasterHeight, ставится ногами на пол и по центру капсулы.
        static bool UseCustomDungeonMasterModel(GameObject npc)
        {
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(DungeonMasterModelPath);
            if (asset == null)
                return false;

            foreach (Renderer r in npc.GetComponentsInChildren<Renderer>(true))
                r.enabled = false;

            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            model.name = "Dungeon Master Model";
            model.transform.SetParent(npc.transform, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;
            foreach (Collider c in model.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(c);
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);

            Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return true;
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer r in renderers)
                bounds.Encapsulate(r.bounds);
            if (bounds.size.y > 0.001f)
                model.transform.localScale = Vector3.one * (DungeonMasterHeight / bounds.size.y);

            bounds = renderers[0].bounds;
            foreach (Renderer r in renderers)
                bounds.Encapsulate(r.bounds);
            Vector3 offset = npc.transform.position - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            model.transform.position += new Vector3(offset.x, offset.y, offset.z);
            return true;
        }

        // Деталь костюма, прикреплённая к кости (двигается вместе с ней; без коллайдера, не статичная)
        static GameObject BoneProp(Transform bone, PrimitiveType type, string name, Vector3 worldPosition, Vector3 worldScale, Quaternion worldRotation, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = material;
            go.transform.SetPositionAndRotation(worldPosition, worldRotation);
            go.transform.localScale = worldScale;
            go.transform.SetParent(bone, true);
            return go;
        }

        // Подвижные части (решётка, рычаг, цепи) не должны попадать в статический батчинг
        static void SpawnPoint(Transform parent, string id, Vector3 position, float yaw)
        {
            GameObject go = new GameObject("Spawn: " + id);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            go.AddComponent<LevelSpawnPoint>().id = id;
        }

        static void MakeDynamic(Transform root)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
        }

        static System.Collections.Generic.List<SeraphimaDialoguePresenter.VoiceClip> LoadVoiceClips(string folder)
        {
            var clips = new System.Collections.Generic.List<SeraphimaDialoguePresenter.VoiceClip>();
            if (!AssetDatabase.IsValidFolder(folder))
                return clips;
            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                clips.Add(new SeraphimaDialoguePresenter.VoiceClip
                {
                    lineId = Path.GetFileNameWithoutExtension(path),
                    clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path),
                });
            }
            return clips;
        }
    }
}
