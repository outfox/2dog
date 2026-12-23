# 2dog.win-x64

Platform binary package for Windows x64.

This package contains the native Godot library for Windows. Reference this package alongside the main `2dog` package
for Windows support.

## Native debugging

Windows x64 CI builds the release DLL with Clang `-Os` and the editor DLL with `-O2`. Both use ThinLTO.
The debug DLL uses `-Og` with frame pointers, no LTO and a separate PDB.

1. Open the [2dog release](https://github.com/outfox/2dog/releases) for your version and download
   `native-build-single.json` or `native-build-double.json` to match your precision.
2. Open the native release named by the JSON file's `tag` field and download `libgodot-win-x64-debug-symbols.zip`.
   The JSON file lists the ZIP's SHA-256 digest under `assets`.
3. Extract `libgodot-debug.pdb` beside `libgodot-debug.dll` or add its directory to your debugger's symbol path.
   For source stepping, check out the [Godot fork](https://github.com/outfox/godot) at the `godot` commit in the JSON file.
