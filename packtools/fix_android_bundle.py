#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
fix_android_bundle.py — 修复 pack 内 AndroidBuild(UnityFS) 的三字段，使其被 Remix 1.6 识别：
  BundleFile.version_engine / version_player = 6000.1.17f1
  SerializedFile.version = 6000.1.17f1
  SerializedFile._m_target_platform = 13  (Android)
同时可选注入 CodeAssembly。
用法:
  PYTHONPATH=/root/workspace/pylibs python3 fix_android_bundle.py <pack> [--code <dll>] [--out <pack>]
"""
import sys, json, base64, argparse, os
import UnityPy

def fix(blob):
    env = UnityPy.load(blob)
    f = list(env.files.values())[0]
    # UnityPy BundleFile 字段
    for attr in ('version_engine', 'version_player'):
        try:
            if hasattr(f, attr): setattr(f, attr, '6000.1.17f1')
        except Exception:
            pass
    for obj in env.objects:
        if obj.type.name == 'SerializedFile':
            try:
                sf = obj.read()
                sf.set_version('6000.1.17f1')
                sf._m_target_platform = 13
                sf.save()
            except Exception as e:
                print('  SerializedFile fix skipped:', e, file=sys.stderr)
    return list(env.files.values())[0].save(packer='original')

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('pack')
    ap.add_argument('--code', help='可选：注入新的 CodeAssembly DLL 路径')
    ap.add_argument('--out', help='输出 pack，默认就地覆盖')
    a = ap.parse_args()
    d = json.load(open(a.pack, encoding='utf-8'))
    d['AndroidBuild'] = base64.b64encode(fix(base64.b64decode(d['AndroidBuild']))).decode('ascii')
    if a.code:
        dll = open(a.code, 'rb').read()
        assert dll[:2] == b'MZ', 'not a PE dll'
        d['CodeAssembly'] = base64.b64encode(dll).decode('ascii')
        print('CodeAssembly injected:', len(dll), 'bytes')
    out = a.out or a.pack
    with open(out, 'w', encoding='utf-8') as f:
        json.dump(d, f, separators=(',', ':'), ensure_ascii=False)
    print('fixed:', out, os.path.getsize(out), 'bytes')

if __name__ == '__main__':
    main()
