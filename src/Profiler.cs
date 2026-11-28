using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;

namespace SRRFastLoad
{
    // Debug only (config: Debug.Profile). Wraps every SRR method with a timer and logs
    // the slowest ones after SRR's startup load. "self" excludes time spent in other
    // profiled SRR methods called from inside; "total" includes it.
    static class Profiler
    {
        static readonly Dictionary<MethodBase, long[]> stats = new Dictionary<MethodBase, long[]>();
        static readonly Stack<long> childTicks = new Stack<long>();

        public static void Install(Harmony harmony, Assembly srr)
        {
            var prefix = new HarmonyMethod(typeof(Profiler), nameof(Prefix));
            var postfix = new HarmonyMethod(typeof(Profiler), nameof(Postfix));
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public |
                                     BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            int count = 0;
            foreach (var type in AccessTools.GetTypesFromAssembly(srr))
            {
                if (type.IsGenericTypeDefinition) continue;
                foreach (var m in type.GetMethods(all))
                {
                    if (m.IsAbstract || m.IsGenericMethodDefinition || m.GetMethodBody() == null) continue;
                    if (m.Name == "Update" || m.Name == "LateUpdate" || m.Name == "FixedUpdate" || m.Name == "OnGUI") continue;
                    if (Harmony.GetPatchInfo(m) != null) continue; // leave our own patches alone
                    try { harmony.Patch(m, prefix: prefix, postfix: postfix); count++; }
                    catch (Exception e) { Plugin.Log.LogDebug($"Profiler skipped {type.Name}.{m.Name}: {e.Message}"); }
                }
            }
            Plugin.Log.LogInfo($"Profiler: timing {count} methods");
        }

        static void Prefix(out long __state)
        {
            childTicks.Push(0);
            __state = Stopwatch.GetTimestamp();
        }

        static void Postfix(long __state, MethodBase __originalMethod)
        {
            var elapsed = Stopwatch.GetTimestamp() - __state;
            var inChildren = childTicks.Count > 0 ? childTicks.Pop() : 0;
            if (childTicks.Count > 0) childTicks.Push(childTicks.Pop() + elapsed);
            if (!stats.TryGetValue(__originalMethod, out var s)) stats[__originalMethod] = s = new long[3];
            s[0] += elapsed - inChildren;
            s[1]++;
            s[2] += elapsed;
        }

        public static void Dump()
        {
            double sec = 1.0 / Stopwatch.Frequency;
            Plugin.Log.LogInfo($"Profile: cache hashing {TextureCache.HashTicks * sec:F1}s, " +
                               $"cache disk read {TextureCache.ReadTicks * sec:F1}s, " +
                               $"texture upload {TextureCache.UploadTicks * sec:F1}s");
            var list = new List<KeyValuePair<MethodBase, long[]>>(stats);
            list.Sort((a, b) => b.Value[0].CompareTo(a.Value[0]));
            for (int i = 0; i < Math.Min(25, list.Count); i++)
            {
                var m = list[i].Key;
                var s = list[i].Value;
                Plugin.Log.LogInfo($"Profile: self {s[0] * sec,8:F2}s  total {s[2] * sec,8:F2}s  calls {s[1],6}  " +
                                   $"{m.DeclaringType?.Name}.{m.Name}");
            }
        }
    }
}
