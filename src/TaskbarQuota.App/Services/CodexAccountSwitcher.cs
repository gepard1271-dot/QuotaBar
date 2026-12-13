using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TaskbarQuota.Services;

public sealed record CodexAccountProfile(string Id, string Email, string Plan, bool IsActive);

/// <summary>
/// Reads and atomically swaps saved ChatGPT/Codex account profiles stored locally under
/// %LOCALAPPDATA%\CodexTaskbar\profiles\ (shared with tools/SwitchCodex.bat).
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
                if (File.Exists(Path.Combine(ProfilesDir, id, "auth.json")))
                    result.Add(new CodexAccountProfile(id, email, plan, string.Equals(id, activeId, StringComparison.OrdinalIgnoreCase)));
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
        if (local.Length > 15)
            local = local[..14];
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

            JsonObject root = File.Exists(MetaPath)
                ? (JsonNode.Parse(File.ReadAllText(MetaPath))?.AsObject() ?? new JsonObject())
                : new JsonObject();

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
            File.WriteAllText(MetaPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            message = "Аккаунт переключён";
            return true;
        }
        catch (Exception ex)
        {
            message = ex.Message;
            return false;
        }
    }

    private static void AtomicCopy(string src, string dst)
    {
        string tmp = $"{dst}.tmp_{Environment.ProcessId}";
        File.Copy(src, tmp, overwrite: true);
        File.Move(tmp, dst, overwrite: true);
    }
}
