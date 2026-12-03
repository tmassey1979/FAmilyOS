using FamilyOS.Maui.Configuration;
using Microsoft.AspNetCore.SignalR.Client;

namespace FamilyOS.Maui.Services;

/// <summary>Authenticated SignalR connection for family chat updates.</summary>
public sealed class FamilyChatRealtimeClient : IAsyncDisposable
{
    private readonly IAuthSessionService _auth;
    private readonly Uri _hubUri;
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private HubConnection? _connection;

    public FamilyChatRealtimeClient(IAuthSessionService auth)
    {
        _auth = auth;
        _hubUri = FamilyChatHubEndpoint.Create(FamilyOsEndpointConfiguration.Current.ApiBaseUri);
    }

    public event Action<ChatMessageDto>? MessageReceived;
    public event Action<HubConnectionState>? ConnectionStateChanged;

    public HubConnectionState State => _connection?.State ?? HubConnectionState.Disconnected;

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleGate.WaitAsync(cancellationToken);
        try
        {
            var accessToken = await _auth.GetAccessTokenAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(accessToken))
                throw new FamilyApiException(System.Net.HttpStatusCode.Unauthorized, "Sign in to connect to family chat.");

            _connection ??= CreateConnection();
            if (_connection.State == HubConnectionState.Connected)
                return;

            if (_connection.State == HubConnectionState.Disconnected)
            {
                await _connection.StartAsync(cancellationToken);
                ConnectionStateChanged?.Invoke(_connection.State);
            }
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleGate.WaitAsync(cancellationToken);
        try
        {
            if (_connection is not null && _connection.State != HubConnectionState.Disconnected)
                await _connection.StopAsync(cancellationToken);

            ConnectionStateChanged?.Invoke(HubConnectionState.Disconnected);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _lifecycleGate.WaitAsync();
        try
        {
            if (_connection is not null)
            {
                await _connection.DisposeAsync();
                _connection = null;
            }
        }
        finally
        {
            _lifecycleGate.Release();
            _lifecycleGate.Dispose();
        }
    }

    private HubConnection CreateConnection()
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(_hubUri, options =>
            {
                // The provider runs again during automatic reconnect, so refreshed tokens are used.
                options.AccessTokenProvider = () => _auth.GetAccessTokenAsync();
            })
            .WithAutomaticReconnect()
            .Build();

        connection.On<ChatMessageDto>("messageReceived", message => MessageReceived?.Invoke(message));
        connection.Reconnecting += _ =>
        {
            ConnectionStateChanged?.Invoke(HubConnectionState.Reconnecting);
            return Task.CompletedTask;
        };
        connection.Reconnected += _ =>
        {
            ConnectionStateChanged?.Invoke(HubConnectionState.Connected);
            return Task.CompletedTask;
        };
        connection.Closed += _ =>
        {
            ConnectionStateChanged?.Invoke(HubConnectionState.Disconnected);
            return Task.CompletedTask;
        };

        return connection;
    }
}
