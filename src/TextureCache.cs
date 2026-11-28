using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SRRFastLoad
{
    // SRR's TextureLoader.LoadFile(byte[] data, out Exception) does, for every image:
    //   new Texture2D(0, 0, ARGB32, false); LoadImage(data); Compress(true);
    // Compress(true) is the slow high-quality DXT compressor on the CPU. We store the
    // resulting raw texture data keyed by a hash of the source image bytes, and on later
    // starts rebuild the texture with LoadRawTextureData instead.
    static class TextureCache
    {
        const uint Magic = 0x48435453; // "STCH"
        const int FormatVersion = 1;

        static string dir;
        static readonly HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly MD5 md5 = MD5.Create();
        static int hits, misses, writeErrors;

        internal static long HashTicks, ReadTicks, UploadTicks;

        internal static string Summary =>
            $"textures from cache: {hits}, newly cached: {misses}, cache write errors: {writeErrors}";

        public static void Install(Harmony harmony, Assembly srr)
        {
            var loader = srr.GetType("SimpleResourceReplacer.TextureLoader");
            var loadFile = loader == null ? null : AccessTools.Method(loader, "LoadFile");
            if (loadFile == null)
            {
                Plugin.Log.LogWarning("SimpleResourceReplacer.TextureLoader.LoadFile not found; texture cache disabled.");
                return;
            }

            dir = Path.Combine(Paths.CachePath, "SRRFastLoad");
            Directory.CreateDirectory(dir);

            harmony.Patch(loadFile,
                prefix: new HarmonyMethod(typeof(TextureCache), nameof(Prefix)),
                postfix: new HarmonyMethod(typeof(TextureCache), nameof(Postfix)));
            Plugin.Log.LogInfo("Texture cache: " + dir);
        }

        static string Key(byte[] data) =>
            BitConverter.ToString(md5.ComputeHash(data)).Replace("-", "") + "_" + data.Length.ToString("x");

        static string PathFor(string key) => Path.Combine(dir, key + ".tex");

        static bool Prefix(byte[] data, ref Exception exception, ref Object __result, out string __state)
        {
            __state = null;
            if (data == null || data.Length == 0) return true;
            try
            {
                var t0 = Stopwatch.GetTimestamp();
                var key = Key(data);
                HashTicks += Stopwatch.GetTimestamp() - t0;

                __state = key;
                used.Add(key);

                var path = PathFor(key);
                if (!File.Exists(path)) return true;

                var tex = Read(path);
                if (tex == null) return true; // unreadable entry: load normally, it gets rewritten

                hits++;
                exception = null;
                __result = tex;
                return false;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Cache read failed, loading normally: " + e.Message);
                return true;
            }
        }

        static void Postfix(Object __result, string __state, bool __runOriginal)
        {
            if (!__runOriginal || __state == null || !(__result is Texture2D tex)) return;
            misses++;
            try { Write(PathFor(__state), tex); }
            catch (Exception e)
            {
                writeErrors++;
                Plugin.Log.LogWarning("Cache write failed: " + e.Message);
            }
        }

        static Texture2D Read(string path)
        {
            var t0 = Stopwatch.GetTimestamp();
            int w, h, mips;
            TextureFormat format;
            byte[] raw;
            using (var br = new BinaryReader(File.OpenRead(path)))
            {
                if (br.ReadUInt32() != Magic || br.ReadInt32() != FormatVersion) return null;
                w = br.ReadInt32();
                h = br.ReadInt32();
                format = (TextureFormat)br.ReadInt32();
                mips = br.ReadInt32();
                int len = br.ReadInt32();
                raw = br.ReadBytes(len);
                if (raw.Length != len) return null;
            }
            var t1 = Stopwatch.GetTimestamp();
            ReadTicks += t1 - t0;

            var tex = new Texture2D(w, h, format, mips > 1);
            try
            {
                tex.LoadRawTextureData(raw);
                tex.Apply(false, false); // stays readable, same as the texture SRR creates
                UploadTicks += Stopwatch.GetTimestamp() - t1;
                return tex;
            }
            catch
            {
                Object.Destroy(tex);
                return null;
            }
        }

        static void Write(string path, Texture2D tex)
        {
            var raw = tex.GetRawTextureData();
            var tmp = path + ".tmp";
            using (var bw = new BinaryWriter(File.Create(tmp)))
            {
                bw.Write(Magic);
                bw.Write(FormatVersion);
                bw.Write(tex.width);
                bw.Write(tex.height);
                bw.Write((int)tex.format);
                bw.Write(tex.mipmapCount);
                bw.Write(raw.Length);
                bw.Write(raw);
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        // Called once SRR's startup load is done: removes entries for images that are no
        // longer in any resource pack, so the cache does not grow forever.
        public static void PruneUnused()
        {
            if (dir == null || used.Count == 0) return;
            int removed = 0;
            try
            {
                foreach (var f in Directory.GetFiles(dir))
                {
                    var name = Path.GetFileName(f);
                    bool stale = name.EndsWith(".tmp") ||
                                 (name.EndsWith(".tex") && !used.Contains(Path.GetFileNameWithoutExtension(name)));
                    if (!stale) continue;
                    File.Delete(f);
                    removed++;
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("Cache cleanup failed: " + e.Message); }
            if (removed > 0) Plugin.Log.LogInfo($"Removed {removed} unused cache entries");
        }
    }
}
