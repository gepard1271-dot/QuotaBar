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
    /// Official OpenRouter balance/quota provider.
    /// Tries `GET /api/v1/credits` (account-wide balance, Management key) first and falls back to
    /// `GET /api/v1/key` (key-level limit &amp; usage, works with any standard sk-or-v1-... key).
    /// </summary>
    public sealed class OpenRouterProvider : IUsageProvider
    {
        private const string CreditsUrl = "https://openrouter.ai/api/v1/credits";
        private const string KeyUrl = "https://openrouter.ai/api/v1/key";
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

        public ProviderId Id => ProviderId.OpenRouter;
        public string DisplayName => "OpenRouter";
        public string SessionLabel => "Balance";
        public string WeeklyLabel => "Balance";
        public BillingKind Billing => BillingKind.Api;

        public static string? TryLoadApiKey()
            => CredentialStore.Instance.ApiKey(ProviderId.OpenRouter, "OPENROUTER_API_KEY");

        public async Task<ProviderFetchResult> FetchUsageAsync(CancellationToken ct = default)
        {
            var apiKey = TryLoadApiKey();
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new ProviderException(
                    ProviderErrorKind.AuthRequired,
                    "Укажите OPENROUTER_API_KEY (кнопка «+» → Агрегаторы → OpenRouter).");
            }

            // 1. Try account-wide credits endpoint first.
            using (var req = BuildRequest(CreditsUrl, apiKey))
            using (var resp = await Http.SendAsync(req, ct).ConfigureAwait(false))
            {
                if (resp.StatusCode == HttpStatusCode.Unauthorized)
                    throw new ProviderException(ProviderErrorKind.AuthRequired, "Неверный или отозванный OPENROUTER_API_KEY.");
                if ((int)resp.StatusCode == 429)
                    throw new ProviderException(ProviderErrorKind.RateLimited, "OpenRouter API: превышен лимит запросов (429).");

                if (resp.IsSuccessStatusCode)
                {
                    using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                    using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
                    if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
                    {
                        double totalCredits = ReadDouble(data, "total_credits");
                        double totalUsage = ReadDouble(data, "total_usage");
                        double remaining = Math.Max(0, totalCredits - totalUsage);
                        string detail = $"Потрачено: ${totalUsage:0.00} из ${totalCredits:0.00}";

                        var snap = new UsageSnapshot(new RateWindow(0) { IsIncluded = true, ResetDescription = detail })
                        {
                            HasPrimaryWindow = false,
                            LoginMethod = "Credits",
                            Cost = new CostSnapshot(remaining, "USD", "Balance"),
                        };
                        return new ProviderFetchResult(snap, "OpenRouter API");
                    }
                }
            }

            // 2. Fallback to standard inference key info endpoint (`GET /api/v1/key`).
            using (var req = BuildRequest(KeyUrl, apiKey))
            using (var resp = await Http.SendAsync(req, ct).ConfigureAwait(false))
            {
                if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    throw new ProviderException(ProviderErrorKind.AuthRequired, "Неверный OPENROUTER_API_KEY.");
                if ((int)resp.StatusCode == 429)
                    throw new ProviderException(ProviderErrorKind.RateLimited, "OpenRouter API: превышен лимит запросов (429).");
                if (!resp.IsSuccessStatusCode)
                    throw new ProviderException(ProviderErrorKind.Other, $"OpenRouter API вернул {(int)resp.StatusCode}");

                using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
                if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
                    throw new ProviderException(ProviderErrorKind.Parse, "OpenRouter не вернул данные ключа.");

                double usage = ReadDouble(data, "usage");
                double? limitRemaining = TryReadNullableDouble(data, "limit_remaining");
                double? limit = TryReadNullableDouble(data, "limit");

                double displayAmount = limitRemaining ?? usage;
                string detail = limitRemaining is { } rem && limit is { } lim
                    ? $"Потрачено: ${usage:0.00} / лимит ${lim:0.00}"
                    : $"Потрачено по ключу: ${usage:0.00} (без лимита)";

                var snap = new UsageSnapshot(new RateWindow(0) { IsIncluded = true, ResetDescription = detail })
                {
                    HasPrimaryWindow = false,
                    LoginMethod = limitRemaining.HasValue ? "Key Limit" : "Key Spend",
                    Cost = new CostSnapshot(displayAmount, "USD", "Balance"),
                };
                return new ProviderFetchResult(snap, "OpenRouter API");
            }
        }

        private static HttpRequestMessage BuildRequest(string url, string apiKey)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            req.Headers.Accept.ParseAdd("application/json");
            return req;
        }

        private static double ReadDouble(JsonElement obj, string key)
            => TryReadNullableDouble(obj, key) ?? 0;

        private static double? TryReadNullableDouble(JsonElement obj, string key)
        {
            if (!obj.TryGetProperty(key, out var prop) || prop.ValueKind == JsonValueKind.Null)
                return null;
            if (prop.ValueKind == JsonValueKind.Number && prop.TryGetDouble(out var n) && double.IsFinite(n))
                return n;
            if (prop.ValueKind == JsonValueKind.String
                && double.TryParse(prop.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                && double.IsFinite(parsed))
                return parsed;
            return null;
        }
    }
}
