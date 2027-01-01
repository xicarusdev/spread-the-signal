# Spread the Signal

Source code of the three DLLs of Spread the Signal 1.0.1, a mod for SPT 5.0.x. It adds a 3D printer to the hideout.

| Folder | DLL |
|---|---|
| `client` | `xicarus-printer.dll` |
| `poser` | `xicarus-poser.dll` |
| `server` | `SpreadTheSignal.dll` |

## Build

Needs the .NET SDK 10.0.403 and an SPT 5.0.0 install with WTT CommonLib 4.0.0.

```
dotnet build client -c Release
dotnet build poser -c Release
dotnet build server -c Release -p:SPT_RUNTIME=C:/SPT/SPT_Runtime
```

## Check a release

The build is deterministic. With the SDK version above and SPT 5.0.0 it gives the same files as the release.

| File | SHA-256 of 1.0.1 |
|---|---|
| `xicarus-printer.dll` | `05ba81206a10f34fffc3be8816644b4c972718474b9516fd2c71860b58645d7e` |
| `xicarus-poser.dll` | `acd143045734c457250d5436050dba9d48c0a2b5c7e034aa934577a07b866436` |
| `SpreadTheSignal.dll` | `d43d404b7153bbb801b76e23706917e09e525386b0d5fdea93dc411258155672` |

The code is under the [MIT license](LICENSE). Models, textures and game files are not part of this repository.
