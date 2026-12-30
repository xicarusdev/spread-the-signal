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

The code is under the [MIT license](LICENSE). Models, textures and game files are not part of this repository.
