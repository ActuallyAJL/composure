using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace CorrespondenceHub.Core.Services;

public sealed record SoftenResult(
    string Verdict, string Text, string Note,
    int InputTokens, int OutputTokens, int CacheCreationTokens, int CacheReadTokens)
{
    public bool IsAcceptable => string.Equals(Verdict, "ACCEPTABLE", StringComparison.OrdinalIgnoreCase);
    public int TotalTokens => InputTokens + OutputTokens + CacheCreationTokens + CacheReadTokens;
}

/// <summary>
/// Runs a draft through the headless `claude -p` softening check, reusing the same
/// rubric (config/soften.system.md) and voice profile (voice.md) as the CLI tool.
/// Token-thrifty: default system prompt replaced, tools + MCP disabled, cheap model.
/// </summary>
public sealed class SoftenerService
{
    private readonly string _claude;
    private readonly string _systemPromptPath;
    private readonly string _voicePath;
    private readonly string _engineDir;
    private readonly string _caBundle;
    private readonly string _model;

    public SoftenerService(
        string? claudeExe = null,
        string? systemPromptPath = null,
        string? voicePath = null,
        string model = "sonnet")
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        // TODO(distribution): bundle the rubric + a default voice profile with the app,
        // and keep the user's personal voice.md under their profile. Hardcoded for MVP.
        const string repo = @"c:\Users\H1683\workspace\sandbox\composure";
        _claude = claudeExe ?? Path.Combine(home, ".local", "bin", "claude.exe");
        _systemPromptPath = systemPromptPath ?? Path.Combine(repo, "config", "soften.system.md");
        _voicePath = voicePath ?? Path.Combine(repo, "voice.md");
        _engineDir = Path.Combine(home, ".local", "correspondence-engine");
        _caBundle = Path.Combine(home, ".local", "ca-bundle.pem");
        _model = model;
        Directory.CreateDirectory(_engineDir);
    }

    public async Task<SoftenResult> CheckAsync(string draft, string? to = null, string? replyingTo = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(draft)) throw new ArgumentException("Draft is empty.");
        if (!File.Exists(_claude)) throw new FileNotFoundException($"claude.exe not found at {_claude}");

        string rubric = File.Exists(_systemPromptPath) ? await File.ReadAllTextAsync(_systemPromptPath, ct) : "";
        string voice = File.Exists(_voicePath) ? await File.ReadAllTextAsync(_voicePath, ct) : "(no voice profile)";
        string system = rubric +
            "\n\n----------------------------------------------------------------------\n" +
            "# VOICE PROFILE (how this person sounds — preserve it)\n" +
            "----------------------------------------------------------------------\n" + voice;

        var ctx = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(to)) ctx.Append("Recipient: ").Append(to).Append("\n\n");
        if (!string.IsNullOrWhiteSpace(replyingTo)) ctx.Append("Replying to:\n").Append(replyingTo).Append("\n\n");
        string user = ctx + "# DRAFT TO CHECK\n" + draft;

        string noMcp = Path.Combine(_engineDir, "no-mcp.json");
        if (!File.Exists(noMcp)) await File.WriteAllTextAsync(noMcp, "{\"mcpServers\":{}}", ct);

        var psi = new ProcessStartInfo
        {
            FileName = _claude,
            WorkingDirectory = _engineDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var a in new[]
        {
            "-p", user,
            "--system-prompt", system,
            "--model", _model,
            "--output-format", "json",
            "--tools", "",
            "--strict-mcp-config",
            "--mcp-config", noMcp,
            "--setting-sources", "user",
            "--no-session-persistence",
        }) psi.ArgumentList.Add(a);

        if (File.Exists(_caBundle) && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NODE_EXTRA_CA_CERTS")))
            psi.Environment["NODE_EXTRA_CA_CERTS"] = _caBundle;

        using var proc = new Process { StartInfo = psi };
        proc.Start();
        var stdoutTask = proc.StandardOutput.ReadToEndAsync(ct);
        var stderrTask = proc.StandardError.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct);
        string outText = await stdoutTask;
        string err = await stderrTask;

        string? envelope = outText.Split('\n')
            .Select(l => l.Trim())
            .LastOrDefault(l => l.StartsWith("{") && l.Contains("\"type\""));
        if (envelope is null) throw new InvalidOperationException("No result from claude. " + err);

        using var doc = JsonDocument.Parse(envelope);
        var root = doc.RootElement;
        if (root.TryGetProperty("is_error", out var ie) && ie.GetBoolean())
            throw new InvalidOperationException("claude error: " + root.GetProperty("result").GetString());
        string result = root.GetProperty("result").GetString() ?? "";
        int inTok = 0, outTok = 0, cacheCreate = 0, cacheRead = 0;
        if (root.TryGetProperty("usage", out var u) && u.ValueKind == JsonValueKind.Object)
        {
            inTok = GetInt(u, "input_tokens");
            outTok = GetInt(u, "output_tokens");
            cacheCreate = GetInt(u, "cache_creation_input_tokens");
            cacheRead = GetInt(u, "cache_read_input_tokens");
        }

        string payload = result.Trim();
        if (payload.StartsWith("```"))
        {
            int nl = payload.IndexOf('\n');
            if (nl >= 0) payload = payload[(nl + 1)..];
            if (payload.EndsWith("```")) payload = payload[..^3];
            payload = payload.Trim();
        }

        try
        {
            using var pj = JsonDocument.Parse(payload);
            var pr = pj.RootElement;
            return new SoftenResult(
                pr.TryGetProperty("verdict", out var v) ? v.GetString() ?? "REVISED" : "REVISED",
                pr.TryGetProperty("text", out var t) ? t.GetString() ?? draft : draft,
                pr.TryGetProperty("note", out var n) ? n.GetString() ?? "" : "",
                inTok, outTok, cacheCreate, cacheRead);
        }
        catch
        {
            return new SoftenResult("REVISED", result, "(could not parse structured verdict)",
                inTok, outTok, cacheCreate, cacheRead);
        }
    }

    private static int GetInt(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.Number ? e.GetInt32() : 0;
}
