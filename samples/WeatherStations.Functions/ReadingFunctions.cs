using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Azure.Cosmos;
using Microsoft.Azure.Functions.Worker;
using TierFence.AspNetCore;

namespace WeatherStations;

/// <summary>
/// HTTP endpoints for readings. Reads are open to everyone and the caller's tier decides what they
/// see. Writes need a function key in Azure (station devices hold it); keys aren't checked locally.
/// </summary>
public sealed class ReadingFunctions(ReadingStore store)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    [Function(nameof(ListReadings))]
    public async Task<IResult> ListReadings(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "stations/{stationId}/readings")] HttpRequest request,
        string stationId,
        CancellationToken cancellationToken)
    {
        if (!TryGetPageSize(request, out var pageSize))
            return Results.Problem(statusCode: 400, detail: $"limit must be a whole number from 1 to {MaxPageSize}.");

        var tier = (await request.HttpContext.GetTierAsync()).Tier;
        try
        {
            var page = await store.ListAsync(stationId, tier, request.Query["cursor"], pageSize, cancellationToken);
            return TierFenceResults.Ok(page);
        }
        catch (ArgumentException ex) when (ex.ParamName == "cursor")
        {
            return Results.Problem(statusCode: 400, detail: "cursor is not valid. Pass the nextCursor of the previous page unchanged.");
        }
    }

    // No ETag on reads: it changes whenever any field changes, including fields the caller can't see.
    [Function(nameof(GetReading))]
    public async Task<IResult> GetReading(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "stations/{stationId}/readings/{id}")] HttpRequest request,
        string stationId,
        string id,
        CancellationToken cancellationToken) =>
        await store.FindAsync(stationId, id, cancellationToken) is { } reading
            ? TierFenceResults.Ok(reading)
            : Results.NotFound();

    [Function(nameof(CreateReading))]
    public async Task<IResult> CreateReading(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "stations/{stationId}/readings")] HttpRequest request,
        string stationId,
        CancellationToken cancellationToken)
    {
        var (input, problem) = await ReadInputAsync(request, requireId: true, cancellationToken);
        if (problem is not null)
            return problem;

        try
        {
            var etag = await store.CreateAsync(input!.ToReading(stationId, input.Id!), cancellationToken);
            request.HttpContext.Response.Headers.ETag = etag;
            return Results.Created($"/api/stations/{stationId}/readings/{input.Id}", (object?)null);
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.Conflict)
        {
            return Results.Problem(statusCode: 409, detail: "A reading with this id already exists. Change it with PUT.");
        }
    }

    [Function(nameof(ReplaceReading))]
    public async Task<IResult> ReplaceReading(
        [HttpTrigger(AuthorizationLevel.Function, "put", Route = "stations/{stationId}/readings/{id}")] HttpRequest request,
        string stationId,
        string id,
        CancellationToken cancellationToken)
    {
        var ifMatch = request.Headers.IfMatch.ToString();
        if (string.IsNullOrEmpty(ifMatch))
            return Results.Problem(statusCode: 428, detail: "Send the ETag from when you created or last changed the reading, in an If-Match header.");

        var (input, problem) = await ReadInputAsync(request, requireId: false, cancellationToken);
        if (problem is not null)
            return problem;
        if (input!.Id is not null && input.Id != id)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["id"] = ["Doesn't match the id in the URL."] });

        try
        {
            var etag = await store.ReplaceAsync(input.ToReading(stationId, id), ifMatch, cancellationToken);
            request.HttpContext.Response.Headers.ETag = etag;
            return Results.NoContent();
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.PreconditionFailed)
        {
            return Results.Problem(statusCode: 412, detail: "The reading has changed since that ETag was issued.");
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return Results.NotFound();
        }
    }

    private static bool TryGetPageSize(HttpRequest request, out int pageSize)
    {
        var limit = request.Query["limit"].ToString();
        if (limit.Length == 0)
        {
            pageSize = DefaultPageSize;
            return true;
        }

        return int.TryParse(limit, out pageSize) && pageSize is >= 1 and <= MaxPageSize;
    }

    private static async Task<(ReadingInput? Input, IResult? Problem)> ReadInputAsync(HttpRequest request, bool requireId, CancellationToken cancellationToken)
    {
        if (!request.HasJsonContentType())
            return (null, Results.Problem(statusCode: 415, detail: "Send the reading as application/json."));

        ReadingInput? input;
        try
        {
            input = await request.ReadFromJsonAsync<ReadingInput>(cancellationToken);
        }
        catch (JsonException)
        {
            return (null, Results.Problem(statusCode: 400, detail: "The body isn't a valid reading."));
        }

        if (input is null)
            return (null, Results.Problem(statusCode: 400, detail: "The body isn't a valid reading."));

        var errors = input.Validate(requireId);
        return errors.Count > 0 ? (null, Results.ValidationProblem(errors)) : (input, null);
    }
}
