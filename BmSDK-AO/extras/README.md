# Extras: the class dumper (BmSDK.Generator.asi)

For mod makers only. Players don't need this, and the installer does **not** install it.

`BmSDK.Generator.asi` dumps the game's classes to C# so BmSDK's bindings (`source\src\BmSDK\Generated`)
can be made again. It is the dumper that produced the Arkham Origins bindings in this release.

**Warning:** while this file is installed, pressing **P** (dump the classes already loaded) or **L**
(load every class package first, then dump) with the game window focused starts a dump, and the game
**closes by itself** when the dump is finished. Remove the file again when you are done.

## Use

1. Install BmSDK-AO first (it provides the ASI loader, `dinput8.dll`).
2. Copy `BmSDK.Generator.asi` into `SinglePlayer\Binaries\Win32\plugins\`.
3. Start the game, wait for the main menu, press **P**.
4. The output is in `SinglePlayer\Binaries\Win32\BmSDK_Generated`, and its log is
   `SinglePlayer\Binaries\Win32\BmSDK_Generator.log`.
5. Delete `plugins\BmSDK.Generator.asi`, and `BmSDK_Generated` and `BmSDK_Generator.log` if you
   don't need them.
