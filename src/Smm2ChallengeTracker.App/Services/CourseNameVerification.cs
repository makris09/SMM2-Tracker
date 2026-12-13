using System.Net;
using System.Net.Http;
using System.Text.Json;
using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

internal static class CourseNameVerification
{
    private sealed class Replies : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];
        public Queue<string> Bodies { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.Method != HttpMethod.Get || request.Content != null)
                throw new InvalidOperationException("Unexpected request body");
            Paths.Add(request.RequestUri!.PathAndQuery);
            var body = Bodies.Dequeue();
            if (body == "timeout") throw new TaskCanceledException();
            var status = body == "offline" ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }

    internal static async Task RunAsync(Action<string, bool> check)
    {
        const string code = "CW1-1L0-JNG";
        const string course = """{"course_id":"CW11L0JNG","name":"제목！","uploader":{"code":"XW66DLHSG","name":"Old"}}""";
        const string profile = """{"code":"XW66DLHSG","name":"New*～*"}""";
        var replies = new Replies();
        using var client = new HttpClient(replies) { BaseAddress = new Uri("https://example.invalid/mm2/") };
        var options = JsonSerializer.Deserialize<CourseConnectionSettings>("""{"UseWizul":false}""")!;
        options.TesseractPath = "mock";
        var frame = new GameFrame(1, 1, new byte[4]);
        var reads = 0;
        var reader = new CourseNameReader((_, _, token) =>
        {
            token.ThrowIfCancellationRequested();
            reads++;
            return Task.FromResult(("OCR", "Local"));
        }, client);

        var local = ("OCR", "Local");
        Task<(string, string)> Read(string key = code) =>
            reader.ReadAsync(key, frame, options, CancellationToken.None);

        check("wizulExplicitOptOutSkipsNetwork", !options.UseWizul && await Read() == local && replies.Paths.Count == 0);
        options.UseWizul = true;
        check("wizulSkipsBadCode", await Read("AF6-L2R-VFF") == local && replies.Paths.Count == 0);
        var failures = new (string Reason, string Body)[]
        {
            ("Offline", "offline"),
            ("Timeout", "timeout"),
            ("InvalidJson", "<html>"),
            ("Empty", "{}"),
            ("WrongCourse", course.Replace("CW11L0JNG", "4F6L2RVFF")),
            ("BlankTitle", course.Replace("제목！", " "))
        };
        foreach (var (reason, body) in failures)
        {
            replies.Bodies.Enqueue(body);
            check("wizulFallback" + reason, await Read() == local && replies.Bodies.Count == 0);
        }

        var localReads = reads;
        replies.Bodies.Enqueue(course);
        replies.Bodies.Enqueue("offline");
        check("wizulProfileOfflineUsesUpload", await Read() == ("제목！", "Old"));
        replies.Bodies.Enqueue(course);
        replies.Bodies.Enqueue("""{"code":"OTHER","name":"Wrong"}""");
        check("wizulIgnoresWrongProfile", await Read() == ("제목！", "Old"));
        replies.Bodies.Enqueue(course);
        replies.Bodies.Enqueue(profile);
        options.TesseractPath = "";
        check("wizulProfileWithoutOcr", await Read() == ("제목！", "New*～*") && reads == localReads);
        check("wizulSendsOnlyIds", replies.Paths.TakeLast(2).SequenceEqual(
            new[] { "/mm2/level_info/CW11L0JNG", "/mm2/user_info/XW66DLHSG" }));
        var requests = replies.Paths.Count;
        check("wizulCache", await Read("CW11L0JNG") == ("제목！", "New*～*") && replies.Paths.Count == requests);
        options.UseWizul = false;
        options.TesseractPath = "mock";
        check("wizulDisabledSkipsCache", await Read() == local && replies.Paths.Count == requests);
        using var stop = new CancellationTokenSource();
        options.UseWizul = true;
        stop.Cancel();
        try
        {
            await reader.ReadAsync(code, frame, options, stop.Token);
            check("wizulStopCancelsLabels", false);
        }
        catch (OperationCanceledException) { check("wizulStopCancelsLabels", reads == localReads + 1); }
    }
}
