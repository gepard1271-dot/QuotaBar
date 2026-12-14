using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TaskbarQuota.Usage.Providers
{
    /// <summary>
    /// Official MiniMax Coding Plan (M Plan / Token Plan) quota provider.
    /// Reads MINIMAX_API_KEY from CredentialStore or environment variables.
    /// </summary>
    public sealed class MiniMaxProvider : IUsageProvider
    {
        private static readonly string[] CandidateUrls =
        {
            "https://api.minimax.io/v1/api/openplatform/coding_plan/remains",
            "https://api.minimax.io/backend/account/token_plan/remains_percent",
            "https://api.minimaxi.com/v1/api/openplatform/coding_plan/remains",
        };

        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

        public ProviderId Id => ProviderId.MiniMax;
        public string DisplayName => "MiniMax";
        public string SessionLabel => "Session";
        public string WeeklyLabel => "Weekly";
        public BillingKind Billing => BillingKind.Subscription;

        public static string? TryLoadApiKey()
            => CredentialStore.Instance.ApiKey(ProviderId.MiniMax, "MINIMAX_API_KEY", "MINIMAX_CODING_PLAN_API_KEY");

        public async Task<ProviderFetchResult> FetchUsageAsync(CancellationToken ct = default)
        {
            var apiKey = TryLoadApiKey();
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new ProviderException(
                    ProviderErrorKind.AuthRequired,
                    "Укажите MINIMAX_API_KEY (кнопка «+» → Китайские модели → MiniMax).");
            }

            ProviderException? lastError = null;
            foreach (var url in CandidateUrls)
            {
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, url);
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    request.Headers.Accept.ParseAdd("application/json");

                    using var response = await Http.SendAsync(request, ct).ConfigureAwait(false);
                    if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    {
                        lastError = new ProviderException(ProviderErrorKind.AuthRequired, "Неверный или просроченный MINIMAX_API_KEY.");
                        continue;
                    }
                    if ((int)response.StatusCode == 429)
                        throw new ProviderException(ProviderErrorKind.RateLimited, "MiniMax API: превышен лимит запросов (429).");
                    if (!response.IsSuccessStatusCode)
                    {
                        lastError = new ProviderException(ProviderErrorKind.Other, $"MiniMax API вернул {(int)response.StatusCode}");
                        continue;
                    }

                    using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                    using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
                    if (TryParseSnapshot(doc.RootElement, DateTimeOffset.UtcNow, out var snapshot))
                        return new ProviderFetchResult(snapshot, "MiniMax API");

                    lastError = new ProviderException(ProviderErrorKind.Parse, "MiniMax API не вернул данные M Plan / Coding Plan.");
                }
                catch (ProviderException ex) when (ex.Kind == ProviderErrorKind.RateLimited)
                {
                    throw;
                }
                catch (ProviderException ex)
                {
                    lastError = ex;
                }
            }

            throw lastError ?? new ProviderException(ProviderErrorKind.Other, "Не удалось получить квоту MiniMax.");
        }

        private static bool TryParseSnapshot(JsonElement root, DateTimeOffset now, out UsageSnapshot snapshot)
        {
            snapshot = null!;

            if (root.TryGetProperty("base_resp", out var baseResp)
                && baseResp.ValueKind == JsonValueKind.Object
                && baseResp.TryGetProperty("status_code", out var statusCode)
                && statusCode.TryGetInt32(out int code)
                && code != 0)
            {
                if (code is 1004 or 1016 or 2049)
                    throw new ProviderException(ProviderErrorKind.AuthRequired, "MiniMax: неверный ключ M Plan API.");
                return false;
            }

            JsonElement entry = root;
            if (root.TryGetProperty("model_remains", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                bool found = false;
                foreach (var item in arr.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object)
                    {
                        entry = item;
                        found = true;
                        break;
                    }
                }
                if (!found)
                    return false;
            }
            else if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
            {
                if (data.TryGetProperty("model_remains", out var dataArr) && dataArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in dataArr.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.Object)
                        {
                            entry = item;
                            break;
                        }
                    }
                }
                else
                {
                    entry = data;
                }
            }

            double? fiveUsed = ReadUsedPercent(entry, "current_interval_used_percent",
                "current_interval_total_count", "current_interval_usage_count");
            double? weekUsed = ReadUsedPercent(entry, "current_weekly_used_percent",
                "current_weekly_total_count", "current_weekly_usage_count");

            if (fiveUsed is null && weekUsed is null)
                return false;

            DateTimeOffset? fiveReset = ReadResetAt(entry, now, "end_time", "remains_time");
            DateTimeOffset? weekReset = ReadResetAt(entry, now, "weekly_end_time", "weekly_remains_time");

            var primary = new RateWindow(
                fiveUsed ?? 0,
                QuotaWindowLength.FiveHours,
                fiveReset,
                CodexProvider.FormatResetCountdown(fiveReset))
            {
                IsIncluded = fiveUsed.HasValue,
            };

            RateWindow? secondary = weekUsed is { } wu
                ? new RateWindow(wu, QuotaWindowLength.Weekly, weekReset, CodexProvider.FormatResetCountdown(weekReset))
                : null;

            snapshot = new UsageSnapshot(primary)
            {
                HasPrimaryWindow = fiveUsed.HasValue,
                Secondary = secondary,
                LoginMethod = "M Plan",
            };
            return true;
        }

        private static double? ReadUsedPercent(JsonElement obj, string percentKey, string totalKey, string remainingCountKey)
        {
            if (TryReadDouble(obj, percentKey, out double pct))
                return Math.Clamp(pct, 0, 100);

            if (TryReadDouble(obj, totalKey, out double total) && total > 0
                && TryReadDouble(obj, remainingCountKey, out double remCount))
            {
                // MiniMax's `current_interval_usage_count` reports remaining count in the interval.
                double used = Math.Clamp((total - remCount) / total * 100.0, 0, 100);
                return used;
            }

            return null;
        }

        private static DateTimeOffset? ReadResetAt(JsonElement obj, DateTimeOffset now, string endKey, string remainsKey)
        {
            if (TryReadDouble(obj, endKey, out double endVal) && endVal > 0)
            {
                long ms = endVal > 1_000_000_000_000 ? (long)endVal : (long)(endVal * 1000);
                var at = DateTimeOffset.FromUnixTimeMilliseconds(ms);
                if (at > now)
                    return at;
            }

            if (TryReadDouble(obj, remainsKey, out double rem) && rem > 0)
            {
                // MiniMax returns remains_time in milliseconds when > 86400*14, otherwise seconds.
                double seconds = rem > 2_000_000 ? rem / 1000.0 : rem;
                return now.AddSeconds(seconds);
            }

            return null;
        }

        private static bool TryReadDouble(JsonElement obj, string key, out double value)
        {
            value = 0;
            if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(key, out var prop))
                return false;
            if (prop.ValueKind == JsonValueKind.Number && prop.TryGetDouble(out value))
                return double.IsFinite(value);
            if (prop.ValueKind == JsonValueKind.String
                && double.TryParse(prop.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                return double.IsFinite(value);
            return false;
        }
    }
}
