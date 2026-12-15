#!/usr/bin/env python3
# inject_pack.py — SFS Remix .pack CodeAssembly 注入器 + Android 适配
#
# 等价复刻 UpdatePackCli/UpdatePack.dll 的 Program.<Main>$ 逻辑（Cecil IL 已确认）：
#   1) File.ReadAllText(packPath)
#   2) JsonConvert.DeserializeObject<AssetBundlePack>(json)
#   3) File.ReadAllBytes(dllPath)  -> pack.CodeAssembly
#   4) JsonConvert.SerializeObject(pack)
#   5) File.WriteAllText(packPath, json)
#
# AssetBundlePack 字段（工具侧 UpdatePackCli/Assembly-CSharp.dll 与游戏侧
# modruntime/SfsGame.Bindings.dll 的 SFS.Parts.CustomAssetsPacksLoader/AssetBundlePack 均已确认）:
#   byte[] MacBuild; byte[] WindowsBuild; byte[] AndroidBuild; byte[] IOS_Build; byte[] CodeAssembly;
# Newtonsoft 把 byte[] <-> base64 字符串自动互转，无需 UnityFS 工具。
#
# Android 适配（lead m00210 / 用户澄清）：
#   - 目标环境是 SFS Remix 安卓版；dll 走 Remix 的 ModLoader/CodeAssembly 通道，
#     不依赖原版游戏安卓版的 dll 加载能力（Google 政策禁止）。
#   - "勾选适配安卓" = AndroidBuild 字段非空 -> Remix 安卓客户端才加载 pack 里的 prefab 资产。
#   - 本脚本默认将 WindowsBuild 字节复制到 AndroidBuild (--android-from windows)。
#     依据见 notes/packager-injection.md 第 7 节：三个 build 都是同一批 UnityFS 2D prefab/sprite，
#     工具侧 get_Data() 直接返回 WindowsBuild 也佐证 bundle 可跨平台加载。
#   - --android-from none 关闭自动填充，保留原始 null。
#
# 用法:
#   inject_pack.py [--android-from windows|mac|none] <base.pack> <injected.dll> <out.pack>
#   inject_pack.py --merge <base.pack> <merged.dll> <out.pack>   # 双 DLL 合并模式（见 merge_dll.py）
#
# 注意：本脚本不会修改输入 pack；输出写入 out.pack。
import sys, json, base64, os, hashlib

def load_pack(path):
    with open(path, 'r', encoding='utf-8') as f:
        return json.loads(f.read())

def inject(data, dll_bytes, android_from='windows'):
    # Newtonsoft.Json: byte[] <-> base64 string。整段 DLL 字节写入 CodeAssembly。
    data['CodeAssembly'] = base64.b64encode(dll_bytes).decode('ascii')
    # Android 适配：AndroidBuild 为 null 时用 WindowsBuild（或 MacBuild）副本填充。
    if android_from in ('windows', 'mac'):
        src = 'WindowsBuild' if android_from == 'windows' else 'MacBuild'
        if data.get('AndroidBuild') is None and data.get(src):
            data['AndroidBuild'] = data[src]
    return data

def serialize(data):
    # Newtonsoft 默认紧凑输出；保留 JSON 原始字段顺序。
    return json.dumps(data, separators=(',', ':'), ensure_ascii=False)

def sha256(b):
    return hashlib.sha256(b).hexdigest()[:16]

def main(argv):
    merge = False
    android_from = 'windows'
    if argv and argv[0] == '--merge':
        merge = True
        argv = argv[1:]
    if argv and argv[0] == '--android-from':
        if len(argv) < 2 or argv[1] not in ('windows', 'mac', 'none'):
            print('错误: --android-from 取值须为 windows|mac|none', file=sys.stderr)
            return 2
        android_from = argv[1]
        argv = argv[2:]
    if len(argv) != 3:
        print('用法: inject_pack.py [--android-from windows|mac|none] <base.pack> <dll> <out.pack>', file=sys.stderr)
        print('      inject_pack.py --merge <base.pack> <merged.dll> <out.pack>', file=sys.stderr)
        return 2
    base_pack, dll, out = argv
    for p in (base_pack, dll):
        if not os.path.isfile(p):
            print('找不到文件: ' + p, file=sys.stderr)
            return 2
    dll_bytes = open(dll, 'rb').read()
    if dll_bytes[:2] != b'MZ':
        print('警告: %s 不是 PE DLL (MZ 头缺失)' % dll, file=sys.stderr)
    data = load_pack(base_pack)
    old = base64.b64decode(data.get('CodeAssembly') or '')
    print('基版 CodeAssembly: %d 字节 sha256=%s' % (len(old), sha256(old)))
    print('基版 AndroidBuild : %s' % ('null' if data.get('AndroidBuild') is None else '%d 字节' % len(base64.b64decode(data['AndroidBuild']))))
    data = inject(data, dll_bytes, android_from)
    os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True)
    with open(out, 'w', encoding='utf-8') as f:
        f.write(serialize(data))
    # 输出自检：重新解析 + base64 往返一致 + AndroidBuild 状态确认。
    chk = json.load(open(out, encoding='utf-8'))
    back = base64.b64decode(chk['CodeAssembly'])
    assert back == dll_bytes, '写回校验失败'
    andr = chk.get('AndroidBuild')
    print('注入 DLL     : %d 字节 sha256=%s' % (len(dll_bytes), sha256(dll_bytes)))
    print('输出 pack    : %s (%d 字节)' % (out, os.path.getsize(out)))
    print('字段         : ' + ', '.join(chk.keys()))
    if andr is None:
        print('AndroidBuild : null (--android-from none)')
    else:
        ab = base64.b64decode(andr)
        wb = base64.b64decode(chk['WindowsBuild']) if chk.get('WindowsBuild') else b''
        print('AndroidBuild : %d 字节, 与 WindowsBuild 相同=%s' % (len(ab), ab == wb))
    print('自检         : JSON OK, CodeAssembly 往返一致')
    return 0

if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
