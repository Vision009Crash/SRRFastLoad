using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace SRRFastLoad
{
    // BepInEx sorts plugins by GUID before loading them. This GUID starts with "aa." so the
    // plugin loads before Simple Resource Replacer (com.aidanamite.SimpleTextureReplacer).
    // SRR does all of its loading inside its own Awake(), so the patches have to be in
    // place before that runs.
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "aa.srrfastload";
        public const string Name = "SRR Fast Load";
        public const string Version = "1.0.0";

        const string SrrGuid = "com.aidanamite.SimpleTextureReplacer";
        const string TestedSrrVersion = "2.5.0";

        internal static ManualLogSource Log;

        static ConfigEntry<bool> enableCache, enableFastZip, enableProfile;
        static readonly Stopwatch srrTimer = new Stopwatch();

        void Awake()
        {
            Log = Logger;

            enableCache = Config.Bind("General", "TextureCache", true,
                "Cache the compressed textures on disk so PNGs are not decoded and compressed on every start.");
            enableFastZip = Config.Bind("General", "FastZipRead", true,
                "Read files out of resource pack zips in large blocks instead of one byte at a time.");
            enableProfile = Config.Bind("Debug", "Profile", false,
                "Log how much time each Simple Resource Replacer method takes during startup.");

            var srr = FindSrrAssembly();
            if (srr == null)
            {
                Log.LogError("Simple Resource Replacer was not found in BepInEx/plugins. Nothing to speed up.");
                return;
            }

            var srrVersion = srr.GetName().Version;
            Log.LogInfo($"Found Simple Resource Replacer assembly {srrVersion} (tested with {TestedSrrVersion})");

            var harmony = new Harmony(Guid);

            var main = srr.GetType("SimpleResourceReplacer.Main");
            var mainAwake = main == null ? null : AccessTools.Method(main, "Awake");
            if (mainAwake != null)
                harmony.Patch(mainAwake,
                    prefix: new HarmonyMethod(typeof(Plugin), nameof(SrrAwakePrefix)),
                    postfix: new HarmonyMethod(typeof(Plugin), nameof(SrrAwakePostfix)));
            else
                Log.LogWarning("SimpleResourceReplacer.Main.Awake not found; the load time will not be logged.");

            if (enableCache.Value) TextureCache.Install(harmony, srr);
            if (enableFastZip.Value) FastZipRead.Install(harmony, srr);
            if (enableProfile.Value) Profiler.Install(harmony, srr);
        }

        static Assembly FindSrrAssembly()
        {
            // Plugin assemblies are loaded one by one as the chainloader reaches them, so SRR
            // is usually not loaded yet. Assembly.LoadFile returns the same instance the
            // chainloader gets for that path later, so loading it early is harmless.
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                if (IsSrr(a)) return a;

            foreach (var file in Directory.GetFiles(Paths.PluginPath, "*.dll", SearchOption.AllDirectories))
            {
                if (Path.GetFileName(file).IndexOf("Resource", StringComparison.OrdinalIgnoreCase) < 0 &&
                    Path.GetFileName(file).IndexOf("Texture", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                try
                {
                    var a = Assembly.LoadFile(file);
                    if (IsSrr(a)) return a;
                }
                catch (Exception e) { Log.LogDebug($"Skipping {file}: {e.Message}"); }
            }
            return null;
        }

        static bool IsSrr(Assembly a)
        {
            try { return a.GetType("SimpleResourceReplacer.Main", false) != null; }
            catch { return false; }
        }

        static void SrrAwakePrefix() => srrTimer.Start();

        static void SrrAwakePostfix()
        {
            srrTimer.Stop();
            Log.LogInfo($"Simple Resource Replacer finished loading in {srrTimer.Elapsed.TotalSeconds:F1}s" +
                        (enableCache.Value ? " (" + TextureCache.Summary + ")" : ""));
            if (enableProfile.Value) Profiler.Dump();
            if (enableCache.Value) TextureCache.PruneUnused();
        }
    }
}
