using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using TaskbarQuota.Usage;
using TaskbarQuota.Usage.Providers;

namespace TaskbarQuota.Services;

public sealed record CodexAccountProfile(
    string Id,
    string Email,
    string Plan,
    bool IsActive,
    double? FiveHourRemaining = null,
    double? WeeklyRemaining = null,
    DateTimeOffset? FiveHourResetAt = null,
    DateTimeOffset? WeeklyResetAt = null,
    DateTimeOffset? FetchedAt = null);

/// <summary>
/// Manages local ChatGPT/Codex account profiles under %LOCALAPPDATA%\CodexTaskbar\profiles\
/// and launches official CLI sign-in flows directly from the QuotaBar flyout.
/// </summary>
public static class CodexAccountSwitcher
{
    private static readonly string BaseDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CodexTaskbar");

    private static readonly string ProfilesDir = Path.Combine(BaseDir, "profiles");
    private static readonly string MetaPath = Path.Combine(BaseDir, "profiles.json");
    private static readonly string CodexAuthPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".codex",
        "auth.json");

    public static List<CodexAccountProfile> LoadProfiles()
    {
        var result = new List<CodexAccountProfile>();
        if (!File.Exists(MetaPath))
            return result;

        try
        {
            var root = JsonNode.Parse(File.ReadAllText(MetaPath))?.AsObject();
            if (root is null)
                return result;

            string activeId = root["active_id"]?.GetValue<string>() ?? string.Empty;
            if (root["profiles"] is not JsonObject profilesObj)
                return result;

            foreach (var kv in profilesObj)
            {
                if (kv.Value is not JsonObject item)
                    continue;
                string id = item["id"]?.GetValue<string>() ?? kv.Key;
                string email = item["email"]?.GetValue<string>() ?? id;
                string plan = item["plan"]?.GetValue<string>() ?? string.Empty;
                double? fiveH = TryGetDouble(item, "five_hour_rem");
                double? weekly = TryGetDouble(item, "weekly_rem");
                DateTimeOffset? fiveReset = TryGetUnixTime(item, "five_hour_reset");
                DateTimeOffset? weekReset = TryGetUnixTime(item, "weekly_reset");
                DateTimeOffset? fetchedAt = TryGetUnixTime(item, "fetched_at");
                if (File.Exists(Path.Combine(ProfilesDir, id, "auth.json")))
                    result.Add(new CodexAccountProfile(
                        id, email, plan,
                        string.Equals(id, activeId, StringComparison.OrdinalIgnoreCase),
                        fiveH, weekly, fiveReset, weekReset, fetchedAt));
            }
        }
        catch
        {
            // Best-effort read of local profile index.
        }

        return result;
    }

    public static string ShortEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return "account";
        int at = email.IndexOf('@');
        string local = at > 0 ? email[..at] : email;
        if (local.Length > 17)
            local = local[..16];
        return at > 0 ? $"{local}…" : local;
    }

    public static bool SwitchTo(string targetId, out string message)
    {
        message = string.Empty;
        try
        {
            string targetAuth = Path.Combine(ProfilesDir, targetId, "auth.json");
            if (!File.Exists(targetAuth))
            {
                message = "Файл авторизации профиля не найден.";
                return false;
            }

            JsonObject root = LoadOrCreateMeta();
            string currentId = root["active_id"]?.GetValue<string>() ?? string.Empty;

            // Preserve refreshed token of current active profile before swapping.
            if (!string.IsNullOrEmpty(currentId) && File.Exists(CodexAuthPath))
            {
                string currentBackup = Path.Combine(ProfilesDir, currentId, "auth.json");
                Directory.CreateDirectory(Path.GetDirectoryName(currentBackup)!);
                AtomicCopy(CodexAuthPath, currentBackup);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(CodexAuthPath)!);
            AtomicCopy(targetAuth, CodexAuthPath);

            root["active_id"] = targetId;
            SaveMeta(root);
            message = "Аккаунт переключён";
            return true;
        }
        catch (Exception ex)
        {
            message = ex.Message;
            return false;
        }
    }

    public static bool RemoveProfile(string targetId, out string message)
    {
        message = string.Empty;
        try
        {
            JsonObject root = LoadOrCreateMeta();
            string activeId = root["active_id"]?.GetValue<string>() ?? string.Empty;
            if (string.Equals(activeId, targetId, StringComparison.OrdinalIgnoreCase))
            {
                message = "Сначала переключитесь на другой аккаунт";
                return false;
            }

            if (root["profiles"] is JsonObject profilesObj)
                profilesObj.Remove(targetId);

            SaveMeta(root);

            string profileDir = Path.Combine(ProfilesDir, targetId);
            if (Directory.Exists(profileDir))
                Directory.Delete(profileDir, recursive: true);

            message = "Аккаунт удалён";
            return true;
        }
        catch (Exception ex)
        {
            message = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Backs up the current Codex profile, launches official `codex login` (opens browser OAuth),
    /// and saves the newly signed-in account into %LOCALAPPDATA%\CodexTaskbar\profiles\.
    /// </summary>
    public static async Task<(bool Ok, string Message)> AddCodexAccountAsync(CancellationToken ct = default)
    {
        try
        {
            // Back up active auth.json before login so the previous account is never lost.
            BackupCurrentCodexAuth();

            var (exe, argsPrefix) = ResolveCodexCli();
            if (string.IsNullOrEmpty(exe))
                return (false, "Codex CLI не найден (npm i -g @openai/codex)");

            DateTime? beforeWriteUtc = File.Exists(CodexAuthPath) ? File.GetLastWriteTimeUtc(CodexAuthPath) : null;
            int exitCode = await RunProcessAsync(exe, $"{argsPrefix}login".Trim(), createNoWindow: true, TimeSpan.FromMinutes(3), ct).ConfigureAwait(false);
            if (exitCode != 0)
                return (false, "Вход в ChatGPT отменён");

            if (!File.Exists(CodexAuthPath))
                return (false, "Файл auth.json не создан после входа");

            var afterWriteUtc = File.GetLastWriteTimeUtc(CodexAuthPath);
            if (beforeWriteUtc is { } before && afterWriteUtc == before)
            {
                // Still save/sync current auth in case user re-authenticated the same account.
            }

            var (email, plan) = ExtractIdentityFromAuthJson(CodexAuthPath);
            string id = Slugify(email);

            string destAuth = Path.Combine(ProfilesDir, id, "auth.json");
            Directory.CreateDirectory(Path.GetDirectoryName(destAuth)!);
            AtomicCopy(CodexAuthPath, destAuth);

            JsonObject root = LoadOrCreateMeta();
            if (root["profiles"] is not JsonObject profilesObj)
            {
                profilesObj = new JsonObject();
                root["profiles"] = profilesObj;
            }

            profilesObj[id] = new JsonObject
            {
                ["id"] = id,
                ["email"] = email,
                ["plan"] = plan,
            };
            root["active_id"] = id;
            SaveMeta(root);

            EnableAndPinProvider(ProviderId.Codex);
            return (true, $"Добавлен {ShortEmail(email)}");
        }
        catch (OperationCanceledException)
        {
            return (false, "Время ожидания входа истекло");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    /// <summary>
    /// Launches the official CLI login flow for supported providers directly from the `+` menu.
    /// </summary>
    public static async Task<(bool Ok, string Message)> LoginProviderAsync(ProviderId provider, CancellationToken ct = default)
    {
        switch (provider)
        {
            case ProviderId.Codex:
                return await AddCodexAccountAsync(ct).ConfigureAwait(false);

            case ProviderId.Antigravity:
            {
                string? agy = AntigravityProvider.FindCli();
                if (string.IsNullOrEmpty(agy))
                    return (false, "Antigravity CLI (agy) не установлен");

                int exitCode = await RunProcessAsync(agy, "login", createNoWindow: true, TimeSpan.FromMinutes(3), ct).ConfigureAwait(false);
                if (exitCode != 0)
                    return (false, "Вход в Antigravity отменён");

                EnableAndPinProvider(ProviderId.Antigravity);
                return (true, "Antigravity подключён");
            }

            case ProviderId.Claude:
            {
                string? claude = FindExecutableOnPathOrKnown("claude.exe", "claude.cmd",
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "claude.exe"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm", "claude.cmd"));
                if (string.IsNullOrEmpty(claude))
                    return (false, "Claude Code CLI не найден");

                int exitCode = await RunProcessAsync(claude, "auth login", createNoWindow: false, TimeSpan.FromMinutes(3), ct).ConfigureAwait(false);
                if (exitCode != 0)
                    return (false, "Вход в Claude отменён");

                EnableAndPinProvider(ProviderId.Claude);
                return (true, "Claude подключён");
            }

            case ProviderId.Copilot:
            {
                string? gh = FindExecutableOnPathOrKnown("gh.exe");
                if (string.IsNullOrEmpty(gh))
                    return (false, "Установите GitHub CLI (gh) или добавьте токен в настройках");

                int exitCode = await RunProcessAsync(gh, "auth login -w", createNoWindow: false, TimeSpan.FromMinutes(3), ct).ConfigureAwait(false);
                if (exitCode != 0)
                    return (false, "Вход в GitHub Copilot отменён");

                EnableAndPinProvider(ProviderId.Copilot);
                return (true, "Copilot подключён");
            }

            case ProviderId.Cursor:
            case ProviderId.Grok:
            case ProviderId.Cline:
            case ProviderId.OpenCode:
            case ProviderId.Devin:
            {
                EnableAndPinProvider(provider);
                return (true, $"{provider} включён");
            }

            default:
                return (false, "Откройте настройки для подключения этого провайдера");
        }
    }

    public static bool SaveApiKeyAndEnableProvider(ProviderId provider, string apiKey, out string message)
    {
        message = string.Empty;
        string trimmed = (apiKey ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            message = "Введите API-ключ";
            return false;
        }

        try
        {
            CredentialStore.Instance.For(provider).ApiKey = trimmed;
            CredentialStore.Instance.Save();
            EnableAndPinProvider(provider);
            string name = provider switch
            {
                ProviderId.Zai => "GLM (Z.ai)",
                ProviderId.DeepSeek => "DeepSeek",
                ProviderId.Kimi => "Kimi",
                ProviderId.MiniMax => "MiniMax",
                ProviderId.OpenRouter => "OpenRouter",
                _ => provider.ToString(),
            };
            message = $"{name} подключён";
            return true;
        }
        catch (Exception ex)
        {
            message = ex.Message;
            return false;
        }
    }

    private static void EnableAndPinProvider(ProviderId provider)
    {
        try
        {
            ProviderDiscoveryService.EnableProvider(provider);
            WidgetSettingsService.SetProviderVisible(provider, true);
            WidgetSettingsService.SetProviderDashboardVisible(provider, true);
            WidgetSettingsService.SetProviderPinned(provider, true);
        }
        catch
        {
            // Best-effort UI settings sync.
        }
    }

    private static void BackupCurrentCodexAuth()
    {
        if (!File.Exists(CodexAuthPath))
            return;

        try
        {
            JsonObject root = LoadOrCreateMeta();
            string currentId = root["active_id"]?.GetValue<string>() ?? string.Empty;
            if (string.IsNullOrEmpty(currentId))
            {
                var (email, plan) = ExtractIdentityFromAuthJson(CodexAuthPath);
                currentId = Slugify(email);
                if (root["profiles"] is not JsonObject profilesObj)
                {
                    profilesObj = new JsonObject();
                    root["profiles"] = profilesObj;
                }
                profilesObj[currentId] = new JsonObject
                {
                    ["id"] = currentId,
                    ["email"] = email,
                    ["plan"] = plan,
                };
                root["active_id"] = currentId;
                SaveMeta(root);
            }

            string backupPath = Path.Combine(ProfilesDir, currentId, "auth.json");
            Directory.CreateDirectory(Path.GetDirectoryName(backupPath)!);
            AtomicCopy(CodexAuthPath, backupPath);
        }
        catch
        {
            // Never block adding a new account if backup metadata was unreadable.
        }
    }

    private static (string Email, string Plan) ExtractIdentityFromAuthJson(string authPath)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(authPath));
            var root = doc.RootElement;
            if (root.TryGetProperty("tokens", out var tokens)
                && tokens.ValueKind == JsonValueKind.Object
                && tokens.TryGetProperty("id_token", out var idTokenEl)
                && idTokenEl.ValueKind == JsonValueKind.String)
            {
                string? jwt = idTokenEl.GetString();
                if (!string.IsNullOrWhiteSpace(jwt))
                {
                    var parts = jwt.Split('.');
                    if (parts.Length >= 2)
                    {
                        byte[] payloadBytes = DecodeBase64Url(parts[1]);
                        using var payloadDoc = JsonDocument.Parse(payloadBytes);
                        var p = payloadDoc.RootElement;
                        string email = p.TryGetProperty("email", out var em) && em.ValueKind == JsonValueKind.String
                            ? em.GetString() ?? "ChatGPT Account"
                            : "ChatGPT Account";
                        string plan = string.Empty;
                        if (p.TryGetProperty("https://api.openai.com/auth", out var authObj)
                            && authObj.ValueKind == JsonValueKind.Object
                            && authObj.TryGetProperty("chatgpt_plan_type", out var pt)
                            && pt.ValueKind == JsonValueKind.String)
                        {
                            plan = (pt.GetString() ?? string.Empty).ToUpperInvariant();
                        }
                        return (email, plan);
                    }
                }
            }
        }
        catch
        {
            // Fall through to generic label.
        }

        return ($"account_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}", string.Empty);
    }

    private static byte[] DecodeBase64Url(string input)
    {
        string s = input.Replace('-', '+').Replace('_', '/');
        switch (s.Length % 4)
        {
            case 2: s += "=="; break;
            case 3: s += "="; break;
        }
        return Convert.FromBase64String(s);
    }

    private static (string Exe, string ArgsPrefix) ResolveCodexCli()
    {
        string jsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "npm", "node_modules", "@openai", "codex", "bin", "codex.js");
        string? node = FindExecutableOnPathOrKnown("node.exe");
        if (File.Exists(jsPath) && !string.IsNullOrEmpty(node))
            return (node, $"\"{jsPath}\" ");

        string? cmd = FindExecutableOnPathOrKnown("codex.cmd", "codex.exe",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm", "codex.cmd"));
        if (!string.IsNullOrEmpty(cmd))
            return (cmd, string.Empty);

        return (string.Empty, string.Empty);
    }

    private static string? FindExecutableOnPathOrKnown(params string[] namesOrPaths)
    {
        var pathEntries = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);

        foreach (var item in namesOrPaths)
        {
            if (Path.IsPathFullyQualified(item))
            {
                if (File.Exists(item))
                    return item;
                continue;
            }

            foreach (var dir in pathEntries)
            {
                string trimmed = dir.Trim().Trim('"');
                if (string.IsNullOrEmpty(trimmed)) continue;
                string full = Path.Combine(trimmed, item);
                if (File.Exists(full))
                    return full;
            }
        }
        return null;
    }

    private static async Task<int> RunProcessAsync(string fileName, string arguments, bool createNoWindow, TimeSpan timeout, CancellationToken ct)
    {
        bool isCmd = fileName.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)
                  || fileName.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);

        var psi = new ProcessStartInfo
        {
            FileName = isCmd ? "cmd.exe" : fileName,
            Arguments = isCmd ? $"/c \"\"{fileName}\" {arguments}\"" : arguments,
            UseShellExecute = false,
            CreateNoWindow = createNoWindow,
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException($"Не удалось запустить {fileName}");
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linked.CancelAfter(timeout);

        try
        {
            await proc.WaitForExitAsync(linked.Token).ConfigureAwait(false);
            return proc.ExitCode;
        }
        catch (OperationCanceledException)
        {
            try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
            throw;
        }
    }

    private static string Slugify(string text)
    {
        string s = Regex.Replace(text.Trim().ToLowerInvariant(), @"[^a-z0-9._-]+", "_").Trim('_');
        if (s.Length > 48)
            s = s[..48];
        return string.IsNullOrEmpty(s) ? $"acc_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}" : s;
    }

    private static JsonObject LoadOrCreateMeta()
    {
        if (File.Exists(MetaPath))
        {
            try
            {
                return JsonNode.Parse(File.ReadAllText(MetaPath))?.AsObject() ?? new JsonObject();
            }
            catch
            {
                // Recreate corrupt index.
            }
        }
        return new JsonObject();
    }

    private static void SaveMeta(JsonObject root)
    {
        Directory.CreateDirectory(BaseDir);
        File.WriteAllText(MetaPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    private static readonly SemaphoreSlim ProbeGate = new(1, 1);

    /// <summary>
    /// Persists the live active Codex quota into profiles.json so the active card always shows
    /// instant 5H/W values even right after reopen.
    /// </summary>
    public static void SaveActiveQuotaSnapshot(UsageSnapshot? usage)
    {
        if (usage is null)
            return;

        try
        {
            JsonObject root = LoadOrCreateMeta();
            string activeId = root["active_id"]?.GetValue<string>() ?? string.Empty;
            if (string.IsNullOrEmpty(activeId) || root["profiles"] is not JsonObject profilesObj)
                return;
            if (profilesObj[activeId] is not JsonObject item)
                return;

            double fiveRem = Math.Clamp(100.0 - usage.Primary.UsedPercent, 0, 100);
            item["five_hour_rem"] = Math.Round(fiveRem, 1);
            if (usage.Primary.ResetAt is { } pr)
                item["five_hour_reset"] = pr.ToUnixTimeSeconds();
            if (usage.Secondary is { } sec)
            {
                double weekRem = Math.Clamp(100.0 - sec.UsedPercent, 0, 100);
                item["weekly_rem"] = Math.Round(weekRem, 1);
                if (sec.ResetAt is { } sr)
                    item["weekly_reset"] = sr.ToUnixTimeSeconds();
            }
            item["fetched_at"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            SaveMeta(root);
        }
        catch
        {
            // Best-effort cache write.
        }
    }

    /// <summary>
    /// Probes inactive saved profiles in isolated temporary CODEX_HOME folders using the official
    /// `codex app-server` JSON-RPC endpoint so every account in the flyout shows real 5H/W limits.
    /// </summary>
    public static async Task<bool> ProbeInactiveAccountsAsync(bool force = false, CancellationToken ct = default)
    {
        if (!await ProbeGate.WaitAsync(0, ct).ConfigureAwait(false))
            return false;

        bool anyUpdated = false;
        try
        {
            var profiles = LoadProfiles();
            var now = DateTimeOffset.UtcNow;
            var targets = profiles
                .Where(p => !p.IsActive && (force || p.FiveHourRemaining is null || p.FetchedAt is null || (now - p.FetchedAt.Value) > TimeSpan.FromMinutes(2)))
                .ToList();

            foreach (var p in targets)
            {
                ct.ThrowIfCancellationRequested();
                string authFile = Path.Combine(ProfilesDir, p.Id, "auth.json");
                if (!File.Exists(authFile))
                    continue;

                var probed = await ProbeAuthFileAsync(authFile, ct).ConfigureAwait(false);
                if (probed is not { } snap)
                    continue;

                try
                {
                    JsonObject root = LoadOrCreateMeta();
                    if (root["profiles"] is JsonObject profilesObj && profilesObj[p.Id] is JsonObject item)
                    {
                        item["five_hour_rem"] = Math.Round(snap.FiveRem, 1);
                        if (snap.FiveReset > 0) item["five_hour_reset"] = snap.FiveReset;
                        if (snap.WeekRem is { } wr) item["weekly_rem"] = Math.Round(wr, 1);
                        if (snap.WeekReset > 0) item["weekly_reset"] = snap.WeekReset;
                        if (!string.IsNullOrWhiteSpace(snap.Plan)) item["plan"] = snap.Plan;
                        item["fetched_at"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                        SaveMeta(root);
                        anyUpdated = true;
                    }
                }
                catch
                {
                    // Continue probing remaining profiles.
                }
            }
        }
        finally
        {
            ProbeGate.Release();
        }
        return anyUpdated;
    }

    private static async Task<(double FiveRem, long FiveReset, double? WeekRem, long WeekReset, string Plan)?> ProbeAuthFileAsync(
        string authFile,
        CancellationToken ct)
    {
        var (exe, argsPrefix) = ResolveCodexCli();
        if (string.IsNullOrEmpty(exe))
            return null;

        string tmpHome = Path.Combine(Path.GetTempPath(), $"qb_probe_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpHome);
        try
        {
            string tmpAuth = Path.Combine(tmpHome, "auth.json");
            File.Copy(authFile, tmpAuth, overwrite: true);

            bool isCmd = exe.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)
                      || exe.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);
            string args = $"{argsPrefix}app-server --listen stdio://".Trim();

            var psi = new ProcessStartInfo
            {
                FileName = isCmd ? "cmd.exe" : exe,
                Arguments = isCmd ? $"/c \"\"{exe}\" {args}\"" : args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                WorkingDirectory = tmpHome,
            };
            psi.Environment["CODEX_HOME"] = tmpHome;

            using var proc = Process.Start(psi);
            if (proc is null)
                return null;

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(12));

            await proc.StandardInput.WriteLineAsync(
                "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"quotabar\",\"version\":\"1.0.0\"}}}")
                .ConfigureAwait(false);
            await proc.StandardInput.WriteLineAsync(
                "{\"jsonrpc\":\"2.0\",\"method\":\"initialized\",\"params\":{}}")
                .ConfigureAwait(false);
            await proc.StandardInput.WriteLineAsync(
                "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"account/rateLimits/read\",\"params\":{}}")
                .ConfigureAwait(false);
            await proc.StandardInput.FlushAsync().ConfigureAwait(false);

            string? limitLine = null;
            while (!timeoutCts.IsCancellationRequested)
            {
                string? line = await proc.StandardOutput.ReadLineAsync(timeoutCts.Token).ConfigureAwait(false);
                if (line is null)
                    break;
                if (line.Contains("\"id\":3", StringComparison.Ordinal))
                {
                    limitLine = line;
                    break;
                }
            }

            try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }

            // Persist any refreshed OAuth token back to the saved profile.
            try
            {
                if (File.Exists(tmpAuth) && new FileInfo(tmpAuth).Length > 100)
                {
                    var oldBytes = File.ReadAllBytes(authFile);
                    var newBytes = File.ReadAllBytes(tmpAuth);
                    if (!oldBytes.AsSpan().SequenceEqual(newBytes))
                        AtomicCopy(tmpAuth, authFile);
                }
            }
            catch { }

            if (string.IsNullOrWhiteSpace(limitLine))
                return null;

            using var doc = JsonDocument.Parse(limitLine);
            if (!doc.RootElement.TryGetProperty("result", out var res)
                || !res.TryGetProperty("rateLimits", out var rl)
                || rl.ValueKind != JsonValueKind.Object)
                return null;

            string plan = rl.TryGetProperty("planType", out var pt) && pt.ValueKind == JsonValueKind.String
                ? (pt.GetString() ?? string.Empty).ToUpperInvariant()
                : string.Empty;

            double fiveUsed = 0;
            long fiveReset = 0;
            if (rl.TryGetProperty("primary", out var prim) && prim.ValueKind == JsonValueKind.Object)
            {
                if (prim.TryGetProperty("usedPercent", out var pu) && pu.TryGetDouble(out var d))
                    fiveUsed = d;
                if (prim.TryGetProperty("resetsAt", out var pr) && pr.TryGetInt64(out var t))
                    fiveReset = t;
            }

            double? weekRem = null;
            long weekReset = 0;
            if (rl.TryGetProperty("secondary", out var sec) && sec.ValueKind == JsonValueKind.Object)
            {
                if (sec.TryGetProperty("usedPercent", out var su) && su.TryGetDouble(out var d))
                    weekRem = Math.Clamp(100.0 - d, 0, 100);
                if (sec.TryGetProperty("resetsAt", out var sr) && sr.TryGetInt64(out var t))
                    weekReset = t;
            }

            return (Math.Clamp(100.0 - fiveUsed, 0, 100), fiveReset, weekRem, weekReset, plan);
        }
        catch
        {
            return null;
        }
        finally
        {
            try { Directory.Delete(tmpHome, recursive: true); } catch { }
        }
    }

    private static double? TryGetDouble(JsonObject obj, string key)
    {
        try
        {
            return obj[key] is JsonValue v && v.TryGetValue<double>(out var d) ? d : null;
        }
        catch { return null; }
    }

    private static DateTimeOffset? TryGetUnixTime(JsonObject obj, string key)
    {
        try
        {
            return obj[key] is JsonValue v && v.TryGetValue<long>(out var sec) && sec > 0
                ? DateTimeOffset.FromUnixTimeSeconds(sec)
                : null;
        }
        catch { return null; }
    }

    private static void AtomicCopy(string src, string dst)
    {
        string tmp = $"{dst}.tmp_{Environment.ProcessId}";
        File.Copy(src, tmp, overwrite: true);
        File.Move(tmp, dst, overwrite: true);
    }
}
