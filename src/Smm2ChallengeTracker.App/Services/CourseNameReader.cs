using System.Diagnostics.CodeAnalysis;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

// One reader per capture session, used by the single text worker.
internal sealed class CourseNameReader
{
    internal delegate Task<(string Title, string Creator)> Ocr(
        GameFrame frame, CourseConnectionSettings settings, CancellationToken token);

    private static readonly HttpClient Wizul = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    })
    {
        BaseAddress = new Uri("https://cdn.wizulus.com/mm2/"),
        MaxResponseContentBufferSize = 256 * 1024
    };

    private readonly HttpClient _client;
    private readonly Ocr _ocr;
    private readonly Dictionary<string, (string Title, string Creator)> _cache = new();

    internal CourseNameReader(Ocr? ocr = null, HttpClient? client = null)
    {
        _client = client ?? Wizul;
        _ocr = ocr ?? CourseVision.ReadNamesAsync;
    }

    internal async Task<(string Title, string Creator)> ReadAsync(string code, GameFrame frame,
        CourseConnectionSettings settings, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (settings.UseWizul && HudDeathDetector.ValidCode(code))
        {
            var id = code.Replace("-", "");
            if (_cache.TryGetValue(id, out var names)) return names;
            var result = await LookupAsync(id, token);
            if (result.HasValue) return result.Value;
        }

        if (!CourseVision.HasTextReader(settings))
            throw new InvalidOperationException("맵 정보를 읽을 수 없습니다.");
        return await _ocr(frame, settings, token);
    }

    private async Task<(string Title, string Creator)?> LookupAsync(string id, CancellationToken token)
    {
        // Both requests share a deadline. OCR keeps the original capture token.
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
        budget.CancelAfter(TimeSpan.FromSeconds(3));
        var course = await GetAsync<Course>("level_info/" + id, budget.Token);
        token.ThrowIfCancellationRequested();
        if (course?.CourseId != id || !ValidName(course.Name)) return null;

        var uploader = course.Uploader;
        var makerId = CourseVision.ParseCode(uploader?.Code ?? "").Replace("-", "");
        if (makerId.Length == 9)
        {
            var maker = await GetAsync<Maker>("user_info/" + makerId, budget.Token);
            token.ThrowIfCancellationRequested();
            if (maker?.Code == makerId && ValidName(maker.Name))
            {
                // A profile can have a newer name than the uploaded course.
                if (_cache.Count >= 128) _cache.Clear();
                var names = (course.Name, maker.Name);
                _cache[id] = names;
                return names;
            }
        }

        // Keep the upload name when the profile is unavailable. Retry next time.
        return ValidName(uploader?.Name) ? (course.Name, uploader.Name) : null;
    }

    private async Task<T?> GetAsync<T>(string path, CancellationToken token) where T : class
    {
        try
        {
            var body = await _client.GetByteArrayAsync(path, token);
            return JsonSerializer.Deserialize<T>(body);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException)
        {
            return null;
        }
    }

    private static bool ValidName([NotNullWhen(true)] string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 128 && !value.Any(char.IsControl);

    private sealed record Course(
        [property: JsonPropertyName("course_id")] string? CourseId,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("uploader")] Maker? Uploader);

    private sealed record Maker(
        [property: JsonPropertyName("code")] string? Code,
        [property: JsonPropertyName("name")] string? Name);
}
