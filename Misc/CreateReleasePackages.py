"""Creates release packages of etwprof, for one or more architectures.

Usage: python Misc/CreateReleasePackages.py [--config CONFIG] [--arch ARCH [ARCH ...]] [--regenerate] [options]
       python Misc/CreateReleasePackages.py <input_dir> [<input_dir> ...] [options]
Options: [--output DIR] [--cert PFX [--cert-password-env VAR]] [--skip-portable] [--skip-msix] [--skip-store]

Without input directories, the configuration (default: Release_StaticCRT) is built for each architecture (default: x64
and ARM64) first: the solutions are generated with GenerateVSSolution.bat if needed (or if --regenerate is specified),
then etwprof and etwprof GUI are built into Binaries/<configuration>_<architecture>, which are then packaged.
With input directories (build output directories, e.g. Binaries/Release_StaticCRT_x64), they are packaged as they are.
All inputs must have the same configuration and version, and different architectures.

Only the files needed by end users are packaged (test helpers, etc. are left out). Packages created (into a "Release"
directory next to the (first) input directory by default; its previous contents are deleted):
  * Portable: a zip file per architecture with etwprof (CLI) and etwprof GUI (unpackaged), including the PDBs
  * MSIX (sideload): etwprof GUI as an .msix package (one architecture) or .msixbundle (more architectures), signed if a
    certificate is specified
  * MSIX (Store): etwprof GUI as an .msixupload package for Partner Center (the Store signs it)
The PDBs of the MSIX packages are in symbol packages (.appxsym, one per architecture): next to the .msix/.msixbundle,
and inside the .msixupload.

The MSIX packages are built with MSBuild (the Visual Studio solution of the architecture has to be generated with
GenerateVSSolution.bat). They bundle etwprof.exe from the input directories.
Prerequisites: Python 3.10+ (no 3rd party packages), Visual Studio 2026 with the .NET 10 SDK, Windows SDK (signtool,
makeappx).
"""

import argparse
import ctypes
import fnmatch
import hashlib
import io
import os
import re
import shutil
import struct
import subprocess
import sys
import tempfile
import zipfile
from ctypes import wintypes
from pathlib import Path
from xml.sax.saxutils import quoteattr

REPO_DIR = Path(__file__).resolve().parent.parent
BINARIES_DIR = REPO_DIR / "Binaries"
GUI_PROJECT = REPO_DIR / "Sources" / "etwprof GUI" / "etwprof GUI.csproj"
ARCHITECTURES = ["x64", "ARM64"]
DEFAULT_CONFIGURATION = "Release_StaticCRT"

# What is shipped. Everything else in the input directory is left out.
CLI_FILES = ["etwprof.exe", "kerneltracecontrol.dll", "7zr.exe"]
CLI_SYMBOL_FILES = ["etwprof.pdb"]
GUI_DIR_NAME = "etwprof GUI"
# Name in the packages -> source in the repository (used if not present in the build output)
DOC_FILES = {
    "LICENSE.txt": REPO_DIR / "LICENSE.txt",
    "THIRD-PARTY-NOTICES.txt": REPO_DIR / "THIRD-PARTY-NOTICES.txt",
    "README.txt": REPO_DIR / "Misc" / "README.txt",
}

# Known build output that is intentionally not shipped (anything else not shipped is reported, so the lists above can
# be reviewed)
EXCLUDED_PATTERNS = [
    "ProfileTestHelper.*", "TraceInfoDumper.*", "MB.man", "NativeOutputRedirector.dll", "Newtonsoft.Json.dll",
    "Microsoft.Windows.EventTracing.*.dll", "System.*.dll", "WPT*.msi",
    "etwprof GUI (MSIX)", "AppPackages",
]

PE_MACHINES = {0x8664: "x64", 0xAA64: "ARM64"}
VS_FF_DEBUG = 0x1


class PackagingError(Exception):
    pass


def log(message: str) -> None:
    print(message, flush=True)


def run(command: list[str], error_message: str, quiet: bool = False) -> None:
    """Runs a command. If quiet, its output is only shown if it fails."""
    result = subprocess.run(command, capture_output=quiet, text=True)
    if result.returncode != 0:
        if quiet:
            print(result.stdout + result.stderr, file=sys.stderr)
        raise PackagingError(error_message)


def ide_dir(architecture: str) -> Path:
    return REPO_DIR / "IDE" / architecture


def generated_manifest(architecture: str) -> Path:
    return ide_dir(architecture) / "Sources" / "etwprof GUI" / "Package.appxmanifest"


def get_architecture(exe_path: Path) -> str:
    with open(exe_path, "rb") as f:
        dos_header = f.read(64)
        if dos_header[:2] != b"MZ":
            raise PackagingError(f"{exe_path} is not a PE file")
        pe_offset = struct.unpack_from("<I", dos_header, 0x3C)[0]
        f.seek(pe_offset)
        signature, machine = struct.unpack("<4sH", f.read(6))
    if signature != b"PE\0\0":
        raise PackagingError(f"{exe_path} is not a PE file")
    if machine not in PE_MACHINES:
        raise PackagingError(f"Unsupported architecture of {exe_path} (machine: {machine:#x})")
    return PE_MACHINES[machine]


def get_version_info(exe_path: Path) -> tuple[str, bool]:
    """Returns the file version (major.minor.patch) and whether the executable is a debug build."""

    class VS_FIXEDFILEINFO(ctypes.Structure):
        _fields_ = [(name, wintypes.DWORD) for name in (
            "dwSignature", "dwStrucVersion", "dwFileVersionMS", "dwFileVersionLS", "dwProductVersionMS",
            "dwProductVersionLS", "dwFileFlagsMask", "dwFileFlags", "dwFileOS", "dwFileType", "dwFileSubtype",
            "dwFileDateMS", "dwFileDateLS")]

    version_dll = ctypes.WinDLL("version.dll")
    size = version_dll.GetFileVersionInfoSizeW(str(exe_path), None)
    buffer = ctypes.create_string_buffer(size)
    if size == 0 or not version_dll.GetFileVersionInfoW(str(exe_path), 0, size, buffer):
        raise PackagingError(f"Could not read the version information of {exe_path}")
    info_ptr = ctypes.c_void_p()
    info_len = wintypes.UINT()
    if not version_dll.VerQueryValueW(buffer, "\\", ctypes.byref(info_ptr), ctypes.byref(info_len)):
        raise PackagingError(f"Could not read the version information of {exe_path}")
    info = ctypes.cast(info_ptr, ctypes.POINTER(VS_FIXEDFILEINFO)).contents
    version = f"{info.dwFileVersionMS >> 16}.{info.dwFileVersionMS & 0xFFFF}.{info.dwFileVersionLS >> 16}"
    return version, bool(info.dwFileFlags & info.dwFileFlagsMask & VS_FF_DEBUG)


def file_hash(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


class Build:
    """The raw build output (of one architecture) to be packaged."""

    def __init__(self, input_dir: Path):
        self.dir = input_dir
        self.gui_dir = input_dir / GUI_DIR_NAME

        for name in CLI_FILES + CLI_SYMBOL_FILES:
            if not (input_dir / name).is_file():
                raise PackagingError(f"{name} was not found in {input_dir}")
        if not (self.gui_dir / "etwprofGUI.exe").is_file():
            raise PackagingError(f"etwprof GUI was not found in {self.gui_dir}")

        etwprof_exe = input_dir / "etwprof.exe"
        self.architecture = get_architecture(etwprof_exe)
        suffix = f"_{self.architecture}"
        if not input_dir.name.lower().endswith(suffix.lower()) or len(input_dir.name) == len(suffix):
            raise PackagingError(f"The name of {input_dir} must be <configuration>{suffix} (the architecture of its "
                                 f"etwprof.exe is {self.architecture})")
        self.configuration = input_dir.name[:-len(suffix)]
        self.version, is_debug = get_version_info(etwprof_exe)
        if is_debug or "debug" in self.configuration.lower():
            raise PackagingError(f"{input_dir} contains a debug build, which must not be released")

        # The unpackaged GUI uses etwprof from the parent folder (copies are left over from older builds)
        for name in CLI_FILES:
            if (self.gui_dir / name).exists():
                raise PackagingError(f"{self.gui_dir / name} must not exist (stale GUI build?)")

    def report_unknown_files(self) -> None:
        known = set(CLI_FILES + CLI_SYMBOL_FILES + list(DOC_FILES) + [GUI_DIR_NAME])
        unknown = [p.name for p in sorted(self.dir.iterdir())
                   if p.name not in known and not any(fnmatch.fnmatch(p.name, pat) for pat in EXCLUDED_PATTERNS)]
        if unknown:
            log(f"WARNING: The following files of {self.dir} are unknown, and are not packaged:")
            for name in unknown:
                log(f"  {name}")


def load_builds(input_dirs: list[Path]) -> list[Build]:
    builds = [Build(d) for d in input_dirs]
    first = builds[0]
    for build in builds[1:]:
        if (build.configuration, build.version) != (first.configuration, first.version):
            raise PackagingError(f"{build.dir} ({build.configuration}, {build.version}) and {first.dir} "
                                 f"({first.configuration}, {first.version}) are different builds")
    architectures = [b.architecture for b in builds]
    if len(set(architectures)) != len(architectures):
        raise PackagingError(f"Each architecture can only be packaged once (inputs: {', '.join(architectures)})")
    return builds


def find_msbuild() -> Path:
    vswhere = Path(os.environ.get("ProgramFiles(x86)", r"C:\Program Files (x86)"),
                   "Microsoft Visual Studio", "Installer", "vswhere.exe")
    if vswhere.is_file():
        result = subprocess.run([str(vswhere), "-latest", "-prerelease", "-requires", "Microsoft.Component.MSBuild",
                                 "-find", r"MSBuild\**\Bin\MSBuild.exe"], capture_output=True, text=True)
        for line in result.stdout.splitlines():
            if line.strip():
                return Path(line.strip())
    raise PackagingError("MSBuild was not found")


def find_sdk_tool(name: str) -> Path:
    host_arch = "arm64" if os.environ.get("PROCESSOR_ARCHITECTURE", "").upper() == "ARM64" else "x64"
    kits_bin = Path(os.environ.get("ProgramFiles(x86)", r"C:\Program Files (x86)"), "Windows Kits", "10", "bin")
    candidates = sorted(kits_bin.glob(f"10.*/{host_arch}/{name}"),
                        key=lambda p: tuple(int(n) for n in p.parent.parent.name.split(".")))
    if not candidates:
        raise PackagingError(f"{name} was not found in {kits_bin}")
    return candidates[-1]


def build_solution(msbuild: Path, configuration: str, architecture: str, regenerate: bool) -> Path:
    """Builds etwprof and etwprof GUI for an architecture. Returns the build output directory."""
    solution = ide_dir(architecture) / "etwprof.slnx"
    if regenerate or not solution.is_file():
        log(f"Generating the solution for {architecture}...")
        run(["cmd", "/c", str(REPO_DIR / "GenerateVSSolution.bat"), architecture],
            f"Generating the solution for {architecture} failed")
    log(f"Building {configuration} for {architecture}...")
    # The name of a project's target in the solution is its file name
    run([str(msbuild), str(solution), "-restore", "-m", "-nologo", "-v:m", "-t:etwprof;etwprof GUI",
         f"-p:Configuration={configuration}", f"-p:Platform={architecture}"],
        f"Building {configuration} for {architecture} failed")
    return BINARIES_DIR / f"{configuration}_{architecture}"


def add_dir_to_zip(zip_file: zipfile.ZipFile, source_dir: Path, archive_dir: str) -> None:
    for path in sorted(source_dir.rglob("*")):
        if path.is_file():
            zip_file.write(path, f"{archive_dir}/{path.relative_to(source_dir).as_posix()}")


def add_docs_to_zip(zip_file: zipfile.ZipFile, source_dir: Path, archive_dir: str) -> None:
    for name, source in DOC_FILES.items():
        if not (source_dir / name).is_file():
            zip_file.write(source, f"{archive_dir}/{name}")


def create_portable_package(build: Build, output_dir: Path) -> None:
    root = f"etwprof-{build.version}-{build.architecture}"
    zip_path = output_dir / f"{root}-portable.zip"
    log(f"Creating {zip_path}...")
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as zip_file:
        for name in CLI_FILES + CLI_SYMBOL_FILES:
            zip_file.write(build.dir / name, f"{root}/{name}")
        for name, source in DOC_FILES.items():
            zip_file.write(source, f"{root}/{name}")
        add_dir_to_zip(zip_file, build.gui_dir, f"{root}/{GUI_DIR_NAME}")
        add_docs_to_zip(zip_file, build.gui_dir, f"{root}/{GUI_DIR_NAME}")


def get_certificate_subject(cert_path: Path, password_env: str | None) -> str:
    # The password is passed via the environment, so it doesn't appear on any command line here
    password_expr = f"$env:{password_env}" if password_env else "$null"
    script = (f"(New-Object System.Security.Cryptography.X509Certificates.X509Certificate2("
              f"'{str(cert_path).replace(chr(39), chr(39) * 2)}', {password_expr})).Subject")
    result = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-Command", script],
                            capture_output=True, text=True)
    subject = result.stdout.strip()
    if result.returncode != 0 or not subject:
        raise PackagingError(f"Could not read the certificate {cert_path}: {result.stderr.strip()}")
    return subject


def create_manifest_with_publisher(source: Path, publisher: str, destination: Path) -> Path:
    manifest = source.read_text(encoding="utf-8")
    patched, count = re.subn(r'(<Identity\b[^>]*?\sPublisher=)"[^"]*"', lambda m: m.group(1) + quoteattr(publisher),
                             manifest, flags=re.DOTALL)
    if count != 1:
        raise PackagingError(f"Could not find the publisher in {source}")
    destination.write_text(patched, encoding="utf-8")
    return destination


def find_single(directory: Path, pattern: str) -> Path:
    # The "Dependencies" directory contains the framework packages (e.g. the Windows App SDK runtime)
    matches = [p for p in directory.rglob(pattern) if "Dependencies" not in p.relative_to(directory).parts]
    if len(matches) != 1:
        raise PackagingError(f"Expected exactly one {pattern} in {directory}, found {len(matches)}")
    return matches[0]


def add_symbols(appxsym_bytes: bytes, build: Build) -> bytes:
    """Adds the PDBs of the bundled native binaries to a symbol package (only the GUI's PDB is added by MSBuild)."""
    output = io.BytesIO(appxsym_bytes)
    with zipfile.ZipFile(output, "a", zipfile.ZIP_DEFLATED) as appxsym:
        existing = set(appxsym.namelist())
        for name in CLI_SYMBOL_FILES:
            if name not in existing:
                appxsym.write(build.dir / name, name)
    return output.getvalue()


class MsixPackage:
    """An (unsigned) MSIX package of one architecture, with its symbol package."""

    def __init__(self, build: Build, msix: Path, appxsym: Path):
        self.build = build
        self.msix = msix
        self.appxsym = appxsym
        self.name = f"etwprof-GUI-{build.version}-{build.architecture}"


def build_msix(build: Build, msbuild: Path, staging_dir: Path, manifest: Path | None) -> MsixPackage:
    """Builds the GUI as an (unsigned) MSIX package with MSBuild."""
    staging_dir.mkdir(parents=True)
    package_dir = staging_dir / "AppPackages"
    command = [
        str(msbuild), str(GUI_PROJECT), "-restore", "-m", "-nologo", "-v:m",
        f"-p:Configuration={build.configuration}", f"-p:Platform={build.architecture}",
        "-p:EtwpPackaged=true", "-p:GenerateAppxPackageOnBuild=true", "-p:AppxBundle=Never",
        "-p:UapAppxPackageBuildMode=SideloadOnly", "-p:AppxPackageSigningEnabled=false",
        "-p:AppxSymbolPackageEnabled=true",
        # Use the input's etwprof.exe, and don't write anything into the input or the source directory
        f"-p:EtwpBinariesDir={build.dir}\\", f"-p:OutputPath={staging_dir / 'bin'}\\",
        f"-p:AppxPackageDir={package_dir}\\",
        f"-p:PlatformSpecificBundleArtifactsListDir={staging_dir / 'BundleArtifacts'}\\",
    ]
    if manifest is not None:
        command.append(f"-p:EtwpAppxManifest={manifest}")
    log(f"Building the MSIX package for {build.architecture}...")
    run(command, f"Building the MSIX package for {build.architecture} failed")

    msix = find_single(package_dir, "*.msix")
    with zipfile.ZipFile(msix) as msix_zip:
        bundled_etwprof = msix_zip.read("etwprof.exe")
    if hashlib.sha256(bundled_etwprof).hexdigest() != file_hash(build.dir / "etwprof.exe"):
        raise PackagingError(f"etwprof.exe in {msix} differs from the one in {build.dir}")

    appxsym = staging_dir / "symbols.appxsym"
    appxsym.write_bytes(add_symbols(find_single(package_dir, "*.appxsym").read_bytes(), build))
    return MsixPackage(build, msix, appxsym)


def sign(file: Path, cert: Path, password_env: str | None) -> None:
    log(f"Signing {file}...")
    command = [str(find_sdk_tool("signtool.exe")), "sign", "/q", "/fd", "SHA256", "/f", str(cert)]
    if password_env:
        command += ["/p", os.environ[password_env]]
    run(command + [str(file)], f"Signing {file} failed", quiet=True)


def create_msix_bundle(packages: list[MsixPackage], version: str, destination: Path, staging_dir: Path,
                       cert: Path | None, password_env: str | None) -> None:
    """Bundles (and signs the packages, then the bundle, if a certificate is specified) MSIX packages."""
    content_dir = staging_dir / "bundle"
    content_dir.mkdir(parents=True)
    for package in packages:
        msix = content_dir / f"{package.name}.msix"
        shutil.copy2(package.msix, msix)
        if cert is not None:
            sign(msix, cert, password_env)
    log(f"Creating {destination}...")
    run([str(find_sdk_tool("makeappx.exe")), "bundle", "/o", "/bv", f"{version}.0", "/d", str(content_dir),
         "/p", str(destination)], f"Creating {destination} failed", quiet=True)
    if cert is not None:
        sign(destination, cert, password_env)


def create_sideload_package(packages: list[MsixPackage], version: str, output_dir: Path, staging_dir: Path,
                            cert: Path | None, password_env: str | None) -> None:
    msix_dir = output_dir / "MSIX"
    msix_dir.mkdir()
    for package in packages:
        shutil.copy2(package.appxsym, msix_dir / f"{package.name}.appxsym")
    if len(packages) == 1:
        msix = msix_dir / f"{packages[0].name}.msix"
        shutil.copy2(packages[0].msix, msix)
        if cert is not None:
            sign(msix, cert, password_env)
    else:
        create_msix_bundle(packages, version, msix_dir / f"etwprof-GUI-{version}.msixbundle", staging_dir, cert,
                           password_env)
    if cert is None:
        log("No certificate was specified, the sideload MSIX package is unsigned")


def create_store_package(packages: list[MsixPackage], version: str, output_dir: Path, staging_dir: Path) -> None:
    # The .msixupload is a zip containing the .msix (or the .msixbundle) and the symbol package(s), like the ones
    # created by MSBuild
    store_dir = output_dir / "Store"
    store_dir.mkdir()
    if len(packages) == 1:
        content = packages[0].msix
        content_name = f"{packages[0].name}.msix"
        upload = store_dir / f"{packages[0].name}.msixupload"
    else:
        content_name = f"etwprof-GUI-{version}.msixbundle"
        content = staging_dir / content_name
        create_msix_bundle(packages, version, content, staging_dir, None, None)
        upload = store_dir / f"etwprof-GUI-{version}.msixupload"
    log(f"Creating {upload}...")
    with zipfile.ZipFile(upload, "w", zipfile.ZIP_DEFLATED) as upload_zip:
        upload_zip.write(content, content_name)
        for package in packages:
            upload_zip.write(package.appxsym, f"{package.name}.appxsym")


def create_msix_packages(builds: list[Build], msbuild: Path, output_dir: Path, staging_dir: Path, sideload: bool,
                         store: bool, cert: Path | None, password_env: str | None) -> None:
    version = builds[0].version
    # Packages with the identity of the manifest (the Store's)
    packages = [build_msix(b, msbuild, staging_dir / f"msix-{b.architecture}", None) for b in builds]
    if store:
        create_store_package(packages, version, output_dir, staging_dir / "store")
    if sideload:
        if cert is not None:
            # The publisher of a package must be the subject of the certificate it's signed with
            publisher = get_certificate_subject(cert, password_env)
            log(f"Signing certificate subject (used as the package publisher): {publisher}")
            packages = []
            for build in builds:
                arch_staging = staging_dir / f"msix-signed-{build.architecture}"
                arch_staging.mkdir(parents=True)
                manifest = create_manifest_with_publisher(generated_manifest(build.architecture), publisher,
                                                          arch_staging / "Package.appxmanifest")
                packages.append(build_msix(build, msbuild, arch_staging / "build", manifest))
        create_sideload_package(packages, version, output_dir, staging_dir / "sideload", cert, password_env)


def prepare_output_dir(output_dir: Path, input_dirs: list[Path]) -> None:
    for input_dir in input_dirs:
        if output_dir == input_dir or output_dir in input_dir.parents:
            raise PackagingError(f"Refusing to use {output_dir} as the output directory")
    if output_dir == REPO_DIR or output_dir == BINARIES_DIR:
        raise PackagingError(f"Refusing to use {output_dir} as the output directory")
    if output_dir.exists():
        shutil.rmtree(output_dir)
    output_dir.mkdir(parents=True)


def main() -> int:
    parser = argparse.ArgumentParser(description="Creates release packages of etwprof, for one or more architectures.")
    parser.add_argument("input_dirs", type=Path, nargs="*", metavar="input_dir",
                        help="Build output directory, e.g. Binaries/Release_StaticCRT_x64 (if not specified, the "
                             "configuration is built for each architecture first)")
    parser.add_argument("--config", help=f"Configuration to build (default: {DEFAULT_CONFIGURATION})")
    parser.add_argument("--arch", nargs="+", choices=ARCHITECTURES, help="Architectures to build (default: all)")
    parser.add_argument("--regenerate", action="store_true", help="Regenerate the solutions before building")
    parser.add_argument("--output", type=Path,
                        help="Output directory (default: \"Release\" next to the (first) input directory)")
    parser.add_argument("--cert", type=Path, help="Code signing certificate (.pfx) for the sideload MSIX package")
    parser.add_argument("--cert-password-env", metavar="VAR",
                        help="Name of the environment variable containing the password of the certificate")
    parser.add_argument("--skip-portable", action="store_true", help="Don't create the portable packages")
    parser.add_argument("--skip-msix", action="store_true", help="Don't create the sideload MSIX package")
    parser.add_argument("--skip-store", action="store_true", help="Don't create the Store MSIX package")
    args = parser.parse_args()
    if args.input_dirs and (args.config or args.arch or args.regenerate):
        parser.error("--config, --arch and --regenerate can only be used without input directories")

    try:
        cert = args.cert.resolve() if args.cert else None
        if cert is not None and not cert.is_file():
            raise PackagingError(f"{cert} was not found")
        if args.cert_password_env and args.cert_password_env not in os.environ:
            raise PackagingError(f"The environment variable {args.cert_password_env} is not set")
        if cert is not None and args.skip_msix:
            log("WARNING: --cert has no effect, as the sideload MSIX package is not created")

        needs_msix = not (args.skip_msix and args.skip_store)
        msbuild = find_msbuild() if needs_msix or not args.input_dirs else None

        if args.input_dirs:
            input_dirs = [d.resolve() for d in args.input_dirs]
            for input_dir in input_dirs:
                if not input_dir.is_dir():
                    raise PackagingError(f"{input_dir} is not a directory")
        else:
            configuration = args.config or DEFAULT_CONFIGURATION
            architectures = list(dict.fromkeys(args.arch or ARCHITECTURES))
            input_dirs = [build_solution(msbuild, configuration, arch, args.regenerate) for arch in architectures]

        builds = load_builds(input_dirs)
        output_dir = (args.output or input_dirs[0].parent / "Release").resolve()
        log(f"Packaging etwprof {builds[0].version} ({builds[0].configuration}, "
            f"{', '.join(b.architecture for b in builds)}) into {output_dir}")
        for build in builds:
            build.report_unknown_files()
        if needs_msix:
            for build in builds:
                if not generated_manifest(build.architecture).is_file():
                    raise PackagingError(f"{generated_manifest(build.architecture)} is missing, run "
                                         f"GenerateVSSolution.bat {build.architecture} first")

        prepare_output_dir(output_dir, input_dirs)
        if not args.skip_portable:
            for build in builds:
                create_portable_package(build, output_dir)
        if needs_msix:
            with tempfile.TemporaryDirectory(prefix="etwprof-packaging-") as staging:
                create_msix_packages(builds, msbuild, output_dir, Path(staging), not args.skip_msix,
                                     not args.skip_store, cert, args.cert_password_env)
    except PackagingError as e:
        log(f"ERROR: {e}")
        return 1

    log(f"Done, packages are in {output_dir}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
