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

By default, the GUI is built unpackaged. To build an MSIX package, run `BuildGUIPackage.bat [x64|ARM64] [store|sideload]` after generating the solution. The architecture must match the one the solution was generated for (the default is the host's architecture):
* `store` (default) creates an `.msixupload` file for Partner Center (the Store signs the package)
* `sideload` creates an unsigned `.msix` file, which has to be signed (e.g. with `signtool`) before it can be installed

The packages are written to `Binaries/Release_StaticCRT/AppPackages`. To build the packaged version manually (e.g. from Visual Studio), pass `/p:EtwpPackaged=true` to MSBuild (or set the `EtwpPackaged` environment variable to `true` before starting Visual Studio, then use the "etwprof GUI (Package)" launch profile).