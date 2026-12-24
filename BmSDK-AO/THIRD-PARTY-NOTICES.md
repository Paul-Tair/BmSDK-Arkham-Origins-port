# Third-party notices

BmSDK-AO is BmSDK (MIT licence, see `LICENSE.md`) plus the components below, which are included
unchanged in `files\Binaries\Win32`. Their licence texts are in the `licenses` folder.

| Component | Files | Licence | Copyright |
| --- | --- | --- | --- |
| [Ultimate ASI Loader](https://github.com/ThirteenAG/Ultimate-ASI-Loader) 9.7.2 | `dinput8.dll` | MIT (`licenses/MIT-Ultimate-ASI-Loader.txt`) | Copyright (c) 2023 ThirteenAG |
| [.NET runtime](https://github.com/dotnet/runtime) 10.0 (x86) | `sdk\coreclr.dll`, `clrjit.dll`, `clrgc.dll`, `clretwrc.dll`, `hostfxr.dll`, `hostpolicy.dll`, `createdump.exe`, `mscor*.dll`, `mscordaccore*.dll`, `System.*.dll`, `Microsoft.CSharp.dll`, `Microsoft.VisualBasic*.dll`, `Microsoft.Win32.*.dll`, `Microsoft.Bcl.AsyncInterfaces.dll`, `netstandard.dll`, `WindowsBase.dll` | MIT (`licenses/MIT-dotnet-runtime.txt`) | Copyright (c) .NET Foundation and Contributors. The runtime contains code from other projects, listed in its [THIRD-PARTY-NOTICES.TXT](https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT) |
| [MsQuic](https://github.com/microsoft/msquic) 2.5 | `sdk\msquic.dll` | MIT (`licenses/MIT-msquic.txt`) | Copyright (c) Microsoft Corporation |
| [Roslyn](https://github.com/dotnet/roslyn) 5.0 (C# compiler) | `sdk\Microsoft.CodeAnalysis*.dll` and the language folders `sdk\cs`, `de`, `es`, `fr`, `it`, `ja`, `ko`, `pl`, `pt-BR`, `ru`, `tr`, `zh-Hans`, `zh-Hant` | MIT (`licenses/MIT-Roslyn.txt`) | Copyright (c) .NET Foundation and Contributors |
| Microsoft.DiaSymReader.Native | `sdk\Microsoft.DiaSymReader.Native.x86.dll` | Microsoft .NET Library licence terms: https://go.microsoft.com/fwlink/?LinkId=529443 | (c) Microsoft Corporation. All rights reserved |
| [Basic.Reference.Assemblies](https://github.com/jaredpar/basic-reference-assemblies) (Net100) | `sdk\Basic.Reference.Assemblies.Net100.dll` | MIT (`licenses/MIT-Basic.Reference.Assemblies.txt`) | Copyright (c) 2021 Jared Parsons |
| [Microsoft Detours](https://github.com/microsoft/Detours) | `sdk\detours.dll`, `sdk\detours.pdb` | MIT (`licenses/MIT-Detours.txt`) | Copyright (c) Microsoft Corporation |
| [Tomlyn](https://github.com/xoofx/Tomlyn) 2.3.0 | `sdk\Tomlyn.dll` | BSD-2-Clause (`licenses/BSD-2-Clause-Tomlyn.txt`) | Copyright (c) Alexandre Mutel |
| [Humanizer](https://github.com/Humanizr/Humanizer) 2.14.1 | `sdk\Humanizer.dll` | MIT (`licenses/MIT-Humanizer.txt`) | Copyright (c) .NET Foundation and Contributors; Inflector (c) 2013 Scott Kirkland; ByteSize (c) 2013-2014 Omar Khudeira |
| [MoreLINQ](https://github.com/morelinq/MoreLINQ) 4.4.0 | `sdk\MoreLinq.dll` | Apache-2.0 (`licenses/Apache-2.0-MoreLINQ.txt`) | (c) 2008 Jonathan Skeet. Portions (c) 2009 Atif Aziz, Chris Ammerman, Konrad Rudolph. Portions (c) 2010 Johannes Rudolph, Leopold Bushkin. Portions (c) 2015 Felipe Sateler, "sholland". Portions (c) 2016 Andreas Gullberg Larsen, Leandro F. Vieira (leandromoh). Portions (c) 2017 Jonas Nyrup (jnyrup). Portions (c) 2023 Julien Aspirot (julienasp). Portions (c) 2024 Andy Romero (armorynode). Portions (c) Microsoft. All rights reserved |

BmSDK's own files are `sdk\BmSDK.dll`, `BmSDK.pdb`, `BmSDK.xml`, `BmSDK.deps.json`,
`BmSDK.runtimeconfig.json`, `plugins\BmSDK.Host.asi` and `extras\BmSDK.Generator.asi` (MIT,
Copyright (c) 2026 Eli Kramer; changes for Arkham Origins in this port).

No files of Batman: Arkham Origins, and no files of other mods, are included.
