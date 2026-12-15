using System.Collections.Generic;
using MorePartsMod.Buildings;

namespace MorePartsMod
{
    /// <summary>
    /// 兼容门面：旧源码里大量引用 MorePartsPack.Main.SpawnPoint / .ColoniesInfo / .ColonyBuildingFactory，
    /// 保留该静态属性指向正规 Mod 入口 MorePartsRemixMod，避免逐个改 40 个文件。
    /// 此类不再是 ScriptableObject、不再有构造函数、不再有 OnEnable，也没有 MockMod。
    /// </summary>
    public static class MorePartsPack
    {
        public static MorePartsRemixMod Main => MorePartsRemixMod.Main;
    }
}
