using System.Text;
using System.Text.Json;
using DaoModManager.Core.Models;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.Transactions;

public sealed class DiagnosticRecorder
{
    private readonly List<DiagnosticEvent> _events = new();
    private readonly AppProfile? _profile;

    public DiagnosticRecorder(AppProfile? profile = null) => _profile = profile;

    public IReadOnlyList<DiagnosticEvent> Events => _events;

    public void Add(string code, string messageZh, string stage, string? relativePath = null,
        string? expected = null, string? actual = null, string? transactionId = null,
        string severity = "info")
    {
        var safePath = relativePath;
        if (safePath is not null && Path.IsPathRooted(safePath))
        {
            safePath = "<本地路径>";
            if (_profile is not null)
                foreach (var root in new[] { _profile.GameRoot, _profile.UserRoot })
                {
                    if (!Path.IsPathFullyQualified(root)) continue;
                    try
                    {
                        var rel = Path.GetRelativePath(root, relativePath!).Replace('\\', '/');
                        if (Path.IsPathRooted(rel) || rel.Split('/').Contains("..")) continue;
                        safePath = rel;
                        break;
                    }
                    catch (ArgumentException) { }
                }
        }
        if (safePath is not null)
            safePath = safePath.Replace('\\', '/').Split('/').Contains("..")
                ? "<本地路径>" : Redaction.MaskAbsolutePaths(safePath);
        _events.Add(new DiagnosticEvent
        {
            Utc = DateTime.UtcNow,
            TransactionId = transactionId,
            Stage = stage,
            RelativePath = safePath,
            Code = code,
            ExpectedSha256 = expected,
            ActualSha256 = actual,
            MessageZh = _profile is null ? Redaction.MaskAbsolutePaths(messageZh) : Redaction.Redact(messageZh, _profile),
            Severity = severity
        });
    }

    public string ToJson()
    {
        var redacted = _events.Select(e => new DiagnosticEvent
        {
            Utc = e.Utc,
            TransactionId = e.TransactionId,
            Stage = e.Stage,
            RelativePath = e.RelativePath,
            Code = e.Code,
            ExpectedSha256 = e.ExpectedSha256,
            ActualSha256 = e.ActualSha256,
            MessageZh = _profile is null ? e.MessageZh : Redaction.Redact(e.MessageZh, _profile),
            Severity = e.Severity
        });
        return JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            generatedUtc = DateTime.UtcNow,
            environment = new
            {
                os = Environment.OSVersion.VersionString,
                arch = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString(),
                clr = Environment.Version.ToString()
            },
            events = redacted
        }, JsonDefaults.CamelCase);
    }

    public void WriteTo(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        FileSystemUtil.AtomicWriteText(path, ToJson());
    }
}
