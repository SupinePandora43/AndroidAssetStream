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

// Open an asset for random access.
using AssetStream asset = AssetStream.Open(assets, "game/data/Map.rvdata2", AssetMode.Random);

// Use it like any other Stream.
asset.CopyTo(outputStream);

// Or seek / read / query the length.
long length = asset.Length;
asset.Position = 0;
int read = asset.Read(buffer);

// Or grab the whole thing as a zero-copy span (when mapped):
if (asset.TryGetBuffer(out ReadOnlySpan<byte> bytes))
{
    // use `bytes` without copying
}
```

`AssetMode` selects the native open mode: `Random` (seekable), `Streaming`, or `Buffer`
(mapped into memory). `AssetStream` is a normal `IDisposable` — disposing it closes the
underlying `AAsset` handle.

## Building

The library targets `net10.0-android` and `net11.0-android`.

### Java (JDK)

.NET Android builds require a JDK on the machine (or CI runner). **JDK 17** (or 21) is
recommended.

1. Install a JDK — e.g. `sudo apt install openjdk-17-jdk` on Debian/Ubuntu, or download one
   from <https://adoptium.net>.
2. Make sure `javac` is on your `PATH` and point `JAVA_HOME` at the JDK home:

   ```bash
   export JAVA_HOME=$(dirname "$(dirname "$(readlink -f "$(which javac)")")")
   ```

The .NET Android SDK resolves the JDK from `JAVA_HOME` (falling back to `javac` on `PATH`).
In CI this is handled by `actions/setup-java` — see `.github/workflows/build.yml`.

### Android SDK

The library compiles against API 36 (`net10.0-android`) and API 37 (`net11.0-android`), so install
those platforms plus the command-line tools and build-tools, then accept the licenses:

```bash
sdkmanager "platform-tools" "platforms;android-36" "platforms;android-37.0" "build-tools;36.1.0"
sdkmanager --licenses
```

Point `ANDROID_SDK_ROOT` (and/or `ANDROID_HOME`) at the SDK directory; the .NET Android workload
resolves the compile platform from it. In CI this is handled by `android-actions/setup-android`.

### .NET

```bash
dotnet workload install android
dotnet build -c Release
dotnet pack -c Release
```

## License

MIT — see [LICENSE](LICENSE).