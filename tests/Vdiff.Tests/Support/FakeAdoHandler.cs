using System.Net;
using System.Text;

namespace Vdiff.Tests.Support;

/// <summary>
/// The stand-in for the Azure DevOps endpoint (R-04): an <see cref="HttpMessageHandler"/> that records every request
/// it receives and answers from a scripted factory, which may also throw to model a timeout or a network error. No
/// test sends a request to a real host: a run that does not pass its own handler gets <see cref="NotDraft"/>, and the
/// placeholder collection address ends in a reserved name that never resolves. A recording is data, never an assertion
/// inside the handler, because the CLI catches every exception and reports exit 1.
/// </summary>
internal sealed class FakeAdoHandler : HttpMessageHandler
{
    /// <summary>One request as the handler saw it.</summary>
    internal sealed record RecordedRequest(HttpMethod Method, string? Uri, string? Authorization, string? Accept, bool HasBody);

    readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

    public FakeAdoHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

    /// <summary>Every request received, in order.</summary>
    public List<RecordedRequest> Requests { get; } = [];

    /// <summary>The body a not-draft pull request 7 has.</summary>
    public const string NotDraftBody = "{\"pullRequestId\": 7, \"isDraft\": false}";

    /// <summary>Answers every request with <paramref name="status"/> and <paramref name="body"/> as <paramref name="mediaType"/>.</summary>
    public static FakeAdoHandler Answering(HttpStatusCode status, string body, string mediaType = "application/json") =>
        new(_ => Response(status, body, mediaType));

    /// <summary>Answers 200 JSON with <see cref="NotDraftBody"/>.</summary>
    public static FakeAdoHandler NotDraft() => Answering(HttpStatusCode.OK, NotDraftBody);

    /// <summary>Answers 200 JSON with <paramref name="body"/>.</summary>
    public static FakeAdoHandler Json(string body) => Answering(HttpStatusCode.OK, body);

    /// <summary>Throws <paramref name="failure"/> from every request.</summary>
    public static FakeAdoHandler Throwing(Exception failure) => new(_ => throw failure);

    /// <summary>A response with a text body of the given media type.</summary>
    public static HttpResponseMessage Response(HttpStatusCode status, string body, string mediaType = "application/json") =>
        new(status) { Content = new StringContent(body, new UTF8Encoding(false), mediaType) };

    HttpResponseMessage Handle(HttpRequestMessage request)
    {
        Requests.Add(new RecordedRequest(
            request.Method,
            request.RequestUri?.AbsoluteUri,
            request.Headers.Authorization?.ToString(),
            request.Headers.Accept.ToString(),
            request.Content is not null));
        return _respond(request);
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(Handle(request));

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Handle(request);
}
