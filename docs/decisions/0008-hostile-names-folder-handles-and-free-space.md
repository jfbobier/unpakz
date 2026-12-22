# 0008 – Hostile name lists, folder handles, solid skips and free space

Date: 2026-12-22

Findings of the 1.0 audit, fixed in the native engine. Each fix has a test that failed before it and mutants that the suite kills (`NE4`–`NE6`,
`NE15`, `NE16`, `NE42`–`NE55`, `NF1`, `NF2`, `NR70`–`NR73` in `harness/native_mutations.py`).

* **Names cost memory linear in their length.** The planner, the pre-flight and the writer used to keep every folder prefix of every path in a
  set: depth times length per entry. A 10 KB tar.gz of 24 deep names (30 000 characters each) took 353 MB. Paths are now a tree of folded
  names (`PathTree`), one node per distinct file or folder; the same archive takes 3.5 MB (`memory_test`). Two limits bound what is left:
  * every distinct file and folder counts against `max_entries`, including folders that only appear inside names, since each one is created
    on disk;
  * `max_total_name_length` (new, default 64 Mi UTF-16 units) bounds all names read together, extracted or not, in listings and extractions.
    It is set from C++ only; the C ABI's `unpakz_limits` is unchanged and callers get the default.
* **Below the destination, folders are opened by handle, never by path.** `IFileSystem::create_file(path)` is gone. The engine opens the
  destination once (`IFileSystem::open_folder`; it may itself be a link, since the user chose it), then each folder from its parent's handle
  (`IFolder::open_folder`), refusing links. Files are created relative to their folder's handle and renamed inside the folder that holds them:
  `NtCreateFile` with a root directory, then `NtSetInformationFile` with a bare name and no root on Windows (kernel32's
  `SetFileInformationByHandle` refused the rename relative to a folder handle with error 87);
  `openat`/`mkdirat`/`renameat`/`linkat` with `O_NOFOLLOW` on POSIX. A folder
  swapped for a junction after it was checked can no longer redirect a write: either the handle still is the original folder, or reopening
  finds the link and refuses (`fs_test`). Only the folders of the current path stay open; the `verified_dirs_` cache is gone.
* **Decoding a solid group's earlier files can be stopped and is bounded.** To reach a later file of a solid RAR 5 group, the reader decodes
  the earlier files and throws their bytes away. That work now calls a heartbeat (the extraction's cancel check) at least once per half
  window. Each earlier file must be within `max_entry_size`, and all bytes thrown away within `max_total_size`, checked before decoding
  starts. libarchive skips inside its own code, where nothing can be called back, so skipping tar.gz entries still cannot be interrupted;
  deflate's ratio bounds that work by the input size.
* **Free space is checked before the first byte, and that is the only ratio-style check.** After the pre-flight, the declared sizes of the
  files to be written must fit in the space free on the destination drive (`IFileSystem::available_space`, asked of the nearest existing
  folder). Otherwise the result is `Status::Io`, "there is not enough free space at the destination (... needed, ... free)", and nothing is
  created. This covers the realistic harm of a compression bomb. Declared sizes already bound the output: an entry that produces more than it
  declares is refused, and entries without a declared size are bounded by `max_entry_size` and `max_total_size` while writing. A
  compression-ratio limit would refuse legitimate disk images and logs, so there is none. A file system that cannot report free space is not
  refused.

Not changed: extracted files still do not inherit the archive's Mark of the Web (the owner's choice). Names with bidirectional control
characters, 8.3 aliases and case folding beyond lowercase remain open items from the same audit.
