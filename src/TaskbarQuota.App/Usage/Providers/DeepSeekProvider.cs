using System;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TaskbarQuota.Usage.Providers
{
    /// <summary>
    /// Official DeepSeek API balance provider (`GET https://api.deepseek.com/user/balance`).
    /// Reads DEEPSEEK_API_KEY from CredentialStore or environment variables.
    /// </summary>
    public sealed class DeepSeekProvider : IUsageProvider
    {
        private const string BalanceUrl = "https://api.deepseek.com/user/balance";
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

        public ProviderId Id => ProviderId.DeepSeek;
        public string DisplayName => "DeepSeek";
        public string SessionLabel => "Balance";
        public string WeeklyLabel => "Balance";
        public BillingKind Billing => BillingKind.Api;

        public static string? TryLoadApiKey()
            => CredentialStore.Instance.ApiKey(ProviderId.DeepSeek, "DEEPSEEK_API_KEY");

        public async Task<ProviderFetchResult> FetchUsageAsync(CancellationToken ct = default)
        {
            var apiKey = TryLoadApiKey();
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new ProviderException(
                    ProviderErrorKind.AuthRequired,
                    "Укажите DEEPSEEK_API_KEY (кнопка «+» → Китайские модели → DeepSeek).");
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, BalanceUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            request.Headers.Accept.ParseAdd("application/json");

            using var response = await Http.SendAsync(request, ct).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new ProviderException(ProviderErrorKind.AuthRequired, "Неверный или просроченный DEEPSEEK_API_KEY.");
            if ((int)response.StatusCode == 429)
                throw new ProviderException(ProviderErrorKind.RateLimited, "DeepSeek API: превышен лимит запросов (429).");
            if (!response.IsSuccessStatusCode)
                throw new ProviderException(ProviderErrorKind.Other, $"DeepSeek API вернул {(int)response.StatusCode}");

            using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            var root = doc.RootElement;

            string currency = "USD";
            double total = 0;
            double granted = 0;
            double toppedUp = 0;

            if (root.TryGetProperty("balance_infos", out var infos) && infos.ValueKind == JsonValueKind.Array)
            {
                var list = infos.EnumerateArray().Where(el => el.ValueKind == JsonValueKind.Object).ToList();
                var chosen = list.FirstOrDefault(el =>
                    el.TryGetProperty("currency", out var c) &&
                    string.Equals(c.GetString(), "USD", StringComparison.OrdinalIgnoreCase));
                if (chosen.ValueKind != JsonValueKind.Object && list.Count > 0)
                    chosen = list[0];

                if (chosen.ValueKind == JsonValueKind.Object)
                {
                    if (chosen.TryGetProperty("currency", out var c) && c.ValueKind == JsonValueKind.String)
                        currency = (c.GetString() ?? "USD").Trim().ToUpperInvariant();
                    total = ReadNumber(chosen, "total_balance");
                    granted = ReadNumber(chosen, "granted_balance");
                    toppedUp = ReadNumber(chosen, "topped_up_balance");
                }
            }

            string symbol = currency switch
            {
                "USD" => "$",
                "CNY" => "¥",
                _ => $"{currency} ",
            };
            string breakdown = $"Пополнено: {symbol}{toppedUp:0.00} · Бонус: {symbol}{granted:0.00}";

            var snapshot = new UsageSnapshot(new RateWindow(0) { IsIncluded = true, ResetDescription = breakdown })
            {
                HasPrimaryWindow = false,
                LoginMethod = "API",
                Cost = new CostSnapshot(total, currency, "Balance"),
            };

            return new ProviderFetchResult(snapshot, "DeepSeek API");
        }

        private static double ReadNumber(JsonElement obj, string name)
        {
            if (!obj.TryGetProperty(name, out var prop))
                return 0;
            if (prop.ValueKind == JsonValueKind.Number && prop.TryGetDouble(out var n))
                return n;
            if (prop.ValueKind == JsonValueKind.String &&
                double.TryParse(prop.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
                return parsed;
            return 0;
        }
    }
}
