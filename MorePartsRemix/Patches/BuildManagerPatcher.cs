using HarmonyLib;
using MorePartsMod.UI;
using SFS;
using SFS.Builds;
using SFS.Input;
using SFS.Parts.Modules;
using SFS.UI;
using SFS.UI.ModGUI;
using UnityEngine;
namespace MorePartsMod.Patches
{
    [HarmonyPatch(typeof(BuildManager), "Start")]
    class BuildManagerStart
    {
        private static BuildingColonyGUI _ui;

        [HarmonyPostfix]
        public static void Postfix()
        {
            // [止血] 禁用 AddComponent<BuildingColonyGUI>（动态程序集 MonoBehaviour 会触发 IL2CPP native 崩溃）
            // 建造界面殖民地按钮功能暂时禁用，待改从 pack 资产读取后再恢复。
            return;
        }

    }

    [HarmonyPatch(typeof(BuildManager), "Launch")]
    class BuildManagerLaunch
    {

        [HarmonyPrefix]
        public static bool Prefix(BuildManager __instance)
        {
            if (MorePartsPack.Main.SpawnPoint == null)
            {
                return true;
            }

            double resourcesWeight = 0;
            ResourceModule[] resources = __instance.buildGrid.activeGrid.partsHolder.GetModules<ResourceModule>();
            foreach (ResourceModule resource in resources)
            {
                if (IsSpecialResource(resource.resourceType.name))
                {
                    resource.resourcePercent.Value = 0;
                }

                if(resource.resourceType.resourceMass > 0)
                {
                    resourcesWeight += (resource.wetMass.Value - (resource.wetMass.Value * resource.dryMassPercent.Value)) * resource.resourcePercent.Value;
                }
            }

            double rocketMass = __instance.buildMenus.statsDrawer.mass - resourcesWeight;

            if (rocketMass > MorePartsPack.Main.SpawnPoint.GetResource(MorePartsTypes.ROCKET_MATERIAL))
            {
                ShowMenu("殖民地火箭材料不足: " + MorePartsPack.Main.SpawnPoint.name, "确定");
                return false;
            }

            MorePartsPack.Main.SpawnPoint.TakeResource(MorePartsTypes.ROCKET_MATERIAL, rocketMass);

            return true;
        }

        private static void ShowMenu(string text, string option)
        {
            SizeSyncerBuilder.Carrier sizeSync;
            ButtonBuilder[] array = new ButtonBuilder[1];
            new SizeSyncerBuilder(out sizeSync).HorizontalMode(SizeMode.MaxChildSize);
            array[0] = ButtonBuilder.CreateButton(sizeSync, () => option, null, CloseMode.Stack);
            MenuGenerator.ShowChoices(() => text, array);
        }

        private static bool IsSpecialResource(string resourceName)
        {
            if (resourceName == MorePartsTypes.ROCKET_MATERIAL)
            {
                return true;
            }

            if (resourceName == MorePartsTypes.ELECTRONIC_COMPONENT)
            {
                return true;
            }

            if (resourceName == MorePartsTypes.CONSTRUCTION_MATERIAL)
            {
                return true;
            }

            if (resourceName == MorePartsTypes.MATERIAL)
            {
                return true;
            }

            return false;
        }
    }


}
