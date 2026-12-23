Privacy policy
==========

_Last updated: 2026-12-23_

This privacy policy applies to etwprof, including the command line tool (`etwprof.exe`) and the GUI application (`etwprofGUI.exe`), regardless of whether it was obtained from the Microsoft Store, from the [Releases](https://github.com/Donpedro13/etwprof/releases) page, or built from source.

Summary
----------

etwprof does not collect, transmit, sell or share any personal information. It contains no telemetry, analytics, or advertising components, and it does not communicate over the network. Everything it produces stays on your computer.

Information accessed on your computer
----------

To do its job, etwprof accesses the following information locally:

* **Process information**: the list of running processes (names, process IDs, command lines), so you can choose what to profile.
* **Profiling data**: while profiling, etwprof records Event Tracing for Windows (ETW) events of the target processes, such as CPU samples, call stacks, loaded modules, file paths and, if you enable them, events of additional ETW providers.
* **Process memory**: if you request minidumps, the memory of the target processes is written into the dump files.

This information is only used to produce the output files you requested. It is not sent anywhere by etwprof.

Information stored on your computer
----------

* **Output files**: trace (`.etl`) files, minidumps, and (if you request one) log files are written to the location you choose. Depending on the profiled application, these files may contain personal information, for example user names in file paths, command line arguments, or any data that was present in the memory of the profiled processes. Please keep this in mind before sharing these files with others.
* **GUI settings**: the GUI application saves its settings (profiling options, recently launched executables and their arguments, output folder, window position, theme) in a `settings.json` file in your local application data folder. For the Microsoft Store version, this folder belongs to the app package.
* **Link registration**: if you enable it in the unpackaged GUI application, a handler for `etwprof://` links is registered for your user account in the Windows registry. The Microsoft Store version declares this in its package instead.

Your control over your information
----------

All of the information above is stored only on your computer, under your control. You can view, move or delete output files at any time. You can remove the GUI settings by deleting the `etwprof GUI` folder from your local application data folder, or, for the Microsoft Store version, by resetting or uninstalling the app. Uninstalling the Microsoft Store version removes its settings and its link registration.

Disclosure to third parties
----------

etwprof does not disclose any information to the author or to any third party. Files you create with etwprof are only shared if you choose to share them yourself.

Links to external websites
----------

The GUI application contains buttons that open external websites (such as this project's GitHub page, or the author's blog) in your default web browser. Those websites are not operated by etwprof and have their own privacy policies.

Children's privacy
----------

etwprof does not knowingly collect any information from anyone, including children.

Changes to this policy
----------

If this policy changes, the updated version will be published in this file, with the date at the top updated. The history of changes is available in this repository's commit history.

Contact
----------

If you have questions about this policy, please [open an issue](https://github.com/Donpedro13/etwprof/issues) on GitHub.
