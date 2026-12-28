namespace DaoModManager.Core.Planning;

/// <summary>模组自带的文本表（AddIns/**/*.tlk）。override 里的同名文本表会盖过它，两者可以同时存在。</summary>
public static class AddInText
{
    public static bool IsAddInText(string relativePath)
    {
        var p = relativePath.Replace('\\', '/');
        return p.EndsWith(".tlk", StringComparison.OrdinalIgnoreCase) &&
               p.StartsWith("AddIns/", StringComparison.OrdinalIgnoreCase);
    }
}
