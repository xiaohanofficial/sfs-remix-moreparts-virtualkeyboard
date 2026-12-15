using System.Collections.Generic;
using HarmonyLib;
using ModLoader;
using ModLoader.Helpers;
using MorePartsMod.Buildings;
using MorePartsMod.Managers;
using MorePartsMod.Utils;
using SFS.World;
using UnityEngine;

namespace MorePartsMod
{
    /// <summary>
    /// 正规 ModLoader.Mod 入口（SFS Remix 经典 DLL 模组）。
    /// 取代原桌面版的 MorePartsPack ScriptableObject + MockMod 屎山：
    /// 元数据直接 override，ModFolder 由 ModLoader 注入，Load() 承担原 OnEnable 的全部初始化。
    /// </summary>
    public class MorePartsRemixMod : Mod
    {
        // 兼容层：旧代码一律通过 MorePartsPack.Main.xxx 访问，这里把静态门面指向本正规入口，
        // 不保留 MorePartsPack 这个 ScriptableObject，也不存在假 Mod 实例。
        public static MorePartsRemixMod Main;

        public const string ModIdPatching = "morepartsmod.danielrojas.website";
        private const string ModFolderName = "MorePartsMod";

        private GameObject _manager;
        private Harmony _harmony;

        // ---- Mod 元数据 ----
        public override string ModNameID => ModIdPatching;
        public override string DisplayName => "更多零件 Remix";
        public override string Author => "dani0105-q1uxu";
        public override string MinimumGameVersionNecessary => "1.6.00.22";
        public override string ModVersion => "5.3.0-remix";
        public override string Description => "MoreParts 5.3.0 移植到 SFS Remix：殖民地、资源、ARPANET 与扩展部件模块。由q1uxu进行移植";
        public override string IconLink => "";
        public override Dictionary<string, string> Dependencies => new Dictionary<string, string>();

        // ---- 业务状态（原 MorePartsPack 上的字段搬到这里）----
        /// <summary>天线 prefab：纯 DLL 无 inspector，Load() 中动态构造占位 GameObject，名字匹配原 prefab。</summary>
        public GameObject AntennaPrefab { get; private set; }
        /// <summary>建筑工厂：Load() 中动态构造，含各建筑 GameObject 与成本。</summary>
        public ColonyBuildingFactory ColonyBuildingFactory { get; private set; }
        /// <summary>当前从哪个殖民地发射火箭，null 表示航天中心。</summary>
        public ColonyData SpawnPoint { get; set; }
        /// <summary>跨场景缓存的殖民地数据。</summary>
        public List<ColonyData> ColoniesInfo { get; set; }

        public MorePartsRemixMod()
        {
            Main = this;
        }

        /// <summary>由 ModLoader 在早期调用；此模组无需提前 patch，留空。</summary>
        public override void Early_Load()
        {
        }

        /// <summary>加载入口：等价于原版的 OnEnable，但不碰文件系统路径，全部走基类 ModFolder。</summary>
        public override void Load()
        {
            Main = this;
            Debug.Log("Loading MoreParts Remix Mod!");

            // 1) [止血] BuildPrefabData() 内含大量 AddComponent<自定义 MonoBehaviour>，
            //    在 Remix IL2CPP 主域 + 内嵌 Mono 下对动态程序集类型 AddComponent 会触发 native SIGSEGV
            //    （splash 阶段 "[ARM64 Mods] Starting desktop DLL loader." 后直接崩、无 managed 异常）。
            //    prefab/组件数据本就在 pack 的 MorePartsData ScriptableObject 资产里，无需代码动态构造。
            //    暂时禁用；AntennaPrefab/ColonyBuildingFactory 保持 null，相关功能后续改从 pack 资产读取。
            // BuildPrefabData();

            // 2) 键位绑定；Setup 内部会用本正规 Mod 单例，不再需要手动设置 ModFolder
            KeySettings.Setup();

            // 3) 场景钩子，对应原版 4 个 hook
            SceneHelper.OnWorldSceneLoaded += this.LoadWorld;
            SceneHelper.OnWorldSceneUnloaded += this.UnloadWorld;
            SceneHelper.OnHubSceneLoaded += this.OnHub;
            SceneHelper.OnHomeSceneLoaded += this.OnHome;

            // 4) Harmony patchers 一次性 PatchAll
            //    [止血] 含 AddComponent<自定义 MonoBehaviour> 的 patcher 已整体禁用（见各文件），
            //    仅保留无 AddComponent 的安全 patcher，避免进入场景时再次触发 IL2CPP native 崩溃。
            _harmony = new Harmony(ModIdPatching);
            _harmony.PatchAll();
            Debug.Log("MoreParts Remix Loaded!");
        }

        #region Prefab 数据方案
        /// <summary>
        /// 原版在 ScriptableObject inspector 上配置 AntennaPrefab 与 ColonyBuildingFactory 里的
        /// ColonyBuilding / LaunchPad / VAB / SolarPanel / Refinery 五个 prefab（含组件、MeshRenderer、WorldLoader.holder 等）。
        /// 纯 DLL 不携带 inspector 序列化数据，这里用代码构造等价的 GameObject 骨架：名字严格匹配原 prefab.name，
        /// 并挂上原逻辑依赖的组件（WorldLocation / WorldLoader / StaticWorldObject / AntennaComponent 等）。
        /// 视觉/网格细节（MeshRenderer 材质、子物体层级）无法从代码还原，属于待人工补齐项，见 notes/moreparts-dev-notes.md。
        /// </summary>
        // [止血] 原实现里大量 AddComponent<自定义 MonoBehaviour> 会在 IL2CPP 主域触发 native 崩溃，
        // 整体禁用为空实现，确保编译产物 IL 中不再含这些 AddComponent 调用。
        // prefab 数据后续改为从 pack 的 MorePartsData ScriptableObject 资产读取。
        private void BuildPrefabData()
        {
            // AntennaPrefab / ColonyBuildingFactory 保持 null，相关功能暂时禁用
        }

        private static GameObject BuildAntennaPrefab()
        {
            return null;
        }

        private static GameObject BuildBuildingPrefab(string name, params System.Type[] components)
        {
            return null;
        }
        #endregion

        #region Listeners
        private void OnHome()
        {
            this.ColoniesInfo = null;
        }

        private void LoadWorld()
        {
            // [止血] 同样避免 AddComponent<ColonyManager>/<ResourcesManager>（动态程序集 MonoBehaviour）
            // this._manager = new GameObject("MorepartsManagers");
            // this._manager.AddComponent<ColonyManager>();
            // this._manager.AddComponent<ResourcesManager>();

            KeySettings.AddOnKeyDown_World(KeySettings.Main.Toggle_Center_of_Mass, this.TogggleCenterOfMass);
        }

        private void TogggleCenterOfMass()
        {
            KeySettings.Main.ToggleShowCenterOfMass();
        }

        private void UnloadWorld()
        {
            if (this._manager != null)
            {
                GameObject.Destroy(this._manager);
                this._manager = null;
            }
        }

        private void OnHub()
        {
            if (this.ColoniesInfo != null)
            {
                return;
            }

            List<ColonyData> data;
            FileUtils.LoadWorldPersistent("Colonies.json", out data);
            if (data == null)
            {
                return;
            }

            this.ColoniesInfo = data;
        }
        #endregion
    }
}
