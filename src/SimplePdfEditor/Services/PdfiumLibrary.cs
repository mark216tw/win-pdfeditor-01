using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace Com.Mark.SimplePdfEditor.Services;

/// <summary>
/// 管理原生 PDFium 函式庫生命週期、執行緒序列化鎖與檔案載入快取。
/// </summary>
public sealed class PdfiumLibrary : IDisposable
{
    private const int MaxCachedDocuments = 4;

    private static readonly object InitLock = new();
    private static bool _resolverRegistered;
    private static bool _libraryInitialized;
    private static bool _libraryAvailable;

    private readonly object _syncLock = new();
    private readonly Dictionary<string, CachedPdfiumDocument> _documents = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<string> _lruOrder = new();
    private readonly IPdfPasswordStore? _passwordStore;
    private readonly ILogger<PdfiumLibrary> _logger;
    private bool _disposed;

    public PdfiumLibrary(ILogger<PdfiumLibrary> logger, IPdfPasswordStore? passwordStore = null)
    {
        _logger = logger;
        _passwordStore = passwordStore;
        EnsureInitialized();
    }

    public bool IsAvailable => _libraryAvailable && !_disposed;

    public object SyncLock => _syncLock;

    public nint GetOrOpenDocumentLocked(string filePath)
    {
        if (!IsAvailable || string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return 0;
        }

        var info = new FileInfo(filePath);
        var length = info.Length;
        var lastWriteTicks = info.LastWriteTimeUtc.Ticks;

        if (_documents.TryGetValue(filePath, out var cached))
        {
            if (cached.Length == length && cached.LastWriteTicks == lastWriteTicks)
            {
                _lruOrder.Remove(cached.Node);
                _lruOrder.AddFirst(cached.Node);
                return cached.Handle;
            }

            RemoveDocumentLocked(filePath);
        }

        var fileBytes = File.ReadAllBytes(filePath);
        if (fileBytes.Length == 0)
        {
            return 0;
        }

        var pinned = GCHandle.Alloc(fileBytes, GCHandleType.Pinned);
        try
        {
            var password = _passwordStore?.GetPassword(filePath);
            var handle = PdfiumNative.FPDF_LoadMemDocument(
                pinned.AddrOfPinnedObject(),
                fileBytes.Length,
                string.IsNullOrEmpty(password) ? null : password);

            if (handle == 0)
            {
                pinned.Free();
                return 0;
            }

            var node = _lruOrder.AddFirst(filePath);
            _documents[filePath] = new CachedPdfiumDocument(node, handle, pinned, length, lastWriteTicks);

            while (_documents.Count > MaxCachedDocuments && _lruOrder.Last is not null)
            {
                RemoveDocumentLocked(_lruOrder.Last.Value);
            }

            return handle;
        }
        catch
        {
            if (pinned.IsAllocated)
            {
                pinned.Free();
            }

            throw;
        }
    }

    public void InvalidateFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        lock (_syncLock)
        {
            RemoveDocumentLocked(filePath);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        lock (_syncLock)
        {
            foreach (var doc in _documents.Values)
            {
                doc.Close();
            }

            _documents.Clear();
            _lruOrder.Clear();
        }
    }

    private void RemoveDocumentLocked(string filePath)
    {
        if (_documents.Remove(filePath, out var existing))
        {
            _lruOrder.Remove(existing.Node);
            existing.Close();
        }
    }

    private void EnsureInitialized()
    {
        lock (InitLock)
        {
            if (_libraryInitialized)
            {
                return;
            }

            _libraryInitialized = true;
            try
            {
                if (!_resolverRegistered)
                {
                    NativeLibrary.SetDllImportResolver(typeof(PdfiumNative).Assembly, ResolvePdfiumLibrary);
                    _resolverRegistered = true;
                }

                PdfiumNative.FPDF_InitLibrary();
                _libraryAvailable = true;
            }
            catch (Exception ex)
            {
                _libraryAvailable = false;
                _logger.LogWarning(ex, "無法載入原生 PDFium 引擎，將自動降級至系統內建引擎。");
            }
        }
    }

    private static nint ResolvePdfiumLibrary(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!string.Equals(libraryName, PdfiumNative.LibraryName, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        var rid = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.Arm64 => "win-arm64",
            Architecture.X64 => "win-x64",
            Architecture.X86 => "win-x86",
            _ => "win-x64"
        };

        var baseDir = AppContext.BaseDirectory;
        string[] candidates =
        [
            Path.Combine(baseDir, "pdfium.dll"),
            Path.Combine(baseDir, "runtimes", rid, "native", "pdfium.dll"),
            Path.Combine(baseDir, rid, "native", "pdfium.dll")
        ];

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out var handle))
            {
                return handle;
            }
        }

        return NativeLibrary.TryLoad(libraryName, assembly, searchPath, out var fallbackHandle)
            ? fallbackHandle
            : 0;
    }

    private sealed class CachedPdfiumDocument(
        LinkedListNode<string> node,
        nint handle,
        GCHandle pinnedBytes,
        long length,
        long lastWriteTicks)
    {
        public LinkedListNode<string> Node { get; } = node;

        public nint Handle { get; } = handle;

        public long Length { get; } = length;

        public long LastWriteTicks { get; } = lastWriteTicks;

        public void Close()
        {
            if (Handle != 0)
            {
                PdfiumNative.FPDF_CloseDocument(Handle);
            }

            if (pinnedBytes.IsAllocated)
            {
                pinnedBytes.Free();
            }
        }
    }
}
