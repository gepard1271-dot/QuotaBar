using System;
using System.Collections.Generic;
using TaskbarQuota.Usage;
using TaskbarQuota.Usage.Providers;

namespace TaskbarQuota.Services;

public enum DemoPreset
{
    Off,
    Codex,
    Claude,
    Antigravity,
    CodexAndClaude,
    CodexAndAntigravity,
    AllThree,
    ChinesePack,
    AggregatorsPack,
}

/// <summary>
/// Non-destructive preview mode for taking clean GitHub README screenshots of Codex, Claude,
/// and Antigravity tiles on the real Windows taskbar without modifying saved user settings
/// or exposing real personal account emails.
/// </summary>
public static class DemoPreviewService
{
    private static readonly object Gate = new();
    private static DemoPreset _preset = DemoPreset.Off;

    public static event Action? Changed;

    public static DemoPreset CurrentPreset
    {
        get { lock (Gate) return _preset; }
    }

    public static bool IsActive => CurrentPreset != DemoPreset.Off;

    public static void SetPreset(DemoPreset preset)
    {
        lock (Gate)
        {
            if (_preset == preset)
                return;
            _preset = preset;
        }
        Changed?.Invoke();
    }

    public static string CurrentLabel => CurrentPreset switch
    {
        DemoPreset.Codex => "Демо: ChatGPT",
        DemoPreset.Claude => "Демо: Claude",
        DemoPreset.Antigravity => "Демо: Antigravity",
        DemoPreset.CodexAndClaude => "Демо: ChatGPT + Claude",
        DemoPreset.CodexAndAntigravity => "Демо: ChatGPT + Antigravity",
        DemoPreset.AllThree => "Демо: Все три",
        DemoPreset.ChinesePack => "Демо: Китайские модели",
        DemoPreset.AggregatorsPack => "Демо: OpenRouter + MiniMax",
        _ => "Реальные данные",
    };

    public static IReadOnlyList<ProviderId> GetDemoProviders() => CurrentPreset switch
    {
        DemoPreset.Codex => new[] { ProviderId.Codex },
        DemoPreset.Claude => new[] { ProviderId.Claude },
        DemoPreset.Antigravity => new[] { ProviderId.Antigravity },
        DemoPreset.CodexAndClaude => new[] { ProviderId.Codex, ProviderId.Claude },
        DemoPreset.CodexAndAntigravity => new[] { ProviderId.Codex, ProviderId.Antigravity },
        DemoPreset.AllThree => new[] { ProviderId.Codex, ProviderId.Claude, ProviderId.Antigravity },
        DemoPreset.ChinesePack => new[] { ProviderId.Kimi, ProviderId.MiniMax, ProviderId.DeepSeek },
        DemoPreset.AggregatorsPack => new[] { ProviderId.OpenRouter, ProviderId.Zai, ProviderId.DeepSeek },
        _ => Array.Empty<ProviderId>(),
    };

    public static List<CodexAccountProfile> GetDemoCodexProfiles() => new()
    {
        new CodexAccountProfile("demo_1", "alex.dev@gmail.com", "PLUS", true, FiveHourRemaining: 78, WeeklyRemaining: 62),
        new CodexAccountProfile("demo_2", "studio.team@gmail.com", "PRO", false, FiveHourRemaining: 96, WeeklyRemaining: 88),
    };

    public static bool TryGetDemoResult(ProviderId provider, out UsageResult result)
    {
        var now = DateTimeOffset.UtcNow;
        switch (provider)
        {
            case ProviderId.Codex:
            {
                var snap = new UsageSnapshot(
                    new RateWindow(22, QuotaWindowLength.FiveHours, now.AddHours(3).AddMinutes(18), "3h 18m"))
                {
                    Secondary = new RateWindow(38, QuotaWindowLength.Weekly, now.AddDays(4).AddHours(11), "4d 11h"),
                    LoginMethod = "Plus",
                    Email = "alex.dev@gmail.com",
                };
                result = UsageResult.Success(
                    ProviderId.Codex,
                    new CodexProvider(),
                    new ProviderFetchResult(snap, "Demo"))
                    .AsLiveObservation(1, now);
                return true;
            }

            case ProviderId.Claude:
            {
                var snap = new UsageSnapshot(
                    new RateWindow(16, QuotaWindowLength.FiveHours, now.AddHours(2).AddMinutes(42), "2h 42m"))
                {
                    Secondary = new RateWindow(57, QuotaWindowLength.Weekly, now.AddDays(5).AddHours(6), "5d 6h"),
                    LoginMethod = "Max",
                    Email = "alex.dev@gmail.com",
                };
                result = UsageResult.Success(
                    ProviderId.Claude,
                    new ClaudeProvider(),
                    new ProviderFetchResult(snap, "Demo"))
                    .AsLiveObservation(1, now);
                return true;
            }

            case ProviderId.Antigravity:
            {
                var snap = new UsageSnapshot(
                    new RateWindow(33, QuotaWindowLength.Weekly, now.AddDays(6).AddHours(2), "6d 2h"))
                {
                    HasPrimaryWindow = true,
                    ModelSpecific = new RateWindow(9, QuotaWindowLength.FiveHours, now.AddHours(4).AddMinutes(12), "4h 12m"),
                    LoginMethod = "Pro",
                    Email = "alex.dev@gmail.com",
                };
                result = UsageResult.Success(
                    ProviderId.Antigravity,
                    new AntigravityProvider(),
                    new ProviderFetchResult(snap, "Demo"))
                    .AsLiveObservation(1, now);
                return true;
            }

            case ProviderId.Kimi:
            {
                var snap = new UsageSnapshot(
                    new RateWindow(11, QuotaWindowLength.FiveHours, now.AddHours(3).AddMinutes(40), "3h 40m"))
                {
                    Secondary = new RateWindow(24, QuotaWindowLength.Weekly, now.AddDays(5).AddHours(14), "5d 14h"),
                    LoginMethod = "Code",
                };
                result = UsageResult.Success(
                    ProviderId.Kimi,
                    new KimiProvider(),
                    new ProviderFetchResult(snap, "Demo"))
                    .AsLiveObservation(1, now);
                return true;
            }

            case ProviderId.Zai:
            {
                var snap = new UsageSnapshot(
                    new RateWindow(28, QuotaWindowLength.FiveHours, now.AddHours(2).AddMinutes(15), "2h 15m"))
                {
                    Secondary = new RateWindow(46, QuotaWindowLength.Weekly, now.AddDays(4).AddHours(8), "4d 8h"),
                    LoginMethod = "GLM Pro",
                };
                result = UsageResult.Success(
                    ProviderId.Zai,
                    new ZaiProvider(),
                    new ProviderFetchResult(snap, "Demo"))
                    .AsLiveObservation(1, now);
                return true;
            }

            case ProviderId.DeepSeek:
            {
                var snap = new UsageSnapshot(
                    new RateWindow(0) { IsIncluded = true, ResetDescription = "Пополнено: $12.00 · Бонус: $2.80" })
                {
                    HasPrimaryWindow = false,
                    LoginMethod = "API",
                    Cost = new CostSnapshot(14.80, "USD", "Balance"),
                };
                result = UsageResult.Success(
                    ProviderId.DeepSeek,
                    new DeepSeekProvider(),
                    new ProviderFetchResult(snap, "Demo"))
                    .AsLiveObservation(1, now);
                return true;
            }

            case ProviderId.MiniMax:
            {
                var snap = new UsageSnapshot(
                    new RateWindow(18, QuotaWindowLength.FiveHours, now.AddHours(3).AddMinutes(20), "3h 20m"))
                {
                    Secondary = new RateWindow(31, QuotaWindowLength.Weekly, now.AddDays(4).AddHours(18), "4d 18h"),
                    LoginMethod = "M Plan",
                };
                result = UsageResult.Success(
                    ProviderId.MiniMax,
                    new MiniMaxProvider(),
                    new ProviderFetchResult(snap, "Demo"))
                    .AsLiveObservation(1, now);
                return true;
            }

            case ProviderId.OpenRouter:
            {
                var snap = new UsageSnapshot(
                    new RateWindow(0) { IsIncluded = true, ResetDescription = "Потрачено: $15.50 из $40.00" })
                {
                    HasPrimaryWindow = false,
                    LoginMethod = "Credits",
                    Cost = new CostSnapshot(24.50, "USD", "Balance"),
                };
                result = UsageResult.Success(
                    ProviderId.OpenRouter,
                    new OpenRouterProvider(),
                    new ProviderFetchResult(snap, "Demo"))
                    .AsLiveObservation(1, now);
                return true;
            }

            default:
                result = null!;
                return false;
        }
    }
}
