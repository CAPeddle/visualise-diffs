using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Vdiff.Core.Ado;

/// <summary>What the pull-request lookup says about the pull request: whether it is a draft and whether the response names a fork source.</summary>
/// <param name="IsDraft"><c>isDraft</c> of the response; an absent key is <c>false</c> (owner decision 2026-11-26, D-22).</param>
/// <param name="HasForkSource"><c>forkSource</c> is present and not null: a second fork signal beside <c>System.PullRequest.IsFork</c>.</param>
public sealed record PullRequestState(bool IsDraft, bool HasForkSource);

/// <summary>
/// The tool's one contact with Azure DevOps (D-14): a single read-only GET of the pull request with the job token,
/// which only says whether the pull request is a draft. It never posts, updates or deletes anything. The request
/// goes to the https collection address that <see cref="PrContext"/> validated, follows no redirect, times out after
/// <see cref="TimeoutSeconds"/> seconds, reads at most <see cref="MaxBodyBytes"/> bytes and is never retried
/// (T-03-25, T-03-28). The lookup fails closed (D-15, T-03-27): only a 200 response with a JSON content type, a
/// matching <c>pullRequestId</c> and a boolean or absent <c>isDraft</c> yields a state; every other outcome throws
/// a <see cref="VdiffException"/> whose fixed message carries at most the numeric status, never the address, the
/// token, the body or any exception text (T-03-26).
/// </summary>
public sealed class AdoPullRequestClient
{
    /// <summary>The time the whole lookup may take, in seconds.</summary>
    public const int TimeoutSeconds = 30;

    /// <summary>The most response-body bytes read.</summary>
    public const int MaxBodyBytes = 2 * 1024 * 1024;

    /// <summary>The REST API version asked for.</summary>
    public const string ApiVersion = "7.1";

    /// <summary>The failure when the job token is not available to the step.</summary>
    public const string MissingTokenMessage =
        "SYSTEM_ACCESSTOKEN is not set: map System.AccessToken into the step's environment so vdiff can read the pull request's draft state; vdiff fails closed and posts nothing";

    /// <summary>The failure for every way the lookup can go wrong: the numeric status when there was a response, nothing else.</summary>
    public static string LookupFailedMessage(int? status) =>
        "the pull request's draft state could not be read"
        + (status is { } code ? string.Create(CultureInfo.InvariantCulture, $" (HTTP {code})") : "")
        + "; vdiff fails closed and posts nothing";

    /// <summary>The production network handler: no redirect is followed and no cookie is kept.</summary>
    public static HttpMessageHandler CreateDefaultHandler() =>
        new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false };

    readonly HttpMessageHandler _handler;

    /// <summary>The handler is borrowed, not owned: the caller disposes it.</summary>
    public AdoPullRequestClient(HttpMessageHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _handler = handler;
    }

    /// <summary>
    /// Reads the pull request once. An empty <paramref name="token"/> is <see cref="MissingTokenMessage"/>; nothing
    /// is sent without a token.
    /// </summary>
    public PullRequestState GetPullRequest(PrContext context, string token)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (string.IsNullOrEmpty(token))
        {
            throw new VdiffException(MissingTokenMessage);
        }

        // Every part was validated by PrContext: the collection address (https, ends in a slash) and two GUIDs.
        var address = string.Create(
            CultureInfo.InvariantCulture,
            $"{context.CollectionUri}{context.ProjectId}/_apis/git/repositories/{context.RepositoryId}/pullrequests/{context.PullRequestId}?api-version={ApiVersion}");

        int? status = null;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
            using var client = new HttpClient(_handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(TimeoutSeconds) };
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(address));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            // The CLI is synchronous and has no synchronisation context, so waiting here cannot deadlock.
            using var response = client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                .GetAwaiter().GetResult();
            status = (int)response.StatusCode;
            if (response.StatusCode != HttpStatusCode.OK
                || !string.Equals(response.Content.Headers.ContentType?.MediaType, "application/json", StringComparison.OrdinalIgnoreCase))
            {
                throw new VdiffException(LookupFailedMessage(status));
            }

            return Parse(ReadBody(response, timeout.Token), context.PullRequestId, status);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException
            or IOException or InvalidOperationException or FormatException)
        {
            throw new VdiffException(LookupFailedMessage(status));
        }
    }

    static byte[] ReadBody(HttpResponseMessage response, CancellationToken cancellation)
    {
        using var stream = response.Content.ReadAsStream(cancellation);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        while (true)
        {
            var read = stream.ReadAsync(chunk, cancellation).AsTask().GetAwaiter().GetResult();
            if (read == 0)
            {
                return buffer.ToArray();
            }

            if (buffer.Length + read > MaxBodyBytes)
            {
                throw new VdiffException(LookupFailedMessage((int)response.StatusCode));
            }

            buffer.Write(chunk, 0, read);
        }
    }

    static PullRequestState Parse(byte[] body, int expectedId, int? status)
    {
        using var document = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 32 });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("pullRequestId", out var id)
            || id.ValueKind != JsonValueKind.Number
            || !id.TryGetInt32(out var actualId)
            || actualId != expectedId)
        {
            throw new VdiffException(LookupFailedMessage(status));
        }

        // D-22: an absent isDraft is not a draft; a present one must be a boolean, so a string, a number or null fails closed.
        var isDraft = false;
        if (root.TryGetProperty("isDraft", out var draft))
        {
            if (draft.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                throw new VdiffException(LookupFailedMessage(status));
            }

            isDraft = draft.GetBoolean();
        }

        var hasForkSource = root.TryGetProperty("forkSource", out var fork) && fork.ValueKind != JsonValueKind.Null;
        return new PullRequestState(isDraft, hasForkSource);
    }
}
