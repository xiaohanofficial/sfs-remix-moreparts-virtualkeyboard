#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
build_android_pack.py — 用 UnityPy 把 Windows/Mac 版 .pack 的 bundle 转成真正的 Android bundle。

背景：
  .pack 是 JSON，含 MacBuild/WindowsBuild/AndroidBuild/IOS_Build/CodeAssembly。
  官方 Toolkit 的 AndroidBuild 是 Unity BuildTarget.Android 单独导出的 UnityFS bundle。
  Windows bundle 里有 Windows 专用的 DXT1/DXT5(TextureFormat 10/12) 纹理，
  Android 的 GLES 读不了；单纯把 WindowsBuild 复制到 AndroidBuild 是"能跑但不严格"。

本脚本做的事（无需 Unity，直接在 proot 的 Python 里跑）：
  1. 用 UnityPy 解析源 bundle（默认 WindowsBuild）
  2. 把 DXT1(10)->ETC2_RGB(45)、DXT5(12)->ETC2_RGBA8(47) 转码
     （RGBA32=3 / RGB24=4 是未压缩格式，Android 通用，不动）
  3. UnityPy 重新序列化成 UnityFS bundle（保留全部 835 个对象和脚本引用）
  4. 写进 pack 的 AndroidBuild 字段；CodeAssembly 注入新的 dll
  5. JSON 序列化输出新 .pack

用法:
  python3 build_android_pack.py <base.pack> <injected.dll> <out.pack>
      [--source windows|mac]      # 从哪个 bundle 转，默认 windows
      [--no-convert]              # 不转纹理，仅原样复制（等价旧 inject_pack.py）
      [--stats]                   # 打印转换统计
"""
import sys, json, base64, os, argparse
try:
    import UnityPy
    from UnityPy.enums import TextureFormat as TF
except ImportError:
    sys.exit("需要 UnityPy: pip3 install UnityPy")

# Windows 专用 -> Android GLES 可读。ETC2 是 GLES3 强制支持，最稳。
CONVERT_MAP = {
    int(TF.DXT1): int(TF.ETC2_RGB),        # 10 -> 45
    int(TF.DXT5): int(TF.ETC2_RGBA8),      # 12 -> 47
}


def load_pack(path):
    with open(path, 'r', encoding='utf-8') as f:
        return json.loads(f.read())


def convert_bundle(b64str, do_convert=True, stats=False):
    blob = base64.b64decode(b64str)
    env = UnityPy.load(blob)
    changed = 0
    if do_convert:
        for obj in env.objects:
            if obj.type.name != 'Texture2D':
                continue
            data = obj.read()
            src = int(data.m_TextureFormat)
            if src in CONVERT_MAP:
                try:
                    img = data.image                       # 解码为 PIL.Image
                    data.set_image(img, target_format=CONVERT_MAP[src])
                    data.save()
                    changed += 1
                    if stats:
                        print('  转码 fmt %d->%d  %s %s' % (
                            src, CONVERT_MAP[src], getattr(data, 'm_Name', '?'), img.size))
                except Exception as e:
                    print('  警告: 纹理 %s 转码失败: %s' % (getattr(data, 'm_Name', '?'), e),
                          file=sys.stderr)
    # 重新序列化（packer=original 保留原压缩方式）
    f = list(env.files.values())[0]
    out = f.save(packer='original')
    return base64.b64encode(out).decode('ascii'), changed, len(blob), len(out)


def main(argv):
    ap = argparse.ArgumentParser()
    ap.add_argument('base_pack')
    ap.add_argument('injected_dll')
    ap.add_argument('out_pack')
    ap.add_argument('--source', choices=['windows', 'mac'], default='windows')
    ap.add_argument('--no-convert', action='store_true')
    ap.add_argument('--stats', action='store_true')
    a = ap.parse_args(argv)

    data = load_pack(a.base_pack)
    src_key = 'WindowsBuild' if a.source == 'windows' else 'MacBuild'
    if not data.get(src_key):
        sys.exit('源 pack 没有 %s 字段' % src_key)

    print('源 bundle: %s' % src_key)
    android_b64, changed, n0, n1 = convert_bundle(data[src_key], not a.no_convert, a.stats)
    print('AndroidBuild: %d -> %d bytes, 转码纹理 %d 个' % (n0, n1, changed))

    dll = open(a.injected_dll, 'rb').read()
    if dll[:2] != b'MZ':
        print('警告: 注入文件不是 PE DLL', file=sys.stderr)
    data['AndroidBuild'] = android_b64
    data['CodeAssembly'] = base64.b64encode(dll).decode('ascii')

    os.makedirs(os.path.dirname(os.path.abspath(a.out_pack)), exist_ok=True)
    with open(a.out_pack, 'w', encoding='utf-8') as f:
        json.dump(data, f, separators=(',', ':'), ensure_ascii=False)

    # 自检
    chk = json.load(open(a.out_pack, encoding='utf-8'))
    assert base64.b64decode(chk['CodeAssembly']) == dll, 'CodeAssembly 写回校验失败'
    e2 = UnityPy.load(base64.b64decode(chk['AndroidBuild']))
    fmt = {}
    for o in e2.objects:
        if o.type.name == 'Texture2D':
            k = int(o.read_typetree().get('m_TextureFormat'))
            fmt[k] = fmt.get(k, 0) + 1
    print('输出 pack: %s (%d bytes)' % (a.out_pack, os.path.getsize(a.out_pack)))
    print('对象数: %d, 纹理格式分布: %s' % (len(e2.objects), fmt))
    print('校验: JSON OK, CodeAssembly 往返一致, AndroidBuild 可解析')


if __name__ == '__main__':
    main(sys.argv[1:])
