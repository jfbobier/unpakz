# ZipCurrent 1.0 on Windows

Use ZipCurrent in the GUI, executable names, installer and Windows registrations. Keep the existing repository, DLL and managed namespaces. The app and CLI use version 2 of the C ABI.

A selection is meaningful only for the archive that supplied its entry indexes. Keep handles for the opened volumes in an opaque native session. On Windows, disallow in-place writes and reopen handles to the same file objects for independent seek positions. Keep an idle reader for sequential drag requests. Discard readers on error or cancellation. A managed SafeHandle keeps the session alive during a native call.

Only a preflight result identifying existing destination files can trigger an overwrite prompt. Conflicting entries inside the archive remain an error. Complete the producer's integrity check before acknowledging the last bytes of a drag stream.

Use Visual Studio 2026 with CMake and Ninja for native Windows builds. Package the net48 front ends with the same DLL. Setup registers handlers for all users from the same plan the portable app applies for one user. Leave Windows default selection to the user. Keep `.gz` unregistered because ZipCurrent supports gzip-compressed tar archives only.
