using ModLoader;
using SFS.Input;
using SFS.IO;
using SFS.Parsers.Json;
using UnityEngine;

namespace MorePartsMod
{
    public class KeySettings : ModKeybindings
    {
        public static KeySettings Main;

        public KeybindingsPC.Key Toggle_Telecommunication_Dish = KeyCode.Y;
        public KeybindingsPC.Key Open_Colony = KeyCode.U;
        public KeybindingsPC.Key Toggle_Telecommunication_Lines = KeyCode.I;
        public KeybindingsPC.Key Toggle_Center_of_Mass = KeyCode.F2;
        public KeybindingsPC.Key Insert_Colony_Resources = KeyCode.J;
        public KeybindingsPC.Key Extract_Colony_Resources = KeyCode.K;
        public bool Show_Telecommunication_lines = true;
        public bool Show_center_of_mass = false;

        public static void Setup()
        {
            // 原来是 MorePartsPack.Main.Mod（假 Mod），改为正规入口单例；
            // ModFolder 由 ModLoader 注入到 MorePartsRemixMod，无需再手动设置路径。
            Main = SetupKeybindings<KeySettings>(MorePartsRemixMod.Main);
        }

        public override void CreateUI()
        {
            KeySettings keySettings = new KeySettings(); // default keybindings
            base.CreateUI_Text("更多零件模组");
            base.CreateUI_Keybinding(Toggle_Telecommunication_Dish, keySettings.Toggle_Telecommunication_Dish, "切换通信天线");
            base.CreateUI_Keybinding(Open_Colony, keySettings.Open_Colony, "打开殖民地菜单");
            base.CreateUI_Keybinding(Toggle_Telecommunication_Lines, keySettings.Toggle_Telecommunication_Lines, "切换通信线路");
            base.CreateUI_Keybinding(Toggle_Center_of_Mass, keySettings.Toggle_Center_of_Mass, "切换质心显示");
            base.CreateUI_Keybinding(Insert_Colony_Resources, keySettings.Insert_Colony_Resources, "向殖民地存入资源");
            base.CreateUI_Keybinding(Extract_Colony_Resources, keySettings.Extract_Colony_Resources, "从殖民地取出资源");

        }

        public void ToggleShowTelecommunicationLines()
        {
            this.Show_Telecommunication_lines = !this.Show_Telecommunication_lines;
            this.Save();
        }

        public void ToggleShowCenterOfMass()
        {
            this.Show_center_of_mass = !this.Show_center_of_mass;
            this.Save();
        }

        private void Save()
        {
            string text = JsonWrapper.ToJson(this, true);
            this.GetPath(MorePartsRemixMod.Main).WriteText(text);
        }

        private FilePath GetPath(Mod Mod)
        {
            // Must match the file ModKeybindings.Load reads, otherwise the toggles are lost on restart.
            return new FolderPath(Mod.ModFolder).ExtendToFile("keybindings.txt");
        }
    }
}
