using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Android.Content.Res;
using Android.Runtime;

namespace AndroidAssetStream;

/// <summary>Asset access modes — <c>AASSET_MODE_*</c> in asset_manager.h.</summary>
public enum AssetMode : int
{
	/// <summary>No specific information about how data will be accessed.</summary>
	Unknown = 0,

	/// <summary>Read chunks, and seek forward and backward.</summary>
	Random = 1,

	/// <summary>Read sequentially, with an occasional forward seek.</summary>
	Streaming = 2,

	/// <summary>Caller plans to ask for a read-only buffer with all data.</summary>
	Buffer = 3,
}

/// <summary>
/// Wrapper around a native <c>AAsset*</c>: a read-only view of one asset, obtained via
/// <see cref="Open"/>. Implements <see cref="Stream"/> — reads go
/// straight to the NDK, with no intermediate buffer. Owns the native handle
/// (<c>AAsset_close</c> on dispose, finalizer as safety net). NOT thread-safe (NDK contract)
/// — one wrapper, one thread at a time.
/// </summary>
public sealed unsafe partial class AssetStream : Stream
{
	private const string LibAndroid = "android.so";

	/// <summary>True once <see cref="Dispose(bool)"/> has run.</summary>
	public bool IsDisposed { get; private set; }

	public nint Handle => !IsDisposed ? field : throw new ObjectDisposedException(nameof(AssetStream));

	[LibraryImport(LibAndroid)]
	[UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
	private static partial nint AAssetManager_fromJava(nint jniEnv, nint jobject);

	[LibraryImport(LibAndroid, StringMarshalling = StringMarshalling.Utf8)]
	[UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
	private static partial nint AAssetManager_open(nint manager, string fileName, AssetMode mode);

	[LibraryImport(LibAndroid)]
	[UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
	private static partial int AAsset_read(nint asset, byte* buffer, nuint count);

	[LibraryImport(LibAndroid)]
	[UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
	private static partial long AAsset_seek64(nint asset, long offset, int whence);

	[LibraryImport(LibAndroid)]
	[UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
	private static partial void AAsset_close(nint asset);

	[LibraryImport(LibAndroid)]
	[UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
	private static partial void* AAsset_getBuffer(nint asset);

	[LibraryImport(LibAndroid)]
	[UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
	private static partial ulong AAsset_getLength64(nint asset);

	[LibraryImport(LibAndroid)]
	[UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
	private static partial ulong AAsset_getRemainingLength64(nint asset);

	[LibraryImport(LibAndroid)]
	[UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
	private static partial int AAsset_openFileDescriptor64(nint asset, ulong* outStart, ulong* outLength);

	[LibraryImport(LibAndroid)]
	[UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
	private static partial int AAsset_isAllocated(nint asset);

	private AssetStream(nint handle) => Handle = handle;

	// Safety net for instances nobody disposed.
	~AssetStream() => Dispose(false);

	/// <summary>
	/// Opens an asset for reading.
	/// </summary>
	/// <exception cref="ArgumentException"><c>AAssetManager_fromJava</c> yielded NULL — 'assets' is not a live Java AssetManager object.</exception>
	/// <exception cref="FileNotFoundException">The asset cannot be opened (the native open call returned NULL — in practice: missing).</exception>
	public static AssetStream Open(AssetManager assets, string fileName, AssetMode mode = AssetMode.Unknown)
	{
		nint manager = AAssetManager_fromJava(JNIEnv.Handle, assets.Handle);
		if (manager == default)
		{
			throw new ArgumentException("AAssetManager_fromJava yielded NULL — 'assets' is not a live Java AssetManager object.", nameof(assets));
		}

		nint asset = AAssetManager_open(manager, fileName, mode);
		GC.KeepAlive(assets);
		if (asset == default)
		{
			throw new FileNotFoundException($"asset not found: '{fileName}'", fileName);
		}

		return new AssetStream(asset);
	}

	// ---- Stream surface: every member goes straight to the NDK. ----

	public override bool CanRead => true;

	/// <summary>
	/// Always <see langword="true"/>: the NDK offers no capability query, so an asset whose
	/// underlying storage cannot seek reports the failure as <see cref="IOException"/> from
	/// <see cref="Seek"/> instead.
	/// </summary>
	public override bool CanSeek => true;

	/// <summary>
	/// Always <see langword="false"/>: the Assets are read-only.
	/// </summary>
	public override bool CanWrite => false;

	public override long Length
	{
		get
		{
			ulong length = AAsset_getLength64(Handle);
			GC.KeepAlive(this);
			return (long)length;
		}
	}

	public override long Position
	{
		get
		{
			long position = AAsset_seek64(Handle, 0, 1 /* SEEK_CUR */);
			GC.KeepAlive(this);
			if (position < 0)
			{
				throw new IOException($"asset position query failed (native error {position})");
			}

			return position;
		}
		set => Seek(value, SeekOrigin.Begin);
	}

	public override long Seek(long offset, SeekOrigin origin)
	{
		long position = AAsset_seek64(Handle, offset, (int)origin);
		GC.KeepAlive(this);
		if (position < 0)
		{
			throw new IOException($"asset seek failed (native error {position})");
		}

		return position;
	}

	/// <summary>
	/// Reads up to <c>buffer.Length</c> bytes from the current position: 0 at EOF, otherwise the
	/// count; a native error (NDK: negative) throws <see cref="IOException"/>.
	/// </summary>
	public override int Read(Span<byte> buffer)
	{
		fixed (byte* bufferPtr = buffer)
		{
			int read = AAsset_read(Handle, bufferPtr, (nuint)buffer.Length);
			GC.KeepAlive(this);
			if (read < 0)
			{
				throw new IOException($"asset read failed (native error {read})");
			}

			return read;
		}
	}

	/// <summary>Array overload — bounds are validated by the <c>AsSpan</c> conversion.</summary>
	public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

	/// <summary>
	/// Raw-pointer overload — the caller owns the buffer and keeps it valid for the call; the NDK
	/// contract passes through untouched (negative = error, no exception mapping).
	/// </summary>
	public int Read(byte* buffer, nuint count)
	{
		int read = AAsset_read(Handle, buffer, count);
		GC.KeepAlive(this);
		return read;
	}

	public override void Flush() => throw new NotSupportedException("Assets are read-only.");

	public override void SetLength(long value) => throw new NotSupportedException("Assets are read-only.");

	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("Assets are read-only.");

	protected override void Dispose(bool disposing)
	{
		if (IsDisposed)
		{
			return;
		}

		AAsset_close(Handle);
		IsDisposed = true;
		// Handle = default;
		GC.SuppressFinalize(this);
	}

	// ---- Members beyond the Stream surface. ----

	/// <summary>Bytes still readable from the current position.</summary>
	public long RemainingLength
	{
		get
		{
			ulong remaining = AAsset_getRemainingLength64(Handle);
			GC.KeepAlive(this);
			return (long)remaining;
		}
	}

	/// <summary>
	/// Buffer holding the entire asset contents — zero-copy access when the platform provides it.
	/// Valid until this wrapper is disposed. A NULL from the native call (compressed assets on some
	/// platforms) yields an empty span;
	/// </summary>
	public ReadOnlySpan<byte> Buffer
	{
		get
		{
			var succ = TryGetBuffer(out var buffer);
			if (!succ) throw new IOException("Failed to retrive buffer via 'AAsset_getBuffer'.");
			return buffer;
		}
	}

	public bool TryGetBuffer(out ReadOnlySpan<byte> buffer)
	{
		void* bufferPtr = AAsset_getBuffer(Handle);
		GC.KeepAlive(this);
		buffer = new ReadOnlySpan<byte>(bufferPtr, checked((int)Length));
		return bufferPtr != default;
	}

	public byte* BufferUnsafe => (byte*)AAsset_getBuffer(Handle);

	/// <summary>True when the asset's internal buffer is ordinary RAM (i.e. not mmapped).</summary>
	public bool IsAllocated
	{
		get
		{
			bool allocated = AAsset_isAllocated(Handle) != 0;
			GC.KeepAlive(this);
			return allocated;
		}
	}

	/// <summary>
	/// Opens a file descriptor over the asset data (for mmap-style access). Returns the fd the
	/// caller owns (close it), or -1 when direct fd access is not possible (e.g. a compressed
	/// asset) — <paramref name="start"/>/<paramref name="length"/> are then unset.
	/// </summary>
	public int OpenFileDescriptor(out ulong start, out ulong length)
	{
		fixed (ulong* startPtr = &start)
		fixed (ulong* lengthPtr = &length)
		{
			int fd = AAsset_openFileDescriptor64(Handle, startPtr, lengthPtr);
			GC.KeepAlive(this);
			return fd;
		}
	}
}
