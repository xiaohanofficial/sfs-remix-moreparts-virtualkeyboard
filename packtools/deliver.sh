#!/usr/bin/env bash
# deliver.sh — 把最终 .pack 和两个独立 DLL 复制到手机交付目录。
#
# 目标目录（AGENTS.md 约定）: /sdcard/Download/DSH-Go/
# 输出文件:
#   SFSRemix-Mods-VirtualKeyboard+MoreParts.pack   ← 注入好的 pack（CodeAssembly = 主 DLL）
#   VirtualKeyboard.dll / MorePartsRemix.dll         ← 两个独立 DLL，供 Mods/ 目录方式安装
#   Mods/VirtualKeyboard/VirtualKeyboard.dll          ← 按 ModLoader 约定预先摆好目录结构
#   Mods/MorePartsRemix/MorePartsRemix.dll
#
# ModLoader 目录约定（lead 反编译 ModLoader.LoadModList 确认，见 notes/packager-injection.md）：
#   Mods/<FolderName>/<FolderName>.dll，每个子目录一个 : Mod 入口，两个 Mod 都会被实例化。
#
# 用法:
#   deliver.sh <pack> <dllA> <dllB> [deliver_dir]
#   默认 deliver_dir = /sdcard/Download/DSH-Go
# 注意：本脚本只复制新文件，不删除交付目录里已有的用户文件。
set -euo pipefail
[ $# -ge 3 ] || { echo "用法: deliver.sh <pack> <dllA> <dllB> [deliver_dir]" >&2; exit 2; }
PACK="$1"; DLL_A="$2"; DLL_B="$3"; DEST="${4:-/sdcard/Download/DSH-Go}"
for f in "$PACK" "$DLL_A" "$DLL_B"; do
  [ -f "$f" ] || { echo "找不到文件: $f" >&2; exit 2; }
done
mkdir -p "$DEST/Mods/VirtualKeyboard" "$DEST/Mods/MorePartsRemix"

PACK_NAME="SFSRemix-Mods-VirtualKeyboard+MoreParts.pack"
cp -f "$PACK"              "$DEST/$PACK_NAME"
cp -f "$DLL_A"             "$DEST/VirtualKeyboard.dll"
cp -f "$DLL_B"             "$DEST/MorePartsRemix.dll"
cp -f "$DLL_A"             "$DEST/Mods/VirtualKeyboard/VirtualKeyboard.dll"
cp -f "$DLL_B"             "$DEST/Mods/MorePartsRemix/MorePartsRemix.dll"

echo "已交付到 $DEST :"
ls -l "$DEST/$PACK_NAME" "$DEST/VirtualKeyboard.dll" "$DEST/MorePartsRemix.dll" \
      "$DEST/Mods/VirtualKeyboard/VirtualKeyboard.dll" "$DEST/Mods/MorePartsRemix/MorePartsRemix.dll"
echo "安装提示: DLL 方式 → 复制 Mods/ 下两个子目录到游戏的 Mods 根目录；"
echo "          pack 方式 → 用注入好的 pack 替换原 moreparts.pack。"
