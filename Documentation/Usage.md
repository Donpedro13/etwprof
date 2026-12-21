Usage
==========

Please see "Usage" on the [Readme page](../README.md) first.

```
etwprof

  Usage:
    etwprof profile --target=<PID_or_name> (--output=<file_path> | --outdir=<dir_path>) [--mdump [--mflags]] [--compress=<mode>] [--enable=<args>] [--cswitch] [--rate=<profile_rate>] [--nologo] [--verbose] [--debug] [--scache] [--children [--waitchildren]] [--stopevent=<n>] [--logfile=<path>]
    etwprof profile (--output=<file_path> | --outdir=<dir_path>) [--compress=<mode>] [--enable=<args>] [--cswitch] [--rate=<profile_rate>] [--nologo] [--verbose] [--debug] [--scache] [--children [--waitchildren]] [--stopevent=<n>] [--logfile=<path>] -- <process_path> [<process_args>...]
    etwprof profile --emulate=<ETL_path> --target=<PID> (--output=<file_path> | --outdir=<dir_path>) [--compress=<mode>] [--enable=<args>] [--cswitch] [--nologo] [--verbose] [--debug] [--children] [--stopevent=<n>] [--logfile=<path>]
    etwprof --help
    etwprof --version

  Options:
    -h --help        Show this screen
    -v --verbose     Enable verbose output
    -t --target=<t>  Target (PID or exe name)
    -o --output=<o>  Output file path
    -d --debug       Turn on debug mode (even more verbose logging, preserve intermediate files, etc.)
    -m --mdump       Write a minidump of the target process(es) at the start of profiling
    --version        Show version information
    --mflags=<f>     Dump type flags for minidump creation in hex format [default: 0x0 aka. MiniDumpNormal]
    --children       Profile child processes, as well
    --waitchildren   Profiling waits for child processes as well, transitively
    --outdir=<od>    Output directory path
    --nologo         Do not print logo
    --rate=<r>       Sampling rate (in Hz) [default: use current global rate]
    --compress=<c>   Compression method used on output file ("off", "etw", or "7z") [default: "etw"]
    --enable=<args>  Format: (<GUID>|<RegisteredName>|*<Name>)[:KeywordBitmask[:MaxLevel['stack']]][+...]
    --scache         Enable ETW stack caching
    --cswitch        Collect context switch events as well
    --stopevent=<n>  Name of an existing event object; profiling stops (like CTRL+C) when it is signaled
    --logfile=<l>    Also write all output to the given file (UTF-8)
    --emulate=<f>    Debugging feature. Do not start a real time ETW session, use an already existing ETL file as input
```

Command line reference
----------

The following parameters might need further explanation:
* `-t --target`  
If you specify the executable's name (instead of the process ID), and there are more than one processes running with that name, etwprof will profile all of them.
* `-d --debug`  
Provides even more verbose output than `-v --verbose`. Intermediate results are retained (e.g. the unmerged `.etl` output).
* `--mflags`  
See the [documentation](https://msdn.microsoft.com/en-us/library/windows/desktop/ms680519(v=vs.85).aspx) for possible values.
* `--children`  
Child processes are included transitively. Profiling stops when the original target processes exit, even if there are still child processes running (see `--waitchildren`). Because ETW process start/end events are used for this feature, if ETW events are dropped, etwprof might miss child processes.
* `--outdir`  
With this option, etwprof will choose a convenient output filename for you.
* `--outdir`, `--output`  
Environment variables are explicitly expanded in these paths, so you can use them (such as `%USERPROFILE%`, `%TMP%`, etc.)
* `--rate`  
The profiler rate is **global**, and persistent until reboot.
* `--compress`  
Using the built-in compression (`etw`, the default) is convenient, as there is no manual decompression needed. Using 7-Zip (`7z`) results in smaller result files, but requires decompression before trace analysis.
* `--enable`  
Collects events from the specified user providers (filtered to the target processes). The syntax is very similar to xperf's [`-on`](https://docs.microsoft.com/en-us/windows-hardware/test/wpt/start) switch. You can specify one or more providers by name, GUID, or prefixing the provider name with an astersik. The latter will infer the GUID using the [standard algorithm](https://blogs.msdn.microsoft.com/dcook/2015/09/08/etw-provider-names-and-guids/). You can filter events by keyword and level, and also request stack traces to be collected. It's best to have a look at some examples below.
* `--scache`  
Turns on ETW's stack caching feature. Using this option might reduce the result `.etl` file's size given enough duplicated call stacks. Use this if the profiled program has lots of hot spots and/or traced events with call stacks (e.g. user providers) are emitted from a limited variety of locations. Consumes up to 40 MBs of non-paged pool while profiling.
* `--stopevent`  
Profiling stops when the named event object is signaled, just as if CTRL+C was pressed. The event must already exist.
* `--logfile`  
All output is also written to the specified file, in addition to stdout/stderr. Some errors regarding command line argument errors are not written to this file.
* `--emulate`  
Debugging feature. You can feed an already existing `.etl` file to etwprof with this, it will be filtered the same way as a real-time ETW session. Useful for reproducing bugs. Works with [xperf](https://docs.microsoft.com/en-us/previous-versions/windows/it-pro/windows-8.1-and-8/hh162920(v=win.10)) traces only.

Examples
----------

* `etwprof profile -t=notepad.exe -o=D:\temp\mytrace.etl`
Profiles all running notepad.exe processes, writes result to the specified etl file.
* `etwprof profile --outdir=D:\ -- C:\Windows\System32\cmd.exe /C exit`
Starts cmd.exe with the specified command line arguments, and profiles it
* `etwprof profile -t=17816 --outdir=%TMP% --cswitch --compress=7z`
Profiles process with PID 17816, writes result to the temporary directory, collects context switch events, utilizes 7-zip compression.
* `etwprof profile -v --nologo -t=notepad.exe --outdir=D:\temp -m --rate=100 --children`
Profiles with a sample rate of 100 Hz, profiles child processes, creates a minidump, outputs verbose diagnostic messages.
* `etwprof profile @"D:\folder\some parameters.txt"`
Reads command-line parameters from the specified command file.
* `etwprof profile -t=notepad.exe --outdir=%TMP% --enable=Microsoft-Windows-RPC`
Collects all events from the `Microsoft-Windows-RPC` provider.
* `etwprof profile -t=notepad.exe --outdir=%TMP% --enable=*MyTraceloggerProvider:0xff`
Collects events from TraceLogging provider named `MyTraceloggerProvider`, but only those with a keyword that matches bitmask `0xff`.
* `etwprof profile -t=notepad.exe --outdir=%TMP% --enable=Microsoft-Windows-Win32k:~0x0200000010000000:4'stack'`
Collects events from `Microsoft-Windows-Win32k`, but ignores those **not** matching the specified keyword, and retains events with level 4 and below only. Also collects stack traces.
* `etwprof profile -t=notepad.exe --outdir=%TMP% --enable=Microsoft-Windows-Win32k:~0x10000000:'stack'+Microsoft-Windows-RPC+37f342ed-e45c-4b26-b3fe-450af9817fcd:0xff`
Enables various providers with various options.

etwprof GUI
----------

etwprof GUI is an application providing convenient access to etwprof's most features.

### Links

etwprof GUI handles `etwprof://` links, which makes one-click profiling possible (e.g. from a bug report, a wiki page or a support ticket). Clicking a link opens a new etwprof GUI window, which asks for confirmation (and lets the user choose the output folder) before profiling is started. Links can only *attach* to processes that are already running, by name. Launching processes, specifying PIDs, or passing arbitrary etwprof arguments is not possible.

```
etwprof://profile/<process name>[?<parameter>=<value>[&<parameter>=<value>...]]
```

* `<process name>`: name of the executable, e.g. `notepad.exe`. All running processes with this name are profiled.
* Parameters (all optional, each at most once, except `provider`):
  * `compress=etw|off`: ETW compression on or off (7-Zip compression is not available)
  * `cswitch=true|false`: collect context switch events
  * `children=true|false`: profile child processes
  * `waitchildren=true|false`: wait for child processes to exit (requires `children=true`)
  * `mdump=true|false`: create a minidump of the target processes at the start of profiling
  * `provider=<provider>[:<keywords>][:<level>][:stack]`: collect events from a user-mode provider (like `--enable`). Can be specified up to 16 times, once for each provider.

Every other option has its default value, regardless of the settings of etwprof GUI, and the settings are not modified by a link. Examples:

`etwprof://profile/notepad.exe?cswitch=true&children=true&mdump=true`

`etwprof://profile/notepad.exe?provider=Microsoft-Windows-RPC:0xff:4:stack&provider=*MyTraceLoggingProvider&provider=Microsoft-Windows-Win32k::5`

Links are validated strictly: anything that is not described above (unknown, duplicate or empty parameters, duplicate providers, numbers in any other form, percent-encoding other than `%20`, quotes, paths, etc.) makes the whole link invalid, and nothing is profiled.

Registration: unpackaged builds handle them after enabling **Advanced** → **Application** → "Open etwprof links with this app" (registered for the current user only; if the application is moved, the option has to be enabled again)
