using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using PalBaseMVP.Base;
using PalBaseMVP.Core;
using PalBaseMVP.Data;
using PalBaseMVP.Pal;
using PalBaseMVP.Player;
using PalBaseMVP.Storage;
using PalBaseMVP.UI;

namespace PalBaseMVP.EditorTools
{
    /// <summary>
    /// 一键生成「基地建设 + 帕鲁打工」白盒沙盒场景。
    /// 菜单：Tools/PalBaseMVP/生成沙盒场景。
    /// 会写入数据资产（已存在时保留手工调整，不覆盖）与 Assets/Scenes/Sandbox.unity。
    /// </summary>
    public static class MvpSceneGenerator
    {
        const string RootFolder = "Assets/PalBaseMVP";
        const string DataFolder = RootFolder + "/Data";
        const string MaterialFolder = DataFolder + "/Materials";
        const string SceneFolder = "Assets/Scenes";
        const string ScenePath = SceneFolder + "/Sandbox.unity";

        const string MenuRoot = "Tools/PalBaseMVP/";

        // ------------------------------------------------------------------
        // 菜单入口
        // ------------------------------------------------------------------

        /// <summary>生成出来的沙盒场景路径，供打包脚本引用。</summary>
        public const string SandboxScenePath = ScenePath;

        [MenuItem(MenuRoot + "生成沙盒场景 (Generate Sandbox Scene)", false, 1)]
        public static void GenerateSandboxScene()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            buildingIdSuffix = 0;

            EnsureFolder("Assets", "PalBaseMVP");
            EnsureFolder(RootFolder, "Data");
            EnsureFolder(DataFolder, "Materials");
            EnsureFolder("Assets", "Scenes");

            var data = CreateDataAssets();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            BuildEnvironment();
            var sun = BuildSun();

            var terminal = BuildTerminal(data);
            var stocks = BuildBaseBuildings(terminal, data);
            var player = BuildPlayer(terminal, data);
            BuildPals(terminal, data);
            BuildPickups();

            BuildSystems(sun, terminal, player, stocks);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            RegisterSceneInBuildSettings();

            Debug.Log("[PalBaseMVP] 沙盒场景已生成：" + ScenePath);
            if (!Application.isBatchMode)
            {
                EditorUtility.DisplayDialog(
                    "PalBaseMVP",
                    "沙盒场景生成完成：\n" + ScenePath + "\n\n直接点 Play 就能玩。\n" +
                    "第一次运行前请确认 Project Settings → Player → Active Input Handling 为 Both 或 Input Manager (Old)。",
                    "好");
            }
        }

        /// <summary>
        /// 非交互入口：给 -batchmode -executeMethod 用。不弹任何对话框，跑完直接返回。
        /// </summary>
        public static void GenerateSandboxSceneBatch()
        {
            GenerateSandboxScene();
        }

        [MenuItem(MenuRoot + "打开沙盒场景 (Open Sandbox Scene)", false, 2)]
        public static void OpenSandboxScene()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var asset = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
            if (asset == null)
            {
                if (!Application.isBatchMode) EditorUtility.DisplayDialog("PalBaseMVP", "还没生成场景，先跑一次「生成沙盒场景」。", "好");
                return;
            }

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        // ------------------------------------------------------------------
        // 数据资产
        // ------------------------------------------------------------------

        sealed class DataAssets
        {
            public BuildingRecipeSO terminal;
            public BuildingRecipeSO lumberCamp;
            public BuildingRecipeSO quarry;
            public BuildingRecipeSO workbench;
            public BuildingRecipeSO storageChest;
            public BuildingRecipeSO feedBox;
            public BuildingRecipeSO palBed;
            public BuildingRecipeSO[] buildable;

            public PalSpeciesSO speciesLumber;
            public PalSpeciesSO speciesMining;
            public PalSpeciesSO speciesCraft;
            public PalSpeciesSO speciesHaul;

            public TraitSO traitCraftsman;
            public TraitSO traitWorkaholic;
            public TraitSO traitSwift;
        }

        static DataAssets CreateDataAssets()
        {
            var data = new DataAssets();

            // ---------------- 词条 ----------------
            data.traitCraftsman = CreateAsset<TraitSO>("Trait_Craftsman", so =>
            {
                so.traitId = "craftsman";
                so.displayName = "工匠精神";
                so.workSpeedMultiplier = 1.35f;
                so.moveSpeedMultiplier = 1f;
                so.hungerDrainMultiplier = 1f;
                so.sanityDrainMultiplier = 1f;
                so.labelColor = new Color(0.4f, 0.9f, 0.6f);
                so.isNegative = false;
                so.description = "干活更快，但一样会累。";
            });

            data.traitWorkaholic = CreateAsset<TraitSO>("Trait_Workaholic", so =>
            {
                so.traitId = "workaholic";
                so.displayName = "社畜";
                so.workSpeedMultiplier = 1.2f;
                so.moveSpeedMultiplier = 1f;
                so.hungerDrainMultiplier = 0.85f;
                so.sanityDrainMultiplier = 1.35f;
                so.labelColor = new Color(1f, 0.72f, 0.3f);
                so.isNegative = false;
                so.description = "吃得少干得多，但 SAN 掉得快。";
            });

            data.traitSwift = CreateAsset<TraitSO>("Trait_Swift", so =>
            {
                so.traitId = "swift";
                so.displayName = "神速";
                so.workSpeedMultiplier = 1f;
                so.moveSpeedMultiplier = 1.3f;
                so.hungerDrainMultiplier = 1.1f;
                so.sanityDrainMultiplier = 1f;
                so.labelColor = new Color(0.5f, 0.8f, 1f);
                so.isNegative = false;
                so.description = "跑得飞快，搬运效率奇高。";
            });

            // ---------------- 帕鲁种族 ----------------
            data.speciesLumber = CreateAsset<PalSpeciesSO>("Species_Lumber", so =>
            {
                so.speciesId = "lumber_beast";
                so.displayName = "木木兽";
                so.bodyColor = new Color(0.45f, 0.72f, 0.35f);
                so.accentColor = new Color(0.9f, 0.95f, 0.7f);
                so.bodyWidth = 0.72f;
                so.bodyHeight = 0.6f;
                so.moveSpeed = 3.4f;
                so.maxHunger = 100f;
                so.maxSanity = 100f;
                so.description = "天生会砍树，看到树就走不动路。";
                so.workAdaptabilities = new List<PalSpeciesSO.WorkAdaptability>
                {
                    new PalSpeciesSO.WorkAdaptability(WorkType.Lumber, 3),
                    new PalSpeciesSO.WorkAdaptability(WorkType.Hauling, 1),
                    new PalSpeciesSO.WorkAdaptability(WorkType.Planting, 1)
                };
            });

            data.speciesMining = CreateAsset<PalSpeciesSO>("Species_Mining", so =>
            {
                so.speciesId = "mining_beast";
                so.displayName = "石石兽";
                so.bodyColor = new Color(0.6f, 0.62f, 0.68f);
                so.accentColor = new Color(0.32f, 0.38f, 0.5f);
                so.bodyWidth = 0.8f;
                so.bodyHeight = 0.55f;
                so.moveSpeed = 3.1f;
                so.description = "一锤子下去石头就碎了，就是走得慢。";
                so.workAdaptabilities = new List<PalSpeciesSO.WorkAdaptability>
                {
                    new PalSpeciesSO.WorkAdaptability(WorkType.Mining, 3),
                    new PalSpeciesSO.WorkAdaptability(WorkType.Hauling, 1)
                };
            });

            data.speciesCraft = CreateAsset<PalSpeciesSO>("Species_Craft", so =>
            {
                so.speciesId = "craft_beast";
                so.displayName = "手工兽";
                so.bodyColor = new Color(0.92f, 0.74f, 0.42f);
                so.accentColor = new Color(0.5f, 0.3f, 0.2f);
                so.bodyWidth = 0.68f;
                so.bodyHeight = 0.58f;
                so.moveSpeed = 3.6f;
                so.description = "手特别巧，什么都能上手搓两下。";
                so.workAdaptabilities = new List<PalSpeciesSO.WorkAdaptability>
                {
                    new PalSpeciesSO.WorkAdaptability(WorkType.Handiwork, 3),
                    new PalSpeciesSO.WorkAdaptability(WorkType.Hauling, 1),
                    new PalSpeciesSO.WorkAdaptability(WorkType.Kindling, 1)
                };
            });

            data.speciesHaul = CreateAsset<PalSpeciesSO>("Species_Haul", so =>
            {
                so.speciesId = "haul_beast";
                so.displayName = "搬运兽";
                so.bodyColor = new Color(0.56f, 0.58f, 0.92f);
                so.accentColor = new Color(0.92f, 0.92f, 1f);
                so.bodyWidth = 0.75f;
                so.bodyHeight = 0.52f;
                so.moveSpeed = 4.2f;
                so.description = "腿长就是好，仓库全靠它填满。";
                so.workAdaptabilities = new List<PalSpeciesSO.WorkAdaptability>
                {
                    new PalSpeciesSO.WorkAdaptability(WorkType.Hauling, 3),
                    new PalSpeciesSO.WorkAdaptability(WorkType.Lumber, 1)
                };
            });

            // ---------------- 建筑配方 ----------------
            data.terminal = CreateAsset<BuildingRecipeSO>("Recipe_Terminal", so =>
            {
                so.buildingId = "terminal";
                so.displayName = "帕鲁终端";
                so.category = BuildingCategory.Core;
                so.description = "据点核心。所有建筑与帕鲁都归属它，拔掉它整个基地就没了。";
                so.buildCost = new ItemStack[0];
                so.buildWorkAmount = 0f;
                so.workType = WorkType.None;
                so.footprint = new Vector3(3f, 2.4f, 3f);
                so.workSlotCount = 0;
                so.producesResources = false;
                so.isTerminal = true;
                so.playerBuildable = false;
                so.bodyColor = new Color(0.22f, 0.68f, 0.95f);
                so.accentColor = new Color(0.85f, 0.96f, 1f);
            });

            data.lumberCamp = CreateAsset<BuildingRecipeSO>("Recipe_LumberCamp", so =>
            {
                so.buildingId = "lumber_camp";
                so.displayName = "伐木场";
                so.category = BuildingCategory.Production;
                so.description = "帕鲁在这里伐木，出产物掉在地上等人搬。";
                so.buildCost = new[] { new ItemStack(ResourceType.Wood, 20) };
                so.buildWorkAmount = 12f;
                so.workType = WorkType.Lumber;
                so.footprint = new Vector3(3f, 2.2f, 3f);
                so.workSlotCount = 2;
                so.slotRadius = 1.9f;
                so.producesResources = true;
                so.producedResource = ResourceType.Wood;
                so.producedAmount = 2;
                so.produceDuration = 6f;
                so.playerBuildable = true;
                so.bodyColor = new Color(0.36f, 0.55f, 0.3f);
                so.accentColor = new Color(0.62f, 0.45f, 0.26f);
            });

            data.quarry = CreateAsset<BuildingRecipeSO>("Recipe_Quarry", so =>
            {
                so.buildingId = "quarry";
                so.displayName = "采石场";
                so.category = BuildingCategory.Production;
                so.description = "帕鲁在这里挖石头。";
                so.buildCost = new[] { new ItemStack(ResourceType.Wood, 20), new ItemStack(ResourceType.Stone, 10) };
                so.buildWorkAmount = 14f;
                so.workType = WorkType.Mining;
                so.footprint = new Vector3(3f, 2.2f, 3f);
                so.workSlotCount = 2;
                so.slotRadius = 1.9f;
                so.producesResources = true;
                so.producedResource = ResourceType.Stone;
                so.producedAmount = 2;
                so.produceDuration = 8f;
                so.playerBuildable = true;
                so.bodyColor = new Color(0.42f, 0.44f, 0.5f);
                so.accentColor = new Color(0.7f, 0.72f, 0.78f);
            });

            data.workbench = CreateAsset<BuildingRecipeSO>("Recipe_Workbench", so =>
            {
                so.buildingId = "workbench";
                so.displayName = "工作台";
                so.category = BuildingCategory.Production;
                so.description = "手工作业台，把木材加工成纤维。";
                so.buildCost = new[] { new ItemStack(ResourceType.Wood, 25), new ItemStack(ResourceType.Stone, 5) };
                so.buildWorkAmount = 12f;
                so.workType = WorkType.Handiwork;
                so.footprint = new Vector3(3f, 1.4f, 2f);
                so.workSlotCount = 2;
                so.slotRadius = 1.7f;
                so.producesResources = true;
                so.producedResource = ResourceType.Fiber;
                so.producedAmount = 1;
                so.produceDuration = 5f;
                so.playerBuildable = true;
                so.bodyColor = new Color(0.55f, 0.4f, 0.26f);
                so.accentColor = new Color(0.85f, 0.78f, 0.6f);
            });

            data.storageChest = CreateAsset<BuildingRecipeSO>("Recipe_StorageChest", so =>
            {
                so.buildingId = "storage_chest";
                so.displayName = "储物箱";
                so.category = BuildingCategory.Logistics;
                so.description = "基地共享仓库。放在据点范围内的箱子会自动互通。";
                so.buildCost = new[] { new ItemStack(ResourceType.Wood, 10) };
                so.buildWorkAmount = 8f;
                so.workType = WorkType.Handiwork;
                so.footprint = new Vector3(1.5f, 1.3f, 1.5f);
                so.workSlotCount = 1;
                so.slotRadius = 1.3f;
                so.isStorage = true;
                so.storageCapacity = 400;
                so.playerBuildable = true;
                so.bodyColor = new Color(0.62f, 0.44f, 0.24f);
                so.accentColor = new Color(0.9f, 0.8f, 0.55f);
            });

            data.feedBox = CreateAsset<BuildingRecipeSO>("Recipe_FeedBox", so =>
            {
                so.buildingId = "feed_box";
                so.displayName = "饲料箱";
                so.category = BuildingCategory.Logistics;
                so.description = "存浆果的地方。帕鲁饿了会自己跑来吃。";
                so.buildCost = new[] { new ItemStack(ResourceType.Wood, 5), new ItemStack(ResourceType.Berry, 5) };
                so.buildWorkAmount = 8f;
                so.workType = WorkType.Handiwork;
                so.footprint = new Vector3(1.5f, 1.1f, 1.5f);
                so.workSlotCount = 1;
                so.slotRadius = 1.3f;
                so.isFeedBox = true;
                so.storageCapacity = 200;
                so.playerBuildable = true;
                so.bodyColor = new Color(0.85f, 0.45f, 0.38f);
                so.accentColor = new Color(1f, 0.85f, 0.7f);
            });

            data.palBed = CreateAsset<BuildingRecipeSO>("Recipe_PalBed", so =>
            {
                so.buildingId = "pal_bed";
                so.displayName = "帕鲁床";
                so.category = BuildingCategory.Utility;
                so.description = "帕鲁晚上会自己上床睡觉恢复 SAN。没床只能睡地上，恢复很慢。";
                so.buildCost = new[] { new ItemStack(ResourceType.Wood, 15), new ItemStack(ResourceType.Fiber, 10) };
                so.buildWorkAmount = 8f;
                so.workType = WorkType.Handiwork;
                so.footprint = new Vector3(2f, 0.5f, 3f);
                so.workSlotCount = 1;
                so.slotRadius = 1.6f;
                so.isBed = true;
                so.playerBuildable = true;
                so.bodyColor = new Color(0.72f, 0.6f, 0.45f);
                so.accentColor = new Color(0.95f, 0.9f, 0.82f);
            });

            // 建造菜单顺序 = 数字键 1~7
            data.buildable = new[]
            {
                data.lumberCamp,
                data.quarry,
                data.workbench,
                data.storageChest,
                data.feedBox,
                data.palBed
            };

            return data;
        }

        /// <summary>存在就复用，只在新建时写入默认值，避免覆盖手工调过的配置。</summary>
        static T CreateAsset<T>(string fileName, System.Action<T> setup) where T : ScriptableObject
        {
            string path = DataFolder + "/" + fileName + ".asset";
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);

            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                setup(asset);
                AssetDatabase.CreateAsset(asset, path);
            }

            EditorUtility.SetDirty(asset);
            return asset;
        }

        // ------------------------------------------------------------------
        // 场景搭建
        // ------------------------------------------------------------------

        static void BuildEnvironment()
        {
            // 地面
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Ground";
            ground.transform.position = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(120f, 1f, 120f);
            ApplyMaterialAsset(ground, "M_Ground", new Color(0.3f, 0.46f, 0.3f));

            // 周围的树和石头：纯装饰 + 挡路，顺便验证寻路绕障
            var props = new GameObject("Props");

            Random.InitState(20240210);

            for (int i = 0; i < 10; i++)
            {
                float angle = i * 36f + 12f;
                float radius = 16f + (i % 3) * 2.5f;
                Vector3 position = new Vector3(
                    Mathf.Cos(angle * Mathf.Deg2Rad) * radius,
                    0f,
                    Mathf.Sin(angle * Mathf.Deg2Rad) * radius);

                CreateTree(props.transform, position, 0.9f + (i % 4) * 0.15f);
            }

            for (int i = 0; i < 5; i++)
            {
                float angle = i * 72f + 30f;
                float radius = 13f + (i % 2) * 3f;
                Vector3 position = new Vector3(
                    Mathf.Cos(angle * Mathf.Deg2Rad) * radius,
                    0f,
                    Mathf.Sin(angle * Mathf.Deg2Rad) * radius);

                CreateRock(props.transform, position, 0.8f + (i % 3) * 0.25f);
            }
        }

        static void CreateTree(Transform parent, Vector3 position, float scale)
        {
            var root = new GameObject("Tree");
            root.transform.SetParent(parent, false);
            root.transform.position = position;
            root.transform.localScale = Vector3.one * scale;

            var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.name = "Trunk";
            trunk.transform.SetParent(root.transform, false);
            trunk.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            trunk.transform.localScale = new Vector3(0.5f, 1.6f, 0.5f);
            ApplyMaterialAsset(trunk, "M_TreeTrunk", new Color(0.34f, 0.24f, 0.16f));

            var leaves = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leaves.name = "Leaves";
            leaves.transform.SetParent(root.transform, false);
            leaves.transform.localPosition = new Vector3(0f, 3.6f, 0f);
            leaves.transform.localScale = new Vector3(2.2f, 1.6f, 2.2f);
            ApplyMaterialAsset(leaves, "M_TreeLeaves", new Color(0.26f, 0.52f, 0.28f));
            DestroyCollider(leaves);

            var blocker = root.AddComponent<NavMeshBlocker>();
            blocker.size = new Vector3(0.8f, 3f, 0.8f);
            blocker.center = new Vector3(0f, 1.5f, 0f);
        }

        static void CreateRock(Transform parent, Vector3 position, float scale)
        {
            var rock = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rock.name = "Rock";
            rock.transform.SetParent(parent, false);
            rock.transform.position = position + Vector3.up * 0.45f * scale;
            rock.transform.localScale = new Vector3(1.8f, 0.9f, 1.6f) * scale;
            rock.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            ApplyMaterialAsset(rock, "M_Rock", new Color(0.48f, 0.48f, 0.52f));

            var blocker = rock.AddComponent<NavMeshBlocker>();
            blocker.size = new Vector3(1.8f, 0.9f, 1.6f) * scale;
        }

        static Light BuildSun()
        {
            var go = new GameObject("Sun");
            go.transform.position = new Vector3(0f, 12f, 0f);
            go.transform.rotation = Quaternion.Euler(50f, -35f, 0f);

            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.96f, 0.88f);
            light.intensity = 1.15f;
            light.shadows = LightShadows.Soft;

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.6f, 0.65f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.62f, 0.72f, 0.78f);
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 55f;
            RenderSettings.fogEndDistance = 130f;

            return light;
        }

        static BaseTerminal BuildTerminal(DataAssets data)
        {
            var go = new GameObject("PalTerminal");
            go.transform.position = new Vector3(0f, 0f, -2f);

            var terminal = go.AddComponent<BaseTerminal>();
            terminal.buildRadius = 25f;

            // 编辑器里 Awake 不会跑，这里手动补上任务板与仓库，否则建造工单发不出去
            terminal.EnsureSystems();

            var building = go.AddComponent<BuildingInstance>();
            building.Initialize(data.terminal, terminal, true);

            var body = FindChild(go.transform, "Body");
            if (body != null) ApplyMaterialAsset(body.gameObject, "M_TerminalBody", data.terminal.bodyColor);

            var accent = FindChild(go.transform, "Accent");
            if (accent != null) ApplyMaterialAsset(accent.gameObject, "M_TerminalAccent", data.terminal.accentColor);

            return terminal;
        }

        static SandboxBootstrap.InitialStock[] BuildBaseBuildings(BaseTerminal terminal, DataAssets data)
        {
            var parent = new GameObject("Buildings");
            parent.transform.position = Vector3.zero;

            CreateBuilding(terminal, data.lumberCamp, new Vector3(-8f, 0f, 3f), 0f, true, parent.transform);
            CreateBuilding(terminal, data.quarry, new Vector3(8f, 0f, 3f), 0f, true, parent.transform);
            CreateBuilding(terminal, data.workbench, new Vector3(0f, 0f, 8f), 180f, true, parent.transform);

            var chestA = CreateBuilding(terminal, data.storageChest, new Vector3(-4.5f, 0f, -2f), 0f, true, parent.transform);
            var chestB = CreateBuilding(terminal, data.storageChest, new Vector3(-4.5f, 0f, -5f), 0f, true, parent.transform);
            var feedBox = CreateBuilding(terminal, data.feedBox, new Vector3(4.5f, 0f, -2f), 0f, true, parent.transform);

            // 床先留成蓝图，让帕鲁自己盖：一进游戏就能看到建造工单被领走
            CreateBuilding(terminal, data.palBed, new Vector3(-8f, 0f, -8f), 90f, false, parent.transform);
            CreateBuilding(terminal, data.palBed, new Vector3(-4f, 0f, -9f), 90f, false, parent.transform);

            // 预置物资：容器内容不参与序列化，交给 SandboxBootstrap 在运行时灌进去
            var storageA = chestA.GetComponent<StorageChest>();
            var storageB = chestB.GetComponent<StorageChest>();
            var food = feedBox.GetComponent<FeedBox>();

            // 开局地上散一点产物，搬运工单一进游戏就有活干
            WorldItemDrop.Spawn(ResourceType.Wood, 3, new Vector3(-6f, 0.3f, 1f));
            WorldItemDrop.Spawn(ResourceType.Stone, 2, new Vector3(6f, 0.3f, 1.2f));
            WorldItemDrop.Spawn(ResourceType.Berry, 2, new Vector3(2f, 0.3f, 4f));

            return new[]
            {
                Stock(storageA, ResourceType.Wood, 150),
                Stock(storageA, ResourceType.Stone, 100),
                Stock(storageB, ResourceType.Fiber, 40),
                Stock(food, ResourceType.Berry, 20)
            };
        }

        static SandboxBootstrap.InitialStock Stock(StorageContainerBase container, ResourceType type, int amount)
        {
            var stock = new SandboxBootstrap.InitialStock();
            stock.container = container;
            stock.resource = type;
            stock.amount = amount;
            return stock;
        }

        static BuildingInstance CreateBuilding(
            BaseTerminal terminal,
            BuildingRecipeSO recipe,
            Vector3 position,
            float yaw,
            bool complete,
            Transform parent)
        {
            var go = new GameObject("Building_" + recipe.buildingId);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            var building = go.AddComponent<BuildingInstance>();
            building.Initialize(recipe, terminal, complete);

            // 编辑器里把材质落成资源，不然场景一保存颜色就丢了
            string suffix = buildingIdSuffix++;
            var body = FindChild(go.transform, "Body");
            if (body != null) ApplyMaterialAsset(body.gameObject, "M_" + recipe.buildingId + "_" + suffix, recipe.bodyColor);

            var accent = FindChild(go.transform, "Accent");
            if (accent != null) ApplyMaterialAsset(accent.gameObject, "M_" + recipe.buildingId + "_" + suffix + "_a", recipe.accentColor);

            return building;
        }

        static int buildingIdSuffix;

        static GameObject BuildPlayer(BaseTerminal terminal, DataAssets data)
        {
            var player = new GameObject("Player");
            player.transform.position = new Vector3(0f, 0.2f, -12f);
            player.transform.rotation = Quaternion.Euler(0f, 0f, 0f);

            var controller = player.AddComponent<CharacterController>();
            controller.height = 1.8f;
            controller.radius = 0.35f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            controller.slopeLimit = 50f;
            controller.stepOffset = 0.4f;
            controller.skinWidth = 0.05f;

            var cameraGo = new GameObject("PlayerCamera");
            cameraGo.transform.SetParent(player.transform, false);
            cameraGo.transform.localPosition = new Vector3(0f, 1.55f, 0f);
            cameraGo.tag = "MainCamera";

            var camera = cameraGo.AddComponent<Camera>();
            camera.fieldOfView = 60f;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 400f;
            camera.depth = 0f;

            cameraGo.AddComponent<AudioListener>();

            var anchor = new GameObject("CarryAnchor");
            anchor.transform.SetParent(player.transform, false);
            anchor.transform.localPosition = new Vector3(0f, 0.9f, 1.2f);

            var playerController = player.AddComponent<PlayerController>();
            playerController.playerCamera = camera;
            playerController.carryAnchor = anchor.transform;

            var placer = player.AddComponent<BuildingPlacer>();
            placer.Terminal = terminal;
            placer.playerCamera = camera;
            placer.recipes = data.buildable;
            placer.gridSize = 1f;
            placer.rotationStep = 90f;

            var interaction = player.AddComponent<PlayerInteraction>();
            interaction.controller = playerController;
            interaction.playerCamera = camera;
            interaction.placer = placer;
            interaction.Terminal = terminal;

            return player;
        }

        static void BuildPals(BaseTerminal terminal, DataAssets data)
        {
            var parent = new GameObject("Pals");
            parent.transform.position = Vector3.zero;

            CreatePal(parent.transform, terminal, data.speciesLumber, "木木兽·阿强",
                new[] { data.traitCraftsman }, new Vector3(3f, 0f, -6f));

            CreatePal(parent.transform, terminal, data.speciesMining, "石石兽·铁蛋",
                new[] { data.traitWorkaholic }, new Vector3(2f, 0f, -9f));

            CreatePal(parent.transform, terminal, data.speciesCraft, "手工兽·巧巧",
                new[] { data.traitCraftsman }, new Vector3(-2f, 0f, -6f));

            CreatePal(parent.transform, terminal, data.speciesHaul, "搬运兽·飞毛腿",
                new[] { data.traitSwift }, new Vector3(-2f, 0f, -9f));
        }

        static PalAgent CreatePal(
            Transform parent,
            BaseTerminal terminal,
            PalSpeciesSO species,
            string palName,
            TraitSO[] traits,
            Vector3 position)
        {
            var go = new GameObject(palName);
            go.transform.SetParent(parent, false);
            go.transform.position = position;

            var agent = go.AddComponent<NavMeshAgent>();
            agent.radius = 0.35f;
            agent.height = 0.9f;
            agent.baseOffset = 0f;
            agent.speed = species != null ? species.moveSpeed : 3.6f;
            agent.angularSpeed = 720f;
            agent.acceleration = 14f;
            agent.stoppingDistance = 0.4f;
            agent.autoBraking = true;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;

            var pal = go.AddComponent<PalAgent>();
            pal.palName = palName;
            pal.species = species;
            pal.traits = traits;
            pal.Terminal = terminal;
            pal.stats.ApplySpecies(species);
            pal.bodyColor = species != null ? species.bodyColor : Color.white;
            pal.accentColor = species != null ? species.accentColor : Color.white;

            var carry = go.AddComponent<PalCarryInteraction>();
            carry.Setup(pal);
            pal.Carry = carry;

            pal.BuildVisualsNow();

            var body = FindChild(go.transform, "Body");
            if (body != null) ApplyMaterialAsset(body.gameObject, "M_pal_" + species.speciesId, pal.bodyColor);

            var eyes = FindChild(go.transform, "Eyes");
            if (eyes != null)
            {
                var eyeL = FindChild(eyes, "EyeL");
                if (eyeL != null) ApplyMaterialAsset(eyeL.gameObject, "M_pal_" + species.speciesId + "_eye", pal.accentColor);
                var eyeR = FindChild(eyes, "EyeR");
                if (eyeR != null) ApplyMaterialAsset(eyeR.gameObject, "M_pal_" + species.speciesId + "_eye", pal.accentColor);
            }

            terminal.RegisterPal(pal);
            return pal;
        }

        static void BuildPickups()
        {
            // 掉落物在 BuildBaseBuildings 里已经静态生成，这里只兜底把它们的材质落盘
            var drops = Object.FindObjectsOfType<WorldItemDrop>();
            for (int i = 0; i < drops.Length; i++)
            {
                ApplyMaterialAsset(drops[i].gameObject,
                    "M_drop_" + drops[i].resource, MaterialLibrary.ColorOf(drops[i].resource));
            }
        }

        static void BuildSystems(Light sun, BaseTerminal terminal, GameObject player, SandboxBootstrap.InitialStock[] stocks)
        {
            var systems = new GameObject("GameSystems");

            var bootstrap = systems.AddComponent<SandboxBootstrap>();
            bootstrap.stocks = stocks != null ? stocks : new SandboxBootstrap.InitialStock[0];

            var dayNight = systems.AddComponent<DayNightCycle>();
            dayNight.sunLight = sun;

            var baker = systems.AddComponent<NavMeshRuntimeBaker>();
            baker.bakeCenter = new Vector3(0f, 0f, 0f);
            baker.bakeSize = new Vector3(140f, 40f, 140f);

            var hud = systems.AddComponent<BaseHudUI>();
            hud.Terminal = terminal;
            hud.Interaction = player.GetComponent<PlayerInteraction>();
            hud.Placer = player.GetComponent<BuildingPlacer>();
        }

        // ------------------------------------------------------------------
        // 工具
        // ------------------------------------------------------------------

        static Transform FindChild(Transform parent, string name)
        {
            if (parent == null) return null;

            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child.name == name) return child;
            }
            return null;
        }

        static void DestroyCollider(GameObject go)
        {
            var collider = go.GetComponent<Collider>();
            if (collider == null) return;

            if (Application.isPlaying) Object.Destroy(collider);
            else Object.DestroyImmediate(collider);
        }

        /// <summary>把渲染器上的材质落到 .mat 资源，场景保存后颜色才不会丢。</summary>
        static void ApplyMaterialAsset(GameObject go, string fileName, Color fallbackColor)
        {
            if (go == null) return;

            var renderer = go.GetComponent<Renderer>();
            if (renderer == null) return;

            string safeName = MakeSafeFileName(fileName);
            string path = MaterialFolder + "/" + safeName + ".mat";

            var asset = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (asset == null)
            {
                Material runtime = renderer.sharedMaterial;
                Material material = runtime != null && !MaterialLibrary.IsBuiltinDefault(runtime)
                    ? runtime
                    : MaterialLibrary.Create(fallbackColor, safeName);

                if (material == null) return;

                AssetDatabase.CreateAsset(material, path);
                asset = AssetDatabase.LoadAssetAtPath<Material>(path);
            }

            if (asset != null) renderer.sharedMaterial = asset;
        }

        static string MakeSafeFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "M_Default";

            var chars = name.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')
                          || c == '_' || c == '-';
                if (!ok) chars[i] = '_';
            }

            string result = new string(chars);
            return result.Length > 60 ? result.Substring(0, 60) : result;
        }

        static void EnsureFolder(string parent, string child)
        {
            string full = parent + "/" + child;
            if (!AssetDatabase.IsValidFolder(full)) AssetDatabase.CreateFolder(parent, child);
        }

        static void RegisterSceneInBuildSettings()
        {
            var scenes = EditorBuildSettings.scenes;
            for (int i = 0; i < scenes.Length; i++)
            {
                if (scenes[i].path == ScenePath) return;
            }

            var list = new List<EditorBuildSettingsScene>(scenes);
            list.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
