Building
==========

You need the following prerequisites to build etwprof:
* [CMake](https://cmake.org/) (at least version 4.2)
* Visual Studio 2026 (or the same version of the [VS Build Tools](https://visualstudio.microsoft.com/downloads/))

For the etwprof GUI, you also need the .NET 10 SDK

Run `GenerateVSSolution.bat` in the root folder.

etwprof GUI
----------

etwprof GUI (`Sources/etwprof GUI`) is a C# [WinUI 3](https://learn.microsoft.com/en-us/windows/apps/winui/winui3/) application that drives `etwprof.exe`.

Unlike etwprof itself, the GUI has dependencies:
* NuGet packages (restored automatically by Visual Studio, or by `msbuild -restore`):
  * `Microsoft.WindowsAppSDK.WinUI`
  * `Microsoft.WindowsAppSDK.Runtime`
  * `CommunityToolkit.Mvvm`
 The MSIX package (see below) only needs the Windows App SDK runtime, which is installed automatically as a package dependency; .NET is bundled in the package.

### Images

The images in `Sources/etwprof GUI/Assets` (the application icon and the MSIX logos) are generated from two sources in `Sources/etwprof GUI/AssetSources`, and are committed.

```
pip install -r "Sources/etwprof GUI/AssetSources/requirements.txt"
python "Sources/etwprof GUI/AssetSources/GenerateAssets.py"
```

### Packaging (MSIX)

By default, the GUI is built unpackaged. The easiest way to build an MSIX package is to run `Misc/CreateReleasePackages.py`, though this will build all architectures and also portable packages.