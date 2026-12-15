using HarmonyLib;
using MorePartsMod.Parts;
using SFS.World;

namespace MorePartsMod.Patches
{
    [HarmonyPatch(typeof(Rocket), "Awake")]
    class RocketPatcher
    {
        [HarmonyPostfix]
        public static void Postfix(Rocket __instance)
        {
            // [止血] 禁用 AddComponent<CenterOfMassDebug>（动态程序集 MonoBehaviour 触发 IL2CPP native 崩溃）
            return;
        }
    }
}
