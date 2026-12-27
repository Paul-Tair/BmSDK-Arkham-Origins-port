# BmSDK-AO: changes for Batman: Arkham Origins

This source tree is BmSDK-AC (https://github.com/Team-BmSDK/BmSDK-AC, commit `a2f6a02`, MIT licence,
see `LICENSE.md`) with changes to support **Batman: Arkham Origins, Steam build** (`BatmanOrigins.exe`,
PE TimeDateStamp `0x53597942`, 24 April 2014). The Arkham City definitions are still in the code, but the
generated bindings are now Origins', so this build is for Arkham Origins only.

Addresses below are offsets from the image base (0x400000).

## Host (`src/BmSDK.Host`)

| File | Change |
| --- | --- |
| `Framework/offsets.h` | Recognises the Origins Steam build: `FEngineLoop::PreInit` at `0x87CC90` |
| `dllmain.cpp`, `runtime.cpp`, `Framework/log.h` | Writes `BmSDK.Host.log` next to the game exe (each start-up step, with error codes). Hooks `FEngineLoop::PreInit` only if the first 16 bytes at the Origins address match the game's code |
| `Framework/detour_manager.cpp`, `.h` | Logs when the `PreInit` hook fires and when BmSDK start-up returns; the hook's registration reports whether it worked |
| `Framework/crash_log.h` | Crash logger: on an access violation or similar, writes a CRASH REPORT to `BmSDK.Host.log` (module + offset, registers, likely return addresses in `BatmanOrigins.exe`), then lets the game handle it as before |

## Managed SDK (`src/BmSDK`)

| File | Change |
| --- | --- |
| `FrameworkInternal/GameDefine.cs` | Selects the Origins define by TimeDateStamp |
| `FrameworkInternal/GameDefine.OriginsSteam.cs` | New: the managed-side Origins addresses (GNames `0x14B1A98`, GObjObjects `0x14B1ACC`, GError, EngineTick `0x87AC10`, StaticFindObject `0x86950`, StaticConstructObject, LoadPackage `0x92210`, CollectGarbage `0x9D4E0`, ProcessEvent `0x428A0`, ProcessInternal, CallFunction, AddObject, ConditionalDestroy, FindFunction, ConditionalPostLoad, GetDefaultObject, SpawnActor, ProcessDeferredMessage, NameInit, FString constructor, allocator) and the Origins name-entry layout |
| `Classes/Core/FName.cs` | Origins name text is read at +12 (City: +16); Origins names are one-byte text unless bit 0 of the DWORD at +8 marks them wide |
| `Loader.cs` | BmSDK's DLC-bundle installer is switched off on Origins (it calls the DLC manager through vtable slots that are shifted in Origins) |
| `Generated/` | Arkham Origins bindings from a class dump at the main menu (3,763 classes), replacing the Arkham City bindings. Level-script (`BmScript`) classes that only load inside levels are not included |

## Class dumper (`src/BmSDK.Generator`)

| File | Change |
| --- | --- |
| `Engine/GameOffsets.h` | Recognises the Origins Steam build: GObjects `0x14B1ACC`, GNames `0x14B1A98`, StaticFindObject `0x86950`, LoadPackage `0x92210`, CollectGarbage `0x9D4E0` |
| `Engine/FName.h` | Name text at +12 on Origins (+16 on City) |
| `Runtime.cpp`, `Runtime.h` | Key **P** dumps the classes already loaded; key **L** loads every class package first (the old behaviour). Writes a sanity report (names, objects, key classes) before dumping. Output goes to `Binaries\Win32\BmSDK_Generated` next to the game exe. The game closes when the dump is finished |
| `Framework/Debug.h`, `Debug.cpp` | Every log line is also written to `BmSDK_Generator.log` next to the game exe |
| `Framework/ClassInfo.cpp` | Checks that a class's interface list looks valid before reading it |

## Not changed

`src/BmSDK.Installer` is BmSDK-AC's installer for **Arkham City** and is not used by BmSDK-AO (the
release has its own PowerShell installer). `bin/BmGame/Scripts` holds BmSDK-AC's example scripts,
written for Arkham City classes.

## Building

As for BmSDK-AC (see `README.md` and https://bmsdk.dev/docs/contributing/building/): Visual Studio with
the C++ (x86) and .NET desktop workloads, then build `BmSDK.Host`, `BmSDK.Generator` and `BmSDK`
from `BmSDK.slnx` (x86). The release's `files\Binaries\Win32` folder shows the expected output layout.

The released `BmSDK.Host.asi` (since BmSDK-AO 1.0.1) is `BmSDK.Host` built alone in the **Release|x86**
configuration; it goes to `publish\Binaries\Win32\plugins`. That configuration is a normal release
build (static release C runtime, optimised, no incremental linking, vcpkg Release libraries) with a
version resource (`BmSDK.Host.rc`). In BmSDK-AC, and in BmSDK-AO 1.0.0, it was a debug build.
