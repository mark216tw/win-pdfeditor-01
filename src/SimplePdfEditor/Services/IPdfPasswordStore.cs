namespace Com.Mark.SimplePdfEditor.Services;

public interface IPdfPasswordStore
{
    void SetPassword(string filePath, string? password);

    string? GetPassword(string filePath);

    void RemovePassword(string filePath);
}
