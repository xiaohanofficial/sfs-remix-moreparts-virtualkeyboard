#!/usr/bin/env python3
"""用 Mono.Cecil 反汇编指定类型的方法 IL。
用法: python3 cecil_ildump.py <dll> <TypeFullName> [MethodName ...]
通过 mono 运行（需要 Mono.Cecil.dll 在同目录）。
"""
import sys, os
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
# Mono.Cecil 是 .NET dll，用 pythonnet 不可用；改为生成一个 C# 源文件并调用 mcs 编译
# 这里仅作说明占位，实际逻辑见 cecil_ildump.cs
print("Use cecil_ildump.cs compiled with mcs -r:Mono.Cecil.dll")
