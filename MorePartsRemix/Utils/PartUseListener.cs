using System;
using System.Reflection;
using SFS.Parts;

namespace MorePartsMod.Utils
{
    /// <summary>
    /// onPartUsed 监听器的兼容性封装（反射版，零 UnityAction&lt;T&gt; MemberRef）。
    /// 背景：SFS Remix 的 IL2CPP interop 运行时缺少
    /// UnityEngine.Events.UnityAction`1[SFS.Parts.UsePartData]::.ctor，
    /// 编译器直接生成的 new UnityAction&lt;UsePartData&gt;(method) 会在克隆部件/prefab 时抛
    /// MissingMethodException（原日志 182 次，栈在 Object.Instantiate → PartsLoader.CreatePart）。
    /// 本类完全用反射按运行时真实委托类型构造回调，产出 DLL 不再引用该 ctor token；
    /// 任何反射/委托异常都被吞掉，单个部件最多不响应"使用"，不再刷异常/崩溃。
    /// </summary>
    public static class PartUseListener
    {
        private static FieldInfo GetField()
        {
            try { return typeof(Part).GetField("onPartUsed", BindingFlags.Public | BindingFlags.Instance); }
            catch { return null; }
        }

        private static MethodInfo FindListenerMethod(object evt, string name)
        {
            if (evt == null) return null;
            foreach (MethodInfo m in evt.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance))
            {
                if (m.Name != name) continue;
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length != 1 || !typeof(Delegate).IsAssignableFrom(ps[0].ParameterType)) continue;
                return m;
            }
            return null;
        }

        /// <summary>注册 void(UsePartData) 回调，反射构造真实委托类型，异常全吞。</summary>
        public static void Add(Part part, Action<UsePartData> callback)
        {
            if (part == null || callback == null) return;
            try
            {
                FieldInfo field = GetField();
                if (field == null) return;
                object evt = field.GetValue(part);
                MethodInfo add = FindListenerMethod(evt, "AddListener");
                if (add == null) return;
                Type delegateType = add.GetParameters()[0].ParameterType;
                Delegate d = Delegate.CreateDelegate(delegateType, callback.Target, callback.Method);
                add.Invoke(evt, new object[] { d });
            }
            catch (Exception) { }
        }

        /// <summary>移除监听，与 Add 对称；同样容错。</summary>
        public static void Remove(Part part, Action<UsePartData> callback)
        {
            if (part == null || callback == null) return;
            try
            {
                FieldInfo field = GetField();
                if (field == null) return;
                object evt = field.GetValue(part);
                MethodInfo remove = FindListenerMethod(evt, "RemoveListener");
                if (remove == null) return;
                Type delegateType = remove.GetParameters()[0].ParameterType;
                Delegate d = Delegate.CreateDelegate(delegateType, callback.Target, callback.Method);
                remove.Invoke(evt, new object[] { d });
            }
            catch (Exception) { }
        }
    }
}
