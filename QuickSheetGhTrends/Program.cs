using System.Text.Json;

namespace QuickSheetGhTrends;

public class Program
{
    private static readonly HttpClient _http = new();
    private static readonly Dictionary<string, (DateTime fetched, List<TrendingRepo> repos)> _cache = new();
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(30);

    public static async Task Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        _http.DefaultRequestHeaders.Add("User-Agent", "QuickSheet-GhTrends/1.0");

        string? line;
        while ((line = Console.ReadLine()) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;

            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;

                string? msgType = root.TryGetProperty("type", out var typeProp) ? typeProp.GetString() : null;
                switch (msgType)
                {
                    case "init":
                        HandleInit();
                        break;
                    case "activate":
                        await HandleActivate(root);
                        break;
                    case "deactivate":
                        break;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Error: {ex.Message}");
            }
        }
    }

    private static void HandleInit()
    {
        var register = new { type = "register", prefix = "ghtrend", name = "GitHub Trending", version = "1.0.0" };
        Console.WriteLine(JsonSerializer.Serialize(register));
        Console.Out.Flush();
    }

    private static async Task HandleActivate(System.Text.Json.JsonElement root)
    {
        var id = root.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? "" : "";

        string language = "";
        if (root.TryGetProperty("params", out var paramsProp) && paramsProp.ValueKind == JsonValueKind.Array)
        {
            var param = paramsProp.EnumerateArray()
                .Select(p => p.GetString()?.Trim() ?? "")
                .FirstOrDefault(p => p.Length > 0) ?? "";
            language = param.ToLowerInvariant();
            if (language == "all") language = "";
        }

        var repos = await FetchTrending(language);
        var response = BuildResponse(id, repos);
        Console.WriteLine(response);
        Console.Out.Flush();
    }

    private static async Task<List<TrendingRepo>> FetchTrending(string language)
    {
        var cacheKey = language == "" ? "__all__" : language;

        if (_cache.TryGetValue(cacheKey, out var cached) && DateTime.UtcNow - cached.fetched < CacheDuration)
        {
            return cached.repos;
        }

        var url = string.IsNullOrEmpty(language)
            ? "https://github.com/trending?since=daily"
            : $"https://github.com/trending/{language}?since=daily";

        var html = await _http.GetStringAsync(url);
        var repos = ParseTrendingHtml(html);

        _cache[cacheKey] = (DateTime.UtcNow, repos);
        return repos;
    }

    private static List<TrendingRepo> ParseTrendingHtml(string html)
    {
        var repos = new List<TrendingRepo>();
        var searchFrom = 0;

        while (repos.Count < 10)
        {
            var articleStart = html.IndexOf("<article", searchFrom, StringComparison.OrdinalIgnoreCase);
            if (articleStart < 0) break;

            var articleEnd = html.IndexOf("</article>", articleStart, StringComparison.OrdinalIgnoreCase);
            if (articleEnd < 0) break;

            var article = html.Substring(articleStart, articleEnd - articleStart);
            searchFrom = articleEnd + 10;

            var repo = ParseArticle(article);
            if (repo != null) repos.Add(repo);
        }

        return repos;
    }

    private static TrendingRepo? ParseArticle(string article)
    {
        // Extract repo name from <h2> with <a href="/owner/repo">
        var repoName = ExtractRepoName(article);
        if (string.IsNullOrEmpty(repoName)) return null;

        var description = ExtractDescription(article);
        var stars = ExtractStat(article, "/stargazers");
        var forks = ExtractStat(article, "/forks");
        var language = ExtractLanguage(article);

        return new TrendingRepo(repoName, stars, forks, language, description);
    }

    private static string ExtractRepoName(string article)
    {
        // Look for <h2 ...><a href="/owner/repo">
        var h2Start = article.IndexOf("<h2", StringComparison.OrdinalIgnoreCase);
        if (h2Start < 0) return "";

        var h2End = article.IndexOf("</h2>", h2Start, StringComparison.OrdinalIgnoreCase);
        if (h2End < 0) return "";

        var h2Content = article.Substring(h2Start, h2End - h2Start);

        var hrefIdx = h2Content.IndexOf("href=\"/", StringComparison.OrdinalIgnoreCase);
        if (hrefIdx < 0) return "";

        var pathStart = hrefIdx + 6; // after href="
        var pathEnd = h2Content.IndexOf('"', pathStart);
        if (pathEnd < 0) return "";

        var path = h2Content.Substring(pathStart, pathEnd - pathStart).Trim('/');
        return path;
    }

    private static string ExtractDescription(string article)
    {
        // <p class="col-9 ...">description</p>
        var pStart = article.IndexOf("<p", StringComparison.OrdinalIgnoreCase);
        if (pStart < 0) return "";

        var tagEnd = article.IndexOf('>', pStart);
        if (tagEnd < 0) return "";

        var pEnd = article.IndexOf("</p>", tagEnd, StringComparison.OrdinalIgnoreCase);
        if (pEnd < 0) return "";

        var desc = article.Substring(tagEnd + 1, pEnd - tagEnd - 1).Trim();
        return desc;
    }

    private static string ExtractStat(string article, string linkSuffix)
    {
        var idx = article.IndexOf(linkSuffix, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return "0";

        // Find the <a ...> tag that contains this link, look backwards for >
        var aStart = article.LastIndexOf("<a", idx, StringComparison.OrdinalIgnoreCase);
        if (aStart < 0) return "0";

        var aEnd = article.IndexOf("</a>", idx, StringComparison.OrdinalIgnoreCase);
        if (aEnd < 0) return "0";

        var aContent = article.Substring(aStart, aEnd - aStart);

        // Extract numeric text - find digits and commas
        var number = ExtractNumber(aContent);
        return number;
    }

    private static string ExtractNumber(string text)
    {
        var result = new System.Text.StringBuilder();
        foreach (var ch in text)
        {
            if (char.IsDigit(ch) || ch == ',')
                result.Append(ch);
        }
        return result.Length > 0 ? result.ToString() : "0";
    }

    private static string ExtractLanguage(string article)
    {
        var marker = "itemprop=\"programmingLanguage\"";
        var idx = article.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return "";

        var tagEnd = article.IndexOf('>', idx);
        if (tagEnd < 0) return "";

        var spanEnd = article.IndexOf('<', tagEnd + 1);
        if (spanEnd < 0) return "";

        return article.Substring(tagEnd + 1, spanEnd - tagEnd - 1).Trim();
    }

    private static string BuildResponse(string id, List<TrendingRepo> repos)
    {
        var cells = new List<object>();

        // Header row
        cells.Add(new { r = 0, c = 0, v = "Repo" });
        cells.Add(new { r = 0, c = 1, v = "⭐ Stars" });
        cells.Add(new { r = 0, c = 2, v = "🍴 Forks" });
        cells.Add(new { r = 0, c = 3, v = "Language" });
        cells.Add(new { r = 0, c = 4, v = "Description" });

        for (int i = 0; i < repos.Count; i++)
        {
            var repo = repos[i];
            var row = i + 1;
            cells.Add(new { r = row, c = 0, v = repo.Name });
            cells.Add(new { r = row, c = 1, v = repo.Stars });
            cells.Add(new { r = row, c = 2, v = repo.Forks });
            cells.Add(new { r = row, c = 3, v = repo.Language });
            cells.Add(new { r = row, c = 4, v = repo.Description });
        }

        var response = new { type = "write", id = id, cells = cells };
        return JsonSerializer.Serialize(response);
    }
}

record TrendingRepo(string Name, string Stars, string Forks, string Language, string Description);
