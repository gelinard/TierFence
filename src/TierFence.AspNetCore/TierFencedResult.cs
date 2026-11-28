using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using TierFence.AspNetCore.Internal;

namespace TierFence.AspNetCore;

/// <summary>
/// Writes <see cref="Value"/> for the caller's tier. Before writing it checks the delay: a single
/// item that is not released yet gives 404, and a response that contains one somewhere deeper gives
/// 500 and an error log, because the query is missing the delay filter. When the caller's tier lacks
/// features the value uses, they are listed in the <see cref="TierFenceHeaders.Withheld"/> header.
/// </summary>
/// <typeparam name="T">The value type.</typeparam>
public sealed class TierFencedResult<T> : IResult, IActionResult, IStatusCodeHttpResult, IValueHttpResult, IValueHttpResult<T>, IEndpointMetadataProvider
{
    internal TierFencedResult(T? value) => Value = value;

    /// <summary>The value to write.</summary>
    public T? Value { get; }

    object? IValueHttpResult.Value => Value;

    /// <summary>The status code on success: 200.</summary>
    public int StatusCode => StatusCodes.Status200OK;

    int? IStatusCodeHttpResult.StatusCode => StatusCode;

    /// <inheritdoc />
    public Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        return TierFenceRuntime.From(httpContext).WriteAsync(httpContext, Value, typeof(T), StatusCode);
    }

    Task IActionResult.ExecuteResultAsync(ActionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return ExecuteAsync(context.HttpContext);
    }

    static void IEndpointMetadataProvider.PopulateMetadata(MethodInfo method, EndpointBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Metadata.Add(new ProducesResponseTypeMetadata(StatusCodes.Status200OK, typeof(T), ["application/json"]));
    }
}
