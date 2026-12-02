#nullable enable
using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using BTCPayServer.Services;
using Microsoft.AspNetCore.SignalR;

namespace BTCPayServer.Blazor;

public sealed class BlazorConnectionHandler : IHubFilter, IDisposable
{
    private readonly BTCPayServerSecurityStampValidator.SecurityStampInvalidator _invalidator;
    private readonly CircuitUserRevalidator _revalidator;
    private readonly ConcurrentDictionary<string, HubCallerContext> _connections = new();

    public BlazorConnectionHandler(
        BTCPayServerSecurityStampValidator.SecurityStampInvalidator invalidator,
        CircuitUserRevalidator revalidator)
    {
        _invalidator = invalidator;
        _revalidator = revalidator;
        _invalidator.Invalidated += AbortConnections;
    }

    public async Task OnConnectedAsync(HubLifetimeContext context, Func<HubLifetimeContext, Task> next)
    {
        var connection = context.Context;
        // Register before validating, so revocation racing with a handshake cannot miss this connection.
        _connections[connection.ConnectionId] = connection;
        try
        {
            // Check once per connection, including reconnects, even if the cookie's validation interval has not elapsed.
            if (await _revalidator.Revalidate(connection.User) is null || connection.ConnectionAborted.IsCancellationRequested)
            {
                connection.Abort();
                _connections.TryRemove(connection.ConnectionId, out _);
                return;
            }
            await next(context);
        }
        catch
        {
            _connections.TryRemove(connection.ConnectionId, out _);
            throw;
        }
    }

    public Task OnDisconnectedAsync(HubLifetimeContext context, Exception? exception,
        Func<HubLifetimeContext, Exception?, Task> next)
    {
        _connections.TryRemove(context.Context.ConnectionId, out _);
        return next(context, exception);
    }

    private void AbortConnections(string userId)
    {
        foreach (var connection in _connections.Values)
        {
            if (connection.User.GetIdOrNull() == userId)
                connection.Abort();
        }
    }

    public void Dispose() => _invalidator.Invalidated -= AbortConnections;
}
