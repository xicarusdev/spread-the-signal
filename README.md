# Spread the Signal

Source code of the three DLLs of Spread the Signal 1.0.0, a mod for SPT 5.0.x. It adds a 3D printer to the hideout.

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

| File | SHA-256 of 1.0.0 |
|---|---|
| `xicarus-printer.dll` | `28767902a3ece393e9bbcb3453b1b89b656219f2885b2cab01790d0eafe950a2` |
| `xicarus-poser.dll` | `acd143045734c457250d5436050dba9d48c0a2b5c7e034aa934577a07b866436` |
| `SpreadTheSignal.dll` | `225bc5a51b61ea39e7601ab7791647250d526ded55d7f81e74fb2dcfb1be9bbb` |

The code is under the [MIT license](LICENSE). Models, textures and game files are not part of this repository.
