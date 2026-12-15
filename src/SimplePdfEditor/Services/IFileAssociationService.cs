namespace Com.Mark.SimplePdfEditor.Services;

public interface IFileAssociationService
{
    bool IsPdfAssociated();

    void RegisterPdfAssociation();

    void UnregisterPdfAssociation();

    void OpenWindowsDefaultAppsSettings();
}
