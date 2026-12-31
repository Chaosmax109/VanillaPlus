# Building

You need Windows, Lethal Company and a mod manager profile with BepInExPack. The compiler that ships with Windows is used, so the code is limited to C# 5.

```powershell
.\build.ps1 -Game "C:\Program Files (x86)\Steam\steamapps\common\Lethal Company" -Core "<profile>\BepInEx\core"
```

This writes `dist\VanillaPlus.dll` and the Thunderstore package `dist\VanillaPlus.zip`. A copy of the game's code with everything public is made in `obj` as a compile reference. Never commit or share that folder.

`tools\verify-patches.ps1` (same parameters) checks every patch against the installed game without starting it. About ten patches always fail there with a missing `String.Split`: Windows' own .NET lacks it, the game has it.

`tools\test-profile.ps1` backs up your saves and installs the build into a profile called `VanillaPlusTest`. It expects a profile called `BetterVanilla` to copy BepInEx from.
