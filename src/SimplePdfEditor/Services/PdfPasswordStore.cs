using System.Collections.Concurrent;

namespace Com.Mark.SimplePdfEditor.Services;

public sealed class PdfPasswordStore : IPdfPasswordStore
{
    private readonly ConcurrentDictionary<string, string> _passwords = new(StringComparer.OrdinalIgnoreCase);

    public void SetPassword(string filePath, string? password)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        if (string.IsNullOrEmpty(password))
        {
            _passwords.TryRemove(filePath, out _);
        }
        else
        {
            _passwords[filePath] = password;
        }
    }

    public string? GetPassword(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return null;
        }

        return _passwords.TryGetValue(filePath, out var password) ? password : null;
    }

    public void RemovePassword(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        _passwords.TryRemove(filePath, out _);
    }
}
