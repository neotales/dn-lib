using System.Collections.Concurrent;
using System.Security.Cryptography;

using Neotales.Resilience.Http.TestApp;

// The scenario endpoint. One route, and the behaviour it shows is chosen by query
// string, because the point of this application is to be asked a question by a test
// rather than configured by a human:
//
//   count          how many times this scenario id has been called, echoed as a header
//                  and readable from /scenario/{id}/count. A retry test needs the
//                  attempt number, not only the final status.
//   status         the status to answer with.
//   statusSequence a comma separated list of statuses, indexed by the call number and
//                  repeating its last entry, so "fail once then succeed" is data.
//   delayMs        how long to hold the request, which is what a timeout is measured
//                  against.
//   barrier        hold the request until that many calls to the same id have arrived,
//                  which is what makes two overlapping requests deterministic instead
//                  of a sleep.
//   abort          drop the connection without a response, which is a transport failure
//                  rather than a status.
//
// The body is hashed and echoed for the same reason the count is: a replayed request
// has to have carried the same body, and a stub that returns a fixed value cannot show
// that. `Program` is partial and public so the test project's WebApplicationFactory can
// name it; the two helper types live in ScenarioSupport.cs, because a namespace
// declaration cannot follow top-level statements.

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
var requests = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);
var barriers = new ConcurrentDictionary<string, ScenarioBarrier>(StringComparer.Ordinal);

app.MapMethods(
    "/scenario/{id}",
    ["GET", "POST", "PUT", "DELETE"],
    async (
        HttpContext context,
        string id,
        int? status,
        string? statusSequence,
        int? delayMs,
        int? barrier,
        bool? abort) =>
{
    var count = requests.AddOrUpdate(id, 1, static (_, value) => value + 1);
    var body = await SHA256.HashDataAsync(context.Request.Body, context.RequestAborted);
    if (barrier is > 1)
        await barriers.GetOrAdd(id, _ => new ScenarioBarrier(barrier.Value)).WaitAsync(context.RequestAborted);
    if (delayMs is > 0)
        await Task.Delay(TimeSpan.FromMilliseconds(delayMs.Value), context.RequestAborted);

    context.Response.Headers["X-Resilience-Request-Count"] = count.ToString(System.Globalization.CultureInfo.InvariantCulture);
    context.Response.Headers["X-Resilience-Body-Sha256"] = Convert.ToHexString(body);
    if (abort == true)
    {
        context.Abort();
        return;
    }

    context.Response.StatusCode = ScenarioStatus.Get(statusSequence, count) ?? status ?? StatusCodes.Status200OK;
});

app.MapGet("/scenario/{id}/count", (string id) => Results.Ok(new { count = requests.GetValueOrDefault(id) }));

app.Run();

public partial class Program;
