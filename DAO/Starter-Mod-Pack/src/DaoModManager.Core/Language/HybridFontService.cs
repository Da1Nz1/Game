using System.Text;
using System.Text.RegularExpressions;
using DaoModManager.Core.Models;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.Language;

public sealed class HybridFontService
{
    private readonly string _dataRoot;
    public HybridFontService(string dataRoot) => _dataRoot = dataRoot;

    public HybridFontResult Build(HybridFontRequest request, TimeSpan? timeout = null)
    {
        var result = new HybridFontResult();
        foreach (var (label, path) in new[]
                 {
                     ("guiexport.erf", request.ErfPath), ("原始 3DM GFX", request.OriginalGfxPath),
                     ("LXGW WenKai TTF", request.TtfPath), ("固定生成器", request.BuilderPath),
                     ("Python", request.PythonPath)
                 })
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return Fail("HYBRID_INPUT_MISSING", $"缺少{label}：{path ?? "未选择"}。", result);
            result.InputHashes.Add($"{label}:{Hashing.Sha256File(path)}");
        }
        if (!string.Equals(Path.GetFileName(request.OriginalGfxPath), "fonts_en-us.gfx",
                StringComparison.OrdinalIgnoreCase))
            return Fail("HYBRID_INPUT_INVALID", "原始 3DM 字体输入必须是 fonts_en-us.gfx。", result);
        if (string.IsNullOrWhiteSpace(request.BuilderSha256) ||
            !Hashing.IsHexSha256(request.BuilderSha256))
            return Fail("HYBRID_BUILDER_UNPINNED",
                "生成器必须由用户选定并记录固定 SHA-256；未确认的脚本不执行。", result);
        if (!string.Equals(Hashing.Sha256File(request.BuilderPath), request.BuilderSha256,
                StringComparison.OrdinalIgnoreCase))
            return Fail("HYBRID_BUILDER_HASH_MISMATCH", "生成器哈希与确认版本不一致。", result);

        if (!string.IsNullOrWhiteSpace(request.PrebuiltOutputPath))
        {
            if (!File.Exists(request.PrebuiltOutputPath))
                return Fail("HYBRID_INPUT_MISSING", "已确认成品不存在。", result);
            var outputHash = Hashing.Sha256File(request.PrebuiltOutputPath);
            if (string.Equals(outputHash, Hashing.Sha256File(request.OriginalGfxPath),
                    StringComparison.OrdinalIgnoreCase))
                return Fail("HYBRID_INPUT_INVALID",
                    "把原始 3DM GFX 当成成品混选；没有发生字体构建，拒绝部署。", result);
            if (!string.IsNullOrWhiteSpace(request.PrebuiltOutputSha256) &&
                !string.Equals(outputHash, request.PrebuiltOutputSha256, StringComparison.OrdinalIgnoreCase))
                return Fail("HYBRID_HASH_MISMATCH", "成品哈希与已确认记录不一致。", result);
            result.Success = true;
            result.OutputPath = Path.GetFullPath(request.PrebuiltOutputPath);
            result.OutputSha256 = outputHash;
            result.OutputLength = new FileInfo(result.OutputPath).Length;
            result.LogLines.Add("使用玩家提供且已确认的成品；未执行生成器。");
            return result;
        }

        var staging = Path.Combine(_dataRoot, "font-builds", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            var (code, stdout, stderr) = ProcessUtil.Run(request.PythonPath,
                [request.BuilderPath, request.ErfPath, request.OriginalGfxPath, request.TtfPath,
                    "--out", staging],
                workingDir: Path.GetDirectoryName(request.BuilderPath),
                timeout: timeout ?? TimeSpan.FromMinutes(15), maxOutputChars: 512_000);
            result.LogLines.AddRange(RedactOutput(stdout, stderr));
            if (code != 0)
            {
                TryDelete(staging);
                return Fail("HYBRID_BUILD_FAILED",
                    $"生成器返回非零（{code}）；语言目录未改动，可改用标准 3DM 双语。", result);
            }
            var output = Path.Combine(staging, "fonts_en-us.gfx");
            if (!File.Exists(output))
            {
                TryDelete(staging);
                return Fail("HYBRID_OUTPUT_MISSING", "生成器未产生 fonts_en-us.gfx。", result);
            }
            var outputHash = Hashing.Sha256File(output);
            if (string.Equals(outputHash, Hashing.Sha256File(request.OriginalGfxPath),
                    StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(staging);
                return Fail("HYBRID_OUTPUT_INVALID", "输出与原始 3DM GFX 完全相同，拒绝作为混合字体。", result);
            }
            result.Success = true;
            result.OutputPath = output;
            result.OutputSha256 = outputHash;
            result.OutputLength = new FileInfo(output).Length;
            result.Message = "混合字体已生成到私有暂存目录；仅会部署 fonts_en-us.gfx。";
            return result;
        }
        catch (Exception ex)
        {
            TryDelete(staging);
            return Fail("HYBRID_BUILD_FAILED", $"生成失败：{ex.Message}", result);
        }
    }

    private static HybridFontResult Fail(string code, string message, HybridFontResult result)
    {
        result.Success = false;
        result.ErrorCode = code;
        result.Message = message;
        return result;
    }

    private static IEnumerable<string> RedactOutput(string stdout, string stderr)
    {
        var lines = (stdout + "\n" + stderr).Split('\n')
            .Select(l => l.TrimEnd('\r'))
            .Where(l => l.Length > 0).Take(200);
        foreach (var line in lines)
            yield return Regex.Replace(line, @"[A-Za-z]:\\[^\s""']+", "<本地路径>");
    }

    private static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
    }
}
