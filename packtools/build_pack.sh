#!/usr/bin/env bash
# build_pack.sh — 把两个 Mod DLL 打包成可交付的 SFS Remix Mod 套装。
#
# 注入机制（由 UpdatePackCli/UpdatePack.dll 的 IL 反编译确认，见 notes/packager-injection.md）：
#   .pack 顶层是 JSON；CodeAssembly 字段是单个 base64 字符串 = 单个 DLL 的字节流。
#   UpdatePackCli 只做一件事：把 CodeAssembly 替换为传入 DLL 的全部字节，就地写回 pack。
#   → CodeAssembly 一次只能承载一个程序集。
#
# 两个 DLL 的处理策略（重要，交付默认走此方案）：
#   ModLoader.LoadModList 按 <BaseFolder>/../Mods/<FolderName>/<FolderName>.dll 逐个加载
#   独立目录里的 DLL，每个目录一个 : Mod 入口。因此两个 Mod 以「DLL 安装方式」分发时，
#   保持两个独立 DLL，分别放进各自的 Mod 目录即可，二者都会被实例化，互不干扰。
#   build_pack.sh 默认只负责：
#     1) 验证两个 DLL 是有效 PE；
#     2) 以「主 DLL」注入生成 pack（主 DLL = 第二个参数，默认 MorePartsRemix）；
#     3) 把两个独立 DLL 一并复制到交付目录，供 DLL 方式安装。
#   若确实要把两个程序集合进同一个 CodeAssembly，需 IL 合并（packtools/MergeAsm.cs，实验性），
#   但 ModLoader 每个程序集只取 FirstOrDefault 一个 : Mod 入口 —— 另一个入口不会实例化。
#   故「双 DLL 合并进单 pack」仅作备选，不推荐；脚本留出 --merge 分支供后续真 DLL 验证。
#
# 用法:
#   build_pack.sh <DLL_A> <DLL_B> [--base <base.pack>] [--out <out.pack>] \
#                [--deliver <dir>] [--primary A|B] [--android-from windows|mac|none] [--merge]
#   默认:
#     base  = /root/.dsh/attachments/.../moreparts.pack （只读原件，绝不修改）
#     out   = /root/workspace/sfsanalysis/work/packout/SFSRemix-Mods-VirtualKeyboard+MoreParts.pack
#     deliver = /sdcard/Download/DSH-Go
#   注入主 DLL（进 CodeAssembly）默认取 DLL_B（MorePartsRemix）；可用 --primary A|B 改。
#
# Android 适配：默认把 WindowsBuild 字节复制到 AndroidBuild（--android-from windows），
#   让 pack 在 SFS Remix 安卓版里被识别、prefab 资产可加载；dll 仍走 Remix 的
#   ModLoader/CodeAssembly 通道。可用 --android-from mac|none 覆盖。见笔记第 7 节。
set -euo pipefail

PACKTOOLS="$(cd "$(dirname "$0")" && pwd)"
SFSROOT="$(dirname "$PACKTOOLS")"
INJECT="$PACKTOOLS/inject_pack.py"
DEFAULT_BASE="/root/.dsh/attachments/v1/files/68/684fa32dbdbf451c70df62eb5a3fb5ad3a5898e0e8cad919692f70492436a205/moreparts.pack"
DEFAULT_OUT="$SFSROOT/work/packout/SFSRemix-Mods-VirtualKeyboard+MoreParts.pack"
DEFAULT_DELIVER="/sdcard/Download/DSH-Go"

usage() { sed -n '2,40p' "$0"; }

if [ $# -lt 2 ]; then usage; exit 2; fi
DLL_A="$1"; DLL_B="$2"; shift 2
BASE="$DEFAULT_BASE"; OUT="$DEFAULT_OUT"; DELIVER="$DEFAULT_DELIVER"; PRIMARY="B"; MERGE=0
ANDROID_FROM="windows"
while [ $# -gt 0 ]; do
  case "$1" in
    --base)         BASE="$2"; shift 2 ;;
    --out)          OUT="$2"; shift 2 ;;
    --deliver)      DELIVER="$2"; shift 2 ;;
    --primary)      PRIMARY="$2"; shift 2 ;;
    --android-from) ANDROID_FROM="$2"; shift 2 ;;
    --merge)   MERGE=1; shift ;;
    *) echo "未知参数: $1" >&2; usage; exit 2 ;;
  esac
done

for dll in "$DLL_A" "$DLL_B"; do
  [ -f "$dll" ] || { echo "找不到 DLL: $dll" >&2; exit 2; }
  HD=$(od -An -tx1 -N2 "$dll" | tr -d ' \n')
  [ "$HD" = "4d5a" ] || { echo "不是有效 PE DLL(MZ): $dll" >&2; exit 2; }
done
[ -f "$BASE" ] || { echo "找不到基版 pack: $BASE" >&2; exit 2; }

primary="$DLL_B"; [ "$PRIMARY" = "A" ] && primary="$DLL_A"
echo "[1/3] 基版 pack : $BASE"
echo "      注入主 DLL: $primary  (CodeAssembly 单程序集)"
echo "      Android 适配: AndroidBuild <- ${ANDROID_FROM}Build (--android-from $ANDROID_FROM)"
if [ "$MERGE" -eq 1 ]; then
  echo "      --merge: 需先用 packtools/MergeAsm.cs 生成合并 DLL，再以合并 DLL 作为注入主 DLL。"
  echo "      注意合并后仅一个 : Mod 入口生效，详见笔记；此处仍按单 DLL 注入执行。"
fi
python3 "$INJECT" --android-from "$ANDROID_FROM" "$BASE" "$primary" "$OUT"

echo "[2/3] 生成交付目录清单:"
echo "      pack : $OUT"
echo "      DLL_A: $DLL_A"
echo "      DLL_B: $DLL_B"
# DLL 方式安装：Mods/<ModName>/<ModName>.dll（两个不同目录）
STAGE="$SFSROOT/work/packout/dlls"
mkdir -p "$STAGE/VirtualKeyboard" "$STAGE/MorePartsRemix"
cp -f "$DLL_A" "$STAGE/VirtualKeyboard/VirtualKeyboard.dll"
cp -f "$DLL_B" "$STAGE/MorePartsRemix/MorePartsRemix.dll"
echo "      暂存 Mod 目录: $STAGE/{VirtualKeyboard,MorePartsRemix}/"

echo "[3/3] 交付脚本: packtools/deliver.sh  目标目录: $DELIVER"
echo "完成。DLL 就绪后运行 deliver.sh 复制到 $DELIVER。"
exit 0
