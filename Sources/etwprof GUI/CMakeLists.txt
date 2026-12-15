# etwprof GUI is a WinUI 3 (Windows App SDK) C# application. CMake cannot generate a usable WinUI 3 project,
# so the project file is static, and is only included into the solution here.
# Version information and the MSIX manifest are generated from the shared version variables.

# The generated files go to this directory's binary directory (in the IDE folder). The static csproj imports them (and
# puts its intermediate files next to them) from there, see Directory.Build.props.
CONFIGURE_FILE("${CMAKE_CURRENT_SOURCE_DIR}/Version.props.in" "${CMAKE_CURRENT_BINARY_DIR}/Version.props" @ONLY)
CONFIGURE_FILE("${CMAKE_CURRENT_SOURCE_DIR}/Package.appxmanifest.in" "${CMAKE_CURRENT_BINARY_DIR}/Package.appxmanifest" @ONLY)

# The GUID is the "SDK-style C# project" type GUID
INCLUDE_EXTERNAL_MSPROJECT(etwprofGUI "${CMAKE_CURRENT_SOURCE_DIR}/etwprof GUI.csproj"
                           TYPE 9A19103F-16F7-4668-BE54-9A1E7A4F7556
                           GUID 6C7F3E0A-2B1D-4C8E-9F4A-5E2D7B8C1A90
                           PLATFORM ${CMAKE_GENERATOR_PLATFORM})

# The GUI bundles etwprof.exe (and its 3rd party binaries)
ADD_DEPENDENCIES(etwprofGUI etwprof)
