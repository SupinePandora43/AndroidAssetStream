# AndroidAssetStream

[![NuGet](https://img.shields.io/nuget/v/AndroidAssetStream.svg)](https://www.nuget.org/packages/AndroidAssetStream/)
[![Main CI](https://github.com/SupinePandora43/AndroidAssetStream/actions/workflows/build.yml/badge.svg)](https://github.com/SupinePandora43/AndroidAssetStream/actions/workflows/build.yml)

Zero-copy `Stream` over Android APK assets for **.NET Android**, built directly on the
[AAsset NDK API](https://developer.android.com/ndk/reference/group/asset). Instead of going
through the managed `AssetManager.Open` bridge, `AssetStream` opens the asset once with
`AAsset_open` and reads from it without intermediate copying — including a `ReadOnlySpan<byte>`
over the whole asset when the platform maps it into memory.

## Usage

```csharp
using Android.Content.Res;
using AndroidAssetStream;

// Full declaration — e.g. inside an Activity:
AssetManager assets = Assets;

// Opens assets/mydata/data.bin
using AssetStream asset = AssetStream.Open(assets, "mydata/data.bin", AssetMode.Buffer);

// Use it like any other stream — e.g. with BinaryReader:
using var reader = new BinaryReader(asset);
// ... read / seek as needed
```

Or grab the whole thing as a zero-copy span (when mapped):

```csharp
if (asset.TryGetBuffer(out ReadOnlySpan<byte> bytes))
{
    // use `bytes` without copying
}

// Unsafe alternative (requires an unsafe context):
byte* bytes = asset.BufferUnsafe;
```

`AssetMode` mirrors `AASSET_MODE_*` in `asset_manager.h`:

- `Unknown` — no specific information about how the data will be accessed.
- `Random` — read chunks, and seek forward and backward.
- `Streaming` — read sequentially, with an occasional forward seek.
- `Buffer` — the caller plans to ask for a read-only buffer with all data (mapped into memory).

`AssetStream` is a normal `IDisposable` — disposing it closes the underlying `AAsset` handle.

## Building

Targets `net10.0-android` and `net11.0-android`. Requirements:

- **Java** — JDK 17 (or 21; JDK 25 currently breaks `net10.0-android`), with `JAVA_HOME` set.
- **Android SDK** — `ANDROID_SDK_ROOT` pointing at an SDK containing:
  - `platform-tools`
  - `platforms;android-36`
  - `platforms;android-37.0`
  - `build-tools;36.1.0`
- **.NET** — `dotnet workload install android`, then `dotnet build -c Release` / `dotnet pack -c Release`.
