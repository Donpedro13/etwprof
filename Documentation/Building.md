Building
==========

You need the following prerequisites to build etwprof:
* [CMake](https://cmake.org/) (at least version 4.2)
* Visual Studio 2026 (or the same version of the [VS Build Tools](https://visualstudio.microsoft.com/downloads/)) with the following workloads:

If you have both installed, the easiest way to generate a solution is to run `GenerateVSSolution.bat` in the root folder.

The official builds are made using the `Release_StaticCRT` and `Debug_StaticCRT` configurations.