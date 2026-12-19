// How calls travel (§5.10). Today everything is in one process; the JSON
// transport proves every message survives serialisation (A5) and is the
// starting point for running scripts as a separate service.
using System.Text.Json;

namespace RoServer.GameApi;

public interface IApiTransport
{
    /// <summary>Carries a request to the handler and the response back.</summary>
    ValueTask<TResponse> Call<TRequest, TResponse>(TRequest request, Func<TRequest, ValueTask<TResponse>> handler);
}

public sealed class InMemoryTransport : IApiTransport
{
    public ValueTask<TResponse> Call<TRequest, TResponse>(TRequest request, Func<TRequest, ValueTask<TResponse>> handler) => handler(request);
}

/// <summary>Serialises the request and the response through JSON on every call.</summary>
public sealed class JsonRoundTripTransport : IApiTransport
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web);

    public async ValueTask<TResponse> Call<TRequest, TResponse>(TRequest request, Func<TRequest, ValueTask<TResponse>> handler)
    {
        var req = JsonSerializer.Deserialize<TRequest>(JsonSerializer.Serialize(request, Options), Options)!;
        var resp = await handler(req);
        return JsonSerializer.Deserialize<TResponse>(JsonSerializer.Serialize(resp, Options), Options)!;
    }
}
