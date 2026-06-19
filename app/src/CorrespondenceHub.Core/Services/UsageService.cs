using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace CorrespondenceHub.Core.Services;

public sealed record UsageWindow(double PercentUsed, DateTimeOffset ResetsAt)
{
    public double PercentRemaining => Math.Max(0, 100.0 - PercentUsed);
    public bool HasReset => ResetsAt != default;
}

public sealed record UsageStatus(UsageWindow? FiveHour, UsageWindow? Weekly);

/// <summary>
/// Fetches live account usage from Anthropic's (undocumented) OAuth usage endpoint —
/// the same source the interactive `claude /usage` command uses. Returns ONLY percentage
/// utilization + reset times (no token-unit balance exists at the account level).
/// Fragile by nature: any failure should surface unintrusively (caller shows red "?").
/// </summary>
public sealed class UsageService
{
    private const string Endpoint = "https://api.anthropic.com/api/oauth/usage";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly string _credentialsPath;

    public UsageService(string? credentialsPath = null)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        _credentialsPath = credentialsPath ?? Path.Combine(home, ".claude", ".credentials.json");
    }

    public async Task<UsageStatus> GetAsync(CancellationToken ct = default)
    {
        string token = ReadToken();
        using var req = new HttpRequestMessage(HttpMethod.Get, Endpoint);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Headers.Add("anthropic-beta", "oauth-2025-04-20");
        req.Headers.Add("anthropic-version", "2023-06-01");
        req.Headers.UserAgent.ParseAdd("claude-cli");

        using var resp = await Http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var root = doc.RootElement;
        return new UsageStatus(ParseWindow(root, "five_hour"), ParseWindow(root, "seven_day"));
    }

    private static UsageWindow? ParseWindow(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var w) || w.ValueKind != JsonValueKind.Object) return null;
        double util = w.TryGetProperty("utilization", out var u) && u.ValueKind == JsonValueKind.Number ? u.GetDouble() : 0;
        DateTimeOffset reset = default;
        if (w.TryGetProperty("resets_at", out var r) && r.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(r.GetString(), out var dt)) reset = dt;
        return new UsageWindow(util, reset);
    }

    private string ReadToken()
    {
        var json = File.ReadAllText(_credentialsPath);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("claudeAiOauth").GetProperty("accessToken").GetString()
            ?? throw new InvalidOperationException("No OAuth access token found.");
    }
}
