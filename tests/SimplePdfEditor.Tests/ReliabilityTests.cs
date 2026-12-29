using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using Com.Mark.SimplePdfEditor.ViewModels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Com.Mark.SimplePdfEditor.Tests;

public sealed class ReliabilityTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        $"SimplePdfEditorReliabilityTests-{Guid.NewGuid():N}");

    public ReliabilityTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void FileLogger_WritesMessageAndException()
    {
        using var provider = new FileLoggerProvider(_directory);

        provider.CreateLogger("Test").LogError(new InvalidOperationException("boom"), "儲存失敗");

        var content = File.ReadAllText(Assert.Single(Directory.GetFiles(_directory, "app-*.log")));
        Assert.Contains("儲存失敗", content);
        Assert.Contains("boom", content);
    }

    [Fact]
    public async Task SessionService_ReportsFailureWhenFileCannotBeWritten()
    {
        // 目標路徑是資料夾，無法覆寫
        var service = new BrowsingSessionService(NullLogger<BrowsingSessionService>.Instance, _directory);

        Assert.False(await service.SaveAsync(new BrowsingSessionState()));
    }

    [Fact]
    public async Task Recovery_RestoresUnsavedChanges()
    {
        var store = CreateStore();
        var source = await CreatePdfAsync("source.pdf");
        var original = CreateViewModel(store);
        var tab = await original.OpenDocumentAsync(source);
        tab!.InsertBlankPageAfterCurrent();

        await original.AutoSaveRecoveryAsync();

        var restarted = CreateViewModel(store);
        var session = await restarted.LoadRecoveryAsync();
        Assert.NotNull(session);
        await restarted.RestoreRecoveryAsync(session, passwordPrompt: null);

        var restored = Assert.Single(restarted.Documents);
        Assert.True(restored.IsDirty);
        Assert.Equal(2, restored.PageCount);
    }

    [Fact]
    public async Task Recovery_SkipsAndKeepsCopyWhenSourceChanged()
    {
        var store = CreateStore();
        var source = await CreatePdfAsync("source.pdf");
        var original = CreateViewModel(store);
        var tab = await original.OpenDocumentAsync(source);
        tab!.InsertBlankPageAfterCurrent();
        await original.AutoSaveRecoveryAsync();
        File.SetLastWriteTimeUtc(source, DateTime.UtcNow.AddMinutes(5));

        var restarted = CreateViewModel(store);
        await restarted.RestoreRecoveryAsync((await restarted.LoadRecoveryAsync())!, passwordPrompt: null);

        Assert.Empty(restarted.Documents);
        Assert.True(restarted.IsInfoBarError);
        Assert.True(File.Exists(Path.Combine(_directory, "recovery.unrestored.json")));
    }

    [Fact]
    public async Task Recovery_IsRemovedOnceNothingIsUnsaved()
    {
        var store = CreateStore();
        var source = await CreatePdfAsync("source.pdf");
        var viewModel = CreateViewModel(store);
        var tab = await viewModel.OpenDocumentAsync(source);
        tab!.InsertBlankPageAfterCurrent();
        await viewModel.AutoSaveRecoveryAsync();

        Assert.True(await viewModel.SaveDocumentAsync(tab));
        await viewModel.AutoSaveRecoveryAsync();

        Assert.Null(await viewModel.LoadRecoveryAsync());
    }

    [Fact]
    public async Task Save_CancelledMidwayLeavesTargetUntouched()
    {
        var target = await CreatePdfAsync("target.pdf");
        var before = await File.ReadAllBytesAsync(target);
        var edit = new PdfSharpEditService(NullLogger<PdfSharpEditService>.Instance);
        using var cancellation = new CancellationTokenSource();
        var progress = new CallbackProgress(_ => cancellation.Cancel());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => edit.SaveDocumentAsync(
            [new PdfPageModel(), new PdfPageModel()],
            target,
            cancellation.Token,
            flattenAnnotations: true,
            progress));

        Assert.Equal(before, await File.ReadAllBytesAsync(target));
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [Fact]
    public void ByteBudgetCache_EvictsLeastRecentlyUsedWhenOverBudget()
    {
        var cache = new ByteBudgetLruCache<byte[]>(maxCount: 10, maxBytes: 100, bytes => bytes.Length);
        cache.Add("a", new byte[40]);
        cache.Add("b", new byte[40]);
        Assert.NotNull(cache.Get("a"));

        cache.Add("c", new byte[40]);

        Assert.Null(cache.Get("b"));
        Assert.NotNull(cache.Get("a"));
        Assert.Equal(80, cache.TotalBytes);
    }

    [Fact]
    public void ByteBudgetCache_IgnoresItemLargerThanBudget()
    {
        var cache = new ByteBudgetLruCache<byte[]>(maxCount: 10, maxBytes: 100, bytes => bytes.Length);
        cache.Add("a", new byte[40]);

        cache.Add("huge", new byte[101]);

        Assert.NotNull(cache.Get("a"));
        Assert.Equal(1, cache.Count);
    }

    private RecoveryStore CreateStore() =>
        new(NullLogger<BrowsingSessionService>.Instance, Path.Combine(_directory, "recovery.json"));

    private MainViewModel CreateViewModel(IRecoveryStore store) =>
        BrowsingSessionTests.CreateMainViewModel(
            new UserSettings(),
            new BrowsingSessionService(NullLogger<BrowsingSessionService>.Instance, Path.Combine(_directory, "session.json")),
            store);

    private async Task<string> CreatePdfAsync(string name)
    {
        var path = Path.Combine(_directory, name);
        var edit = new PdfSharpEditService(NullLogger<PdfSharpEditService>.Instance);
        await edit.SaveDocumentAsync([new PdfPageModel()], path);
        return path;
    }

    private sealed class CallbackProgress(Action<OperationProgress> callback) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value) => callback(value);
    }
}
