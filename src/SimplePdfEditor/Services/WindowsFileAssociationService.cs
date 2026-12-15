using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Com.Mark.SimplePdfEditor.Services;

public sealed class WindowsFileAssociationService : IFileAssociationService
{
    public const string ProgId = "Com.Mark.SimplePdfEditor.Document";
    private const string AppDisplayName = "簡單PDF編輯器";
    private const string AppDescription = "簡單、快速、輕量的 Windows 11 PDF 瀏覽與編輯工具";
    private const string CapabilitiesSubKey = @"Software\Com.Mark.SimplePdfEditor\Capabilities";
    private const string RegisteredAppsSubKey = @"Software\RegisteredApplications";
    private const uint ShcneAssocChanged = 0x08000000;
    private const uint ShcnfIdList = 0x0000;

    private readonly ILogger<WindowsFileAssociationService> _logger;
    private readonly string _executablePath;

    public WindowsFileAssociationService(ILogger<WindowsFileAssociationService> logger)
        : this(logger, Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "SimplePdfEditor.exe"))
    {
    }

    public WindowsFileAssociationService(ILogger<WindowsFileAssociationService> logger, string executablePath)
    {
        _logger = logger;
        _executablePath = executablePath;
    }

    public bool IsPdfAssociated()
    {
        try
        {
            using var commandKey = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{ProgId}\shell\open\command");
            var commandValue = commandKey?.GetValue(null) as string;
            if (string.IsNullOrWhiteSpace(commandValue))
            {
                return false;
            }

            using var openWithKey = Registry.CurrentUser.OpenSubKey(@"Software\Classes\.pdf\OpenWithProgids");
            var hasOpenWith = openWithKey?.GetValueNames()
                .Any(name => string.Equals(name, ProgId, StringComparison.OrdinalIgnoreCase)) == true;

            return hasOpenWith && commandValue.Contains(_executablePath, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "查詢 PDF 檔案關聯狀態失敗。");
            return false;
        }
    }

    public void RegisterPdfAssociation()
    {
        var openCommand = $"\"{_executablePath}\" \"%1\"";
        var iconLocation = $"\"{_executablePath}\",0";
        var exeFileName = Path.GetFileName(_executablePath);

        try
        {
            // 1. 註冊 ProgID（不需系統管理員權限，寫入 HKCU）
            using (var progIdKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}"))
            {
                progIdKey.SetValue(null, $"{AppDisplayName} 文件");
                progIdKey.SetValue("FriendlyTypeName", $"{AppDisplayName} 文件");
            }

            using (var iconKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}\DefaultIcon"))
            {
                iconKey.SetValue(null, iconLocation);
            }

            using (var commandKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}\shell\open\command"))
            {
                commandKey.SetValue(null, openCommand);
            }

            // 2. 註冊 .pdf OpenWithProgids 與 Applications
            using (var pdfOpenWithKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.pdf\OpenWithProgids"))
            {
                pdfOpenWithKey.SetValue(ProgId, string.Empty, RegistryValueKind.String);
            }

            using (var appCommandKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\Applications\{exeFileName}\shell\open\command"))
            {
                appCommandKey.SetValue(null, openCommand);
            }

            // 3. 註冊 Windows 11 系統預設應用程式識別能力（Capabilities）
            using (var capKey = Registry.CurrentUser.CreateSubKey(CapabilitiesSubKey))
            {
                capKey.SetValue("ApplicationName", AppDisplayName);
                capKey.SetValue("ApplicationDescription", AppDescription);
            }

            using (var assocKey = Registry.CurrentUser.CreateSubKey($@"{CapabilitiesSubKey}\FileAssociations"))
            {
                assocKey.SetValue(".pdf", ProgId);
            }

            using (var regAppsKey = Registry.CurrentUser.CreateSubKey(RegisteredAppsSubKey))
            {
                regAppsKey.SetValue("Com.Mark.SimplePdfEditor", CapabilitiesSubKey);
            }

            NotifyShellAssociationChanged();
            _logger.LogInformation("已註冊 .pdf 檔案關聯至 {ExePath}。", _executablePath);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "註冊 .pdf 檔案關聯失敗。");
            throw;
        }
    }

    public void UnregisterPdfAssociation()
    {
        var exeFileName = Path.GetFileName(_executablePath);

        try
        {
            Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\{ProgId}", throwOnMissingSubKey: false);
            Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\Applications\{exeFileName}", throwOnMissingSubKey: false);
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\Com.Mark.SimplePdfEditor", throwOnMissingSubKey: false);

            using (var pdfOpenWithKey = Registry.CurrentUser.OpenSubKey(@"Software\Classes\.pdf\OpenWithProgids", writable: true))
            {
                pdfOpenWithKey?.DeleteValue(ProgId, throwOnMissingValue: false);
            }

            using (var regAppsKey = Registry.CurrentUser.OpenSubKey(RegisteredAppsSubKey, writable: true))
            {
                regAppsKey?.DeleteValue("Com.Mark.SimplePdfEditor", throwOnMissingValue: false);
            }

            NotifyShellAssociationChanged();
            _logger.LogInformation("已移除 .pdf 檔案關聯設定。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "移除 .pdf 檔案關聯失敗。");
            throw;
        }
    }

    public void OpenWindowsDefaultAppsSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:defaultapps")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "無法開啟 Windows 預設應用程式設定頁面。");
            throw;
        }
    }

    private static void NotifyShellAssociationChanged()
    {
        SHChangeNotify(ShcneAssocChanged, ShcnfIdList, IntPtr.Zero, IntPtr.Zero);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);
}
