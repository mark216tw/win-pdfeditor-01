using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using Com.Mark.SimplePdfEditor.Models;
using Microsoft.Extensions.Logging;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Com.Mark.SimplePdfEditor.Services;

public sealed class AnnotationStore : IAnnotationStore
{
    public const string SidecarExtension = ".annotations.json";
    public const string EmbeddedCatalogKey = "/SimplePdfEditorAnnotations";
    private const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ILogger<AnnotationStore> _logger;
    private readonly IPdfPasswordStore? _passwordStore;

    public AnnotationStore(
        ILogger<AnnotationStore> logger,
        IPdfPasswordStore? passwordStore = null)
    {
        _logger = logger;
        _passwordStore = passwordStore;
    }

    public static byte[] SerializeEmbeddedPayload(IReadOnlyList<PdfPageModel> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        var document = new SidecarDocument
        {
            Version = CurrentVersion,
            PdfLength = 0,
            Pages = pages.Select(p => new SidecarPage
            {
                Annotations = p.Annotations.Select(a => a.Clone()).ToList()
            }).ToList()
        };

        using var memory = new MemoryStream();
        using (var gzip = new GZipStream(memory, CompressionLevel.Optimal, leaveOpen: true))
        {
            JsonSerializer.Serialize(gzip, document, SerializerOptions);
        }

        return memory.ToArray();
    }

    public string GetSidecarPath(string pdfPath)
    {
        if (string.IsNullOrWhiteSpace(pdfPath))
        {
            return string.Empty;
        }

        return pdfPath + SidecarExtension;
    }

    public async Task SaveAsync(
        string pdfPath,
        IReadOnlyList<PdfPageModel> pages,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pages);
        if (string.IsNullOrWhiteSpace(pdfPath))
        {
            throw new ArgumentException("必須指定 PDF 檔案路徑。", nameof(pdfPath));
        }

        var sidecarPath = GetSidecarPath(pdfPath);
        var pdfLength = File.Exists(pdfPath) ? new FileInfo(pdfPath).Length : 0;
        var document = new SidecarDocument
        {
            Version = CurrentVersion,
            PdfLength = pdfLength,
            Pages = pages.Select(p => new SidecarPage
            {
                Annotations = p.Annotations.Select(a => a.Clone()).ToList()
            }).ToList()
        };

        var directory = Path.GetDirectoryName(sidecarPath);
        var tempPath = Path.Combine(
            string.IsNullOrEmpty(directory) ? Path.GetTempPath() : directory,
            $".{Path.GetFileName(sidecarPath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer.SerializeAsync(stream, document, SerializerOptions, cancellationToken)
                    .ConfigureAwait(false);
            }

            File.Move(tempPath, sidecarPath, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "儲存可編輯標註旁檔失敗：{SidecarPath}", sidecarPath);
            TryDeleteFile(tempPath);
            throw;
        }
    }

    public async Task<bool> ApplyToPagesAsync(
        string pdfPath,
        IReadOnlyList<PdfPageModel> pages,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pages);
        if (await TryApplyEmbeddedFromPdfAsync(pdfPath, pages, cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        var sidecarPath = GetSidecarPath(pdfPath);
        if (string.IsNullOrWhiteSpace(sidecarPath) || !File.Exists(sidecarPath))
        {
            return false;
        }

        try
        {
            await using var stream = File.OpenRead(sidecarPath);
            var document = await JsonSerializer.DeserializeAsync<SidecarDocument>(
                stream,
                SerializerOptions,
                cancellationToken).ConfigureAwait(false);

            if (document is null || document.Version != CurrentVersion || document.Pages.Count != pages.Count)
            {
                _logger.LogWarning("忽略格式不符的可編輯標註旁檔：{SidecarPath}", sidecarPath);
                return false;
            }

            var currentLength = File.Exists(pdfPath) ? new FileInfo(pdfPath).Length : 0;
            if (document.PdfLength > 0 && currentLength > 0 && document.PdfLength != currentLength)
            {
                _logger.LogWarning("PDF 檔案已變更，忽略過期的可編輯標註旁檔：{SidecarPath}", sidecarPath);
                return false;
            }

            ApplyDocumentToPages(document, pages);
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "讀取可編輯標註旁檔失敗：{SidecarPath}", sidecarPath);
            return false;
        }
    }

    private async Task<bool> TryApplyEmbeddedFromPdfAsync(
        string pdfPath,
        IReadOnlyList<PdfPageModel> pages,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(pdfPath) || !File.Exists(pdfPath))
        {
            return false;
        }

        try
        {
            return await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var password = _passwordStore?.GetPassword(pdfPath);
                using var pdf = string.IsNullOrEmpty(password)
                    ? PdfReader.Open(pdfPath, PdfDocumentOpenMode.Import)
                    : PdfReader.Open(pdfPath, password, PdfDocumentOpenMode.Import);

                var embeddedDict = pdf.Internals.Catalog.Elements.GetDictionary(EmbeddedCatalogKey);
                var rawBytes = embeddedDict?.Stream?.Value;
                if (rawBytes is null || rawBytes.Length == 0)
                {
                    return false;
                }

                using var input = new MemoryStream(rawBytes, writable: false);
                using var gzip = new GZipStream(input, CompressionMode.Decompress);
                var document = JsonSerializer.Deserialize<SidecarDocument>(gzip, SerializerOptions);
                if (document is null || document.Version != CurrentVersion || document.Pages.Count != pages.Count)
                {
                    return false;
                }

                ApplyDocumentToPages(document, pages);
                return true;
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "讀取 PDF 內嵌標註略過：{PdfPath}", pdfPath);
            return false;
        }
    }

    private static void ApplyDocumentToPages(SidecarDocument document, IReadOnlyList<PdfPageModel> pages)
    {
        for (var i = 0; i < pages.Count; i++)
        {
            pages[i].Annotations.Clear();
            pages[i].Annotations.AddRange(document.Pages[i].Annotations);
        }
    }

    public void DeleteSidecar(string pdfPath)
    {
        var sidecarPath = GetSidecarPath(pdfPath);
        if (string.IsNullOrWhiteSpace(sidecarPath))
        {
            return;
        }

        try
        {
            if (File.Exists(sidecarPath))
            {
                File.Delete(sidecarPath);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "刪除可編輯標註旁檔失敗：{SidecarPath}", sidecarPath);
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // 忽略暫存檔清理失敗
        }
    }

    private sealed class SidecarDocument
    {
        public int Version { get; set; }

        public long PdfLength { get; set; }

        public List<SidecarPage> Pages { get; set; } = [];
    }

    private sealed class SidecarPage
    {
        public List<PageAnnotation> Annotations { get; set; } = [];
    }
}
