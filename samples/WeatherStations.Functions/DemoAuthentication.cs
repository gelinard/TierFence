using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Middleware;

namespace WeatherStations;

/// <summary>
/// DEMO ONLY, NOT FOR PRODUCTION. Signs the caller in from an "Authorization: Demo &lt;user&gt;"
/// header without checking anything. Program.cs adds it only in Development. Everywhere else, use
/// real authentication, such as App Service authentication or validated JWT bearer tokens.
/// </summary>
public sealed class DemoAuthentication : IFunctionsWorkerMiddleware
{
    public Task Invoke(FunctionContext context, FunctionExecutionDelegate next)
    {
        if (context.GetHttpContext() is { } http)
            SignIn(http);

        return next(context);
    }

    public static void SignIn(HttpContext http)
    {
        var header = http.Request.Headers.Authorization.ToString();
        if (header.StartsWith("Demo ", StringComparison.Ordinal) && header[5..].Trim() is { Length: > 0 } user)
            http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", user)], authenticationType: "Demo"));
    }
}
