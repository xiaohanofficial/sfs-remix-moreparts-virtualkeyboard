#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
localize_bundle.py — 汉化 moreparts.pack 中 bundle 内的玩家可见文本。
只改 MonoBehaviour typetree 里 displayName/description/elements.label/pickCategoryName
下的 TranslatableName 字面文本。以下保持英文（可能是翻译 key 或资源/存档标识）：
  Mass_Unit / Landing_Leg_Expanded / Basic_Parts / None / 空串
不触碰 variableName / saves.name / m_Name / tags / input 等程序标识符。
用法:
  PYTHONPATH=/root/workspace/pylibs python3 localize_bundle.py <in.pack> <out.pack>
"""
import sys, json, base64, collections
import UnityPy

# 玩家可见文本翻译表（displayName / description / elements.label）
T = {
    # --- 零件/类别显示名 ---
    'Antenna': '天线',
    'AutoLander': '自动着陆器',
    'Caterpillar': '履带',
    'Construction Cargo': '建筑材料货舱',
    'Construction Material': '建筑材料',
    'Electronic Cargo': '电子元件货舱',
    'Electronic Component': '电子元件',
    'Excavator': '挖掘机',
    'GeoEye': '地质眼',
    'Hinge': '铰链',
    'Material': '材料',
    'Material Cargo': '材料货舱',
    'More Parts': '更多零件',
    'Parts Cargo': '零件货舱',
    'Piston': '活塞',
    'Rocket Material': '火箭材料',
    'Rotor': '旋翼',
    'Telecommunication Dish': '通信天线',
    'Weather balloon': '气象气球',
    'Wing': '机翼',
    # --- 属性滑条/标签 ---
    'Lenght': '长度',
    'Width': '宽度',
    'Height': '高度',
    'Incidence': '迎角',
    'Stall': '失速',
    'Coefficient': '系数',
    'RPMs': '转速',
    'Show lines': '显示线路',
    'Max Opening': '最大开合角度',
    'Opening Velocity': '开合速度',
    'Max Angular Velocity': '最大角速度',
    'Target Landing Speed': '目标着陆速度',
    'Trigger Threshold': '触发阈值',
    # --- 描述文本 ---
    '\tRotating turbine/rotor — spins at RPM based on throttle input (helicopters, wind turbines)':
        '旋转涡轮/旋翼 —— 随油门按转速旋转（直升机、风力机）',
    'Aircraft wing with lift/drag — generates aerodynamic forces; flap control via Q/E keys for pitch':
        '飞机机翼（升力/阻力）—— 产生气动力，Q/E 键控制襟翼调整俯仰',
    'Allow transport construction materials': '可运输建筑材料',
    'Allow transport electronic components': '可运输电子元件',
    'Allow transport of material. this part is needed to extract resources from the surface':
        '可运输材料，从地表开采资源时需要此部件',
    'Allow transport rocket parts': '可运输火箭零件',
    'Articulated joint — rotates between open/closed states': '铰接部件 —— 在打开/关闭状态间转动',
    'Autopilot for spacecraft landing — keeps physics active during auto-landing sequences':
        '航天器自动着陆驾驶 —— 自动着陆过程中保持物理模拟',
    'Buoyant balloon part — adjusts lift/drag based on inflation state for atmospheric flight':
        '浮力气球部件 —— 根据充气状态调整升力/阻力，用于大气飞行',
    'Move things!': '让物体动起来！',
    'Network relay antenna — maintains rocket control via ARPANET satellite constellation when connected':
        '网络中继天线 —— 连接后通过 ARPANET 卫星星座维持火箭控制',
    'Orbital geology scanner (GeoEye) — detects resource deposits and planet data when active':
        '轨道地质扫描仪（地质眼）—— 工作时探测资源矿藏与行星数据',
    'Resource harvesting arm — extracts materials from planet surface deposits with opening animation':
        '资源采集臂 —— 以开合动画从行星表面矿藏提取材料',
    'Tracked wheel locomotion — controls tank-style treads with traction, power, and animation':
        '履带行走机构 —— 控制坦克式履带，可调牵引力、功率与动画',
}
KEEP = {'Mass_Unit', 'Landing_Leg_Expanded', 'Basic_Parts', 'None', ''}

def translate_tree(obj, stats):
    t = obj.read_typetree()
    changed = False
    def walk(x, path=''):
        nonlocal changed
        if isinstance(x, dict):
            for k, v in list(x.items()):
                if k == 'TranslatableName' and isinstance(v, str) and v in T and v not in KEEP:
                    x[k] = T[v]
                    changed = True
                    stats[v] += 1
                walk(v, path + '.' + str(k))
        elif isinstance(x, list):
            for v in x:
                walk(v, path)
    walk(t)
    if changed:
        obj.save_typetree(t)
    return changed

def main():
    src, dst = sys.argv[1], sys.argv[2]
    data = json.load(open(src, encoding='utf-8'))
    env = UnityPy.load(base64.b64decode(data['AndroidBuild']))
    stats = collections.Counter()
    n = 0
    for o in env.objects:
        if o.type.name == 'MonoBehaviour' and translate_tree(o, stats):
            n += 1
    blob = list(env.files.values())[0].save(packer='original')
    data['AndroidBuild'] = base64.b64encode(blob).decode('ascii')
    with open(dst, 'w', encoding='utf-8') as f:
        json.dump(data, f, separators=(',', ':'), ensure_ascii=False)
    print('localized objects:', n, 'strings:', sum(stats.values()))
    for s, c in stats.most_common():
        print(' ', c, repr(s), '->', repr(T[s]))

if __name__ == '__main__':
    main()
