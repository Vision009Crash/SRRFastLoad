# SRR Fast Load

If you use a lot of resource packs in School of Dragons, you've probably noticed the game takes forever to start. For me it was about 6 minutes with ~150 packs. Most of that time goes into [Simple Resource Replacer](https://github.com/Aidanamite/SimpleTextureReplacer) loading the packs.

This little BepInEx plugin fixes that. With the same packs, my startup went from about **6 minutes to about 35 seconds**.

It doesn't change anything about how your packs look or work. It just makes SRR load them faster.

## Install

1. Grab `SRRFastLoad-1.0.0.zip` from the [Releases](../../releases) page.
2. Extract it into your School of Dragons folder, the one with `DOMain.exe`. You should end up with `BepInEx/plugins/SRRFastLoad.dll`.
3. Start the game.

**The first start will still be slow.** That's when the plugin builds its cache. From the second start on, it's fast.

You need BepInEx 5 and Simple Resource Replacer installed already. I tested with BepInEx 5.4.23 and SRR 2.5.0.

## How fast?

My setup: 149 resource packs, about 2.1 GB, around 2000 textures.

| | SRR loading time |
|---|---|
| Without this plugin | ~few minutes with many mods |
| First start with the plugin | ~a bit faster |
| Every start after that | **~few seconds** |

You can check your own time in `BepInEx/LogOutput.log`. Look for a line like this:

```
[Info   :SRR Fast Load] Simple Resource Replacer finished loading in 34.0s (textures from cache: 2026, newly cached: 0, cache write errors: 0)
```

## What it actually does

Two things were slowing SRR down:

- **Reading zips one byte at a time.** SRR pulls every file out of a pack zip byte by byte. With gigabytes of packs, that alone took over 4 minutes for me. The plugin makes it read in big chunks instead.
- **Compressing every texture on every start.** For each PNG, SRR decodes it and then runs Unity's slow texture compression. The plugin saves the compressed result in `BepInEx/cache/SRRFastLoad` and reuses it next time.

The cache keeps itself up to date. If you add, update or remove a pack, only the changed textures get rebuilt, and old leftovers are deleted automatically.

The cache takes some disk space, roughly the size of your textures. For me that's about 2.5 GB.

## Settings

The config file `BepInEx/config/aa.srrfastload.cfg` is created the first time you start the game.

- `TextureCache` (default `true`): turn the texture cache on or off.
- `FastZipRead` (default `true`): turn the faster zip reading on or off.
- `Profile` (default `false`): logs how long each part of SRR takes. Only useful if something is still slow and you want to find out why.

## Uninstall

Delete `BepInEx/plugins/SRRFastLoad.dll`. If you want the disk space back, also delete the `BepInEx/cache/SRRFastLoad` folder.

## If something breaks

The plugin hooks into SRR's code. If a future SRR update changes that code, the plugin notices, writes a warning in the log and switches that part off. Your packs still load normally, just without the speedup.

If something looks wrong, try setting `TextureCache = false` in the config first. Feel free to open an issue, and include your `LogOutput.log`.

One technical note: the plugin's ID is `aa.srrfastload`. The "aa" is on purpose. BepInEx loads plugins in alphabetical order, and this one has to load before SRR does.

## Building it yourself

You'll need the .NET SDK and a School of Dragons install with BepInEx, because the project uses the game's DLLs.

```
dotnet build -c Release -p:GamePath="C:\path\to\School of Dragons"
```

The built DLL is copied straight into your game's `BepInEx/plugins` folder. Add `-p:DeployToGame=false` if you don't want that. `pack-release.ps1` builds the release zip.

## Thanks

Big thanks to [Aidanamite](https://github.com/Aidanamite) for Simple Resource Replacer. This is just an unofficial add-on that speeds it up, and it's not affiliated with SRR. Also thanks to the [BepInEx](https://github.com/BepInEx/BepInEx) and [HarmonyX](https://github.com/BepInEx/HarmonyX) folks.

## License

MIT, see [LICENSE](LICENSE).



## Why its not on SoDOFF server?

Well, I don't feel like it. Also my discord is only to install mods. But you can install the mod here. If you find it. Also you can share it to friends who have infinite amount of mods.
