namespace Com.Mark.SimplePdfEditor.Services;

public interface IResourceService
{
    string GetString(string key);

    string Format(string key, params object[] args);
}
