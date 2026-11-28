using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace SRRFastLoad
{
    // SRR's ZipLoader.Handle copies every zip entry like this:
    //
    //   var list = new List<byte>();
    //   int b;
    //   while ((b = stream.ReadByte()) != -1) list.Add((byte)b);
    //
    // One virtual call per byte through a DeflateStream is very slow for gigabytes of
    // resource packs. The transpiler inserts FillList(list, stream) right after the list is
    // created. FillList drains the stream in 1 MB blocks, so the original loop's first
    // ReadByte() returns -1 and the loop exits immediately. Everything else stays as it was.
    static class FastZipRead
    {
        static int patchedLoops;

        public static void Install(Harmony harmony, Assembly srr)
        {
            var zipLoader = srr.GetType("SimpleResourceReplacer.ZipLoader");
            var handle = zipLoader == null ? null : AccessTools.Method(zipLoader, "Handle");
            if (handle == null)
            {
                Plugin.Log.LogWarning("SimpleResourceReplacer.ZipLoader.Handle not found; fast zip read disabled.");
                return;
            }
            harmony.Patch(handle, transpiler: new HarmonyMethod(typeof(FastZipRead), nameof(Transpiler)));
            if (patchedLoops == 0)
                Plugin.Log.LogWarning("Fast zip read: no byte-by-byte read loop found (SRR changed?). Zips load normally.");
            else
                Plugin.Log.LogInfo($"Fast zip read: patched {patchedLoops} read loop(s)");
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            var listCtor = AccessTools.Constructor(typeof(List<byte>), Type.EmptyTypes);
            var readByte = AccessTools.Method(typeof(Stream), nameof(Stream.ReadByte));
            var fill = AccessTools.Method(typeof(FastZipRead), nameof(FillList));
            patchedLoops = 0;

            for (int i = 0; i < code.Count - 1; i++)
            {
                // new List<byte>(); stloc list
                if (code[i].opcode != OpCodes.Newobj || !Equals(code[i].operand, listCtor) || !code[i + 1].IsStloc())
                    continue;

                // ...followed shortly by: ldloc stream; callvirt Stream.ReadByte()
                int r = code.FindIndex(i, c => c.Calls(readByte));
                if (r < 1 || r - i > 20 || !code[r - 1].IsLdloc()) continue;

                code.InsertRange(i + 2, new[]
                {
                    LoadFromStore(code[i + 1]),
                    new CodeInstruction(code[r - 1].opcode, code[r - 1].operand),
                    new CodeInstruction(OpCodes.Call, fill),
                });
                patchedLoops++;
            }
            return code;
        }

        static CodeInstruction LoadFromStore(CodeInstruction store)
        {
            var op = store.opcode;
            if (op == OpCodes.Stloc_0) return new CodeInstruction(OpCodes.Ldloc_0);
            if (op == OpCodes.Stloc_1) return new CodeInstruction(OpCodes.Ldloc_1);
            if (op == OpCodes.Stloc_2) return new CodeInstruction(OpCodes.Ldloc_2);
            if (op == OpCodes.Stloc_3) return new CodeInstruction(OpCodes.Ldloc_3);
            return new CodeInstruction(op == OpCodes.Stloc_S ? OpCodes.Ldloc_S : OpCodes.Ldloc, store.operand);
        }

        static readonly byte[] buffer = new byte[1 << 20];

        public static void FillList(List<byte> list, Stream stream)
        {
            using (var ms = new MemoryStream())
            {
                int n;
                while ((n = stream.Read(buffer, 0, buffer.Length)) > 0) ms.Write(buffer, 0, n);
                var bytes = ms.ToArray();
                if (list.Capacity < list.Count + bytes.Length) list.Capacity = list.Count + bytes.Length;
                list.AddRange(bytes);
            }
        }
    }
}
