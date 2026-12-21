using FamilyOS.Maui.Controls;
using Microsoft.AspNetCore.SignalR.Client;
using FamilyOS.Maui.Services;
using Microsoft.Maui.Layouts;

namespace FamilyOS.Maui.Pages;

/// <summary>Family-wide chat backed by the authenticated chat API.</summary>
public sealed class ChatPage : ContentPage
{
    private readonly ChatApiClient _api;
    private readonly FamilyChatRealtimeClient _realtime;
    private readonly VerticalStackLayout _messages = new() { Spacing = 10 };
    private readonly Label _status = new() { FontSize = 12 };
    private readonly Entry _composer = new() { Placeholder = "Message your family…", MaxLength = 2000, ReturnType = ReturnType.Send };
    private readonly Button _send = new() { Text = "Send" };
    private readonly Button _refresh = new() { Text = "Refresh" };
    private readonly Button _older = new() { Text = "Load older messages" };
    private readonly ScrollView _scroll = new() { VerticalOptions = LayoutOptions.FillAndExpand };
    private readonly List<ChatMessageOrderKey> _messageOrder = new();
    private readonly ChatSendRetryPolicy _sendRetry = new();
    private ChatChannelDto? _channel;
    private DateTime? _oldestMessage;
    private bool _loading;
    private bool _sending;
    private bool _wasReconnecting;

    public ChatPage(ChatApiClient api, FamilyChatRealtimeClient realtime)
    {
        _api = api;
        _realtime = realtime;
        Title = "Chat";
        _status.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        _send.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        _refresh.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _older.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        _refresh.Clicked += async (_, _) =>
        {
            await LoadAsync();
            if (_channel is not null && _realtime.State != HubConnectionState.Connected)
                await StartRealtimeAsync();
        };
        _older.Clicked += async (_, _) => await LoadOlderAsync();
        _send.Clicked += async (_, _) => await SendAsync();
        _composer.Completed += async (_, _) => await SendAsync();

        _scroll.Content = _messages;
        var heading = Ui.PageHeader("Family chat", "A shared space for the whole household");
        var toolbar = new FlexLayout
        {
            Direction = FlexDirection.Row,
            Wrap = FlexWrap.Wrap,
            AlignItems = FlexAlignItems.Center,
            Children = { _refresh, _older }
        };
        var composer = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children = { _composer, _send }
        };
        Grid.SetColumn(_send, 1);
        Content = new Grid
        {
            Padding = new Thickness(16, 12),
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto)
            },
            RowSpacing = 10,
            Children = { heading, toolbar, _status, _scroll, composer }
        };
        Grid.SetRow(toolbar, 1);
        Grid.SetRow(_status, 2);
        Grid.SetRow(_scroll, 3);
        Grid.SetRow(composer, 4);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _realtime.MessageReceived -= OnMessageReceived;
        _realtime.MessageReceived += OnMessageReceived;
        _realtime.ConnectionStateChanged -= OnConnectionStateChanged;
        _realtime.ConnectionStateChanged += OnConnectionStateChanged;

        if (_channel is null && !_loading)
            await LoadAsync();

        if (_channel is not null)
            await StartRealtimeAsync();
    }

    protected override void OnDisappearing()
    {
        _realtime.MessageReceived -= OnMessageReceived;
        _realtime.ConnectionStateChanged -= OnConnectionStateChanged;
        _ = _realtime.StopAsync();
        base.OnDisappearing();
    }

    private async Task StartRealtimeAsync()
    {
        try
        {
            await _realtime.StartAsync();
            if (_channel is not null)
                _status.Text = $"{_channel.Name} · Live";
        }
        catch (FamilyApiException ex)
        {
            _status.Text = UserErrorMessage.From(ex);
        }
        catch (Exception)
        {
            if (_channel is not null)
                _status.Text = $"{_channel.Name} · Live updates unavailable. Refresh to check for messages.";
        }
    }

    private void OnMessageReceived(ChatMessageDto message)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (_channel is null || message.ChannelId != _channel.Id || !AddMessage(message))
                return;
            _status.Text = $"{_channel.Name} · New message";
            _ = ScrollToLatestAsync();
        });
    }

    private void OnConnectionStateChanged(HubConnectionState state)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (_channel is null)
                return;

            if (state == HubConnectionState.Reconnecting)
                _wasReconnecting = true;
            else if (state == HubConnectionState.Connected && _wasReconnecting)
            {
                _wasReconnecting = false;
                _ = RefreshAfterReconnectAsync();
            }

            _status.Text = state switch
            {
                HubConnectionState.Connected => $"{_channel.Name} · Live",
                HubConnectionState.Reconnecting => $"{_channel.Name} · Reconnecting…",
                _ => $"{_channel.Name} · Offline. Refresh to check for messages."
            };
        });
    }

    private async Task LoadAsync()
    {
        if (_loading) return;
        _loading = true;
        SetBusy(true);
        _status.Text = "Loading family chat…";
        try
        {
            _channel ??= await _api.GetChannelAsync();
            var rows = await _api.GetMessagesAsync(_channel.Id, 50);
            // Merge rather than replace: SignalR events may arrive while the REST
            // refresh is in flight. The shared ordering policy deduplicates both paths.
            foreach (var item in rows) AddMessage(item);
            _oldestMessage = rows.Count == 0 ? null : rows[0].SentAtUtc;
            _older.IsEnabled = rows.Count == 50;
            _status.Text = $"{_channel.Name} · {rows.Count} recent message(s)";
            await ScrollToLatestAsync();
        }
        catch (OperationCanceledException)
        {
            _status.Text = "The chat request timed out. Refresh and try again.";
        }
        catch (FamilyApiException ex)
        {
            _status.Text = UserErrorMessage.From(ex);
        }
        catch (HttpRequestException)
        {
            _status.Text = "FamilyOS could not be reached. Check your connection and try again.";
        }
        catch (Exception)
        {
            _status.Text = "Something went wrong while loading family chat.";
        }
        finally
        {
            _loading = false;
            SetBusy(false);
        }
    }

    private async Task LoadOlderAsync()
    {
        if (_loading || _channel is null || _oldestMessage is null) return;
        _loading = true;
        _older.IsEnabled = false;
        try
        {
            var rows = await _api.GetMessagesAsync(_channel.Id, 50, _oldestMessage);
            if (rows.Count == 0)
            {
                _status.Text = "No older messages.";
                return;
            }
            foreach (var item in rows)
                AddMessage(item);
            _oldestMessage = rows[0].SentAtUtc;
            _older.IsEnabled = rows.Count == 50;
            _status.Text = $"Loaded {rows.Count} older message(s).";
        }
        catch (Exception ex)
        {
            _status.Text = ex is FamilyApiException ? UserErrorMessage.From(ex) : "Could not load older messages.";
        }
        finally
        {
            _loading = false;
            _older.IsEnabled = true;
        }
    }

    private async Task SendAsync()
    {
        var body = _composer.Text?.Trim();
        if (string.IsNullOrWhiteSpace(body) || _sending) return;
        _sending = true;
        _send.IsEnabled = false;
        _composer.IsEnabled = false;
        try
        {
            _channel ??= await _api.GetChannelAsync();
            var clientMessageId = _sendRetry.IdFor(body);
            var sent = await _api.SendAsync(body, _channel.Id, clientMessageId);
            _sendRetry.Confirmed(clientMessageId);
            _composer.Text = string.Empty;
            AddMessage(sent);
            _status.Text = $"Sent · {sent.SentAtUtc.ToLocalTime():t}";
            await ScrollToLatestAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Message not sent",
                ex is FamilyApiException ? UserErrorMessage.From(ex) : "Could not send your message. Check your connection and try again.", "OK");
        }
        finally
        {
            _sending = false;
            _send.IsEnabled = true;
            _composer.IsEnabled = true;
        }
    }

    private bool AddMessage(ChatMessageDto item)
    {
        var key = new ChatMessageOrderKey(item.Id, item.SentAtUtc);
        var index = ChatMessageOrdering.FindInsertionIndex(_messageOrder, key);
        if (index < 0)
            return false;

        _messageOrder.Insert(index, key);
        _messages.Children.Insert(index, BuildMessage(item));
        return true;
    }

    private async Task RefreshAfterReconnectAsync()
    {
        if (_channel is null)
            return;

        try
        {
            var rows = await _api.GetMessagesAsync(_channel.Id, 50);
            foreach (var item in rows)
                AddMessage(item);

            if (rows.Count > 0 && (_oldestMessage is null || rows[0].SentAtUtc < _oldestMessage))
                _oldestMessage = rows[0].SentAtUtc;

            _older.IsEnabled = rows.Count == 50 || _oldestMessage is not null;
            _status.Text = $"{_channel.Name} · Live · Messages synchronized";
            await ScrollToLatestAsync();
        }
        catch (Exception)
        {
            // The live connection is restored; keep existing messages and let the
            // user refresh manually if the REST backfill is temporarily unavailable.
            _status.Text = $"{_channel.Name} · Live · Some messages may be missing. Refresh to sync.";
        }
    }

    private static Border BuildMessage(ChatMessageDto item)
    {
        var title = new Label { Text = item.SenderName, FontSize = 12, FontAttributes = FontAttributes.Bold };
        title.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        var body = new Label { Text = item.Body, FontSize = 15, LineBreakMode = LineBreakMode.WordWrap };
        body.SetDynamicResource(VisualElement.StyleProperty, "TextBody");
        var time = new Label { Text = item.SentAtUtc.ToLocalTime().ToString("g"), FontSize = 11, HorizontalTextAlignment = TextAlignment.End };
        time.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        var stack = new VerticalStackLayout { Spacing = 5, Children = { title, body, time } };
        var card = new Border { Padding = 12, Content = stack, HorizontalOptions = LayoutOptions.Fill };
        card.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        return card;
    }

    private async Task ScrollToLatestAsync()
    {
        await Task.Delay(30);
        if (_messages.Children.LastOrDefault() is Element last)
            await _scroll.ScrollToAsync(last, ScrollToPosition.End, false);
    }

    private void SetBusy(bool busy)
    {
        _refresh.IsEnabled = !busy;
        _older.IsEnabled = !busy && _oldestMessage is not null;
    }
}
