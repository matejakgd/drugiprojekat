using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using SistemskoProjekat.Utils;

namespace SistemskoProjekat.Services
{
    public class ApiService
    {
        private readonly HttpClient client;
        private readonly string searchBaseUrl;
        private readonly string objectBaseUrl;

        public ApiService()
        {
            client = new HttpClient();
            searchBaseUrl = "https://collectionapi.metmuseum.org/public/collection/v1/search";
            objectBaseUrl = "https://collectionapi.metmuseum.org/public/collection/v1/objects";
        }

        public async Task<string> FetchArtworksHtmlAsync(string query)
        {
            await Task.Delay(5000);
            Logger.Log($"Slanje zahteva ka Met Museum API za upit: '{query}'");
            string url = $"{searchBaseUrl}?q={Uri.EscapeDataString(query)}";

            try
            {
                var response = await client.GetAsync(url);
                response.EnsureSuccessStatusCode();
                var data = JObject.Parse(await response.Content.ReadAsStringAsync());
                int total = (int?)data["total"] ?? 0;
                if (total == 0)
                    return $"<h1>Nema rezultata</h1><p>Nema dela za upit '<b>{WebUtility.HtmlEncode(query)}</b>'</p>";

                var ids = data["objectIDs"] as JArray;
                if (ids == null || ids.Count == 0)
                    return $"<h1>Nema rezultata</h1><p>Nema ID-jeva za '<b>{WebUtility.HtmlEncode(query)}</b>'</p>";

                var sb = new StringBuilder();
                sb.AppendLine($"<h1>Rezultati pretrage za: '{WebUtility.HtmlEncode(query)}'</h1>");
                sb.AppendLine($"<p>Ukupno pronadjeno: {total}</p>");

                int shown = 0;
                var body = new StringBuilder();
                for (int i = 0; i < ids.Count && shown < 20; i++)
                {
                    int objectId = (int)ids[i];
                    var item = JObject.Parse(await client.GetStringAsync($"{objectBaseUrl}/{objectId}"));
                    string imageUrl = (string?)item["primaryImageSmall"] ?? (string?)item["primaryImage"] ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(imageUrl))
                        continue;

                    body.AppendLine("<div style='margin-bottom:20px; display:flex; gap:12px;'>");
                    body.AppendLine($"<img src='{WebUtility.HtmlEncode(imageUrl)}' style='max-width:220px; max-height:220px;'/>");
                    body.AppendLine("<div>");
                    body.AppendLine($"<h2 style='margin:0;'>[{objectId}] {WebUtility.HtmlEncode((string?)item["title"] ?? "Nepoznat naslov")}</h2>");
                    body.AppendLine($"<p style='margin:4px 0 0;'><strong>Autor:</strong> {WebUtility.HtmlEncode((string?)item["artistDisplayName"] ?? "Nepoznati autor")}</p>");
                    body.AppendLine($"<p style='margin:4px 0 0;'><strong>Godina:</strong> {WebUtility.HtmlEncode((string?)item["objectDate"] ?? "Datum nepoznat")}</p>");
                    body.AppendLine("</div>");
                    body.AppendLine("</div>");
                    shown++;
                }

                if (shown == 0)
                    return $"<h1>Nema rezultata</h1><p>Nijedno delo za '<b>{WebUtility.HtmlEncode(query)}</b>' nema sliku.</p>";

                if (shown < 20)
                    sb.AppendLine($"<p>Prikazano {shown} dela</p>");
                else
                    sb.AppendLine("<p>Prikazano prvih 20 dela</p>");

                sb.Append(body);
                return sb.ToString();
            }
            catch (Exception ex)
            {
                Logger.Log($"Greska prilikom pristupa API-u: {ex.Message}");
                return $"<h1>Greska servera</h1><p>{WebUtility.HtmlEncode(ex.Message)}</p>";
            }
        }
    }
}