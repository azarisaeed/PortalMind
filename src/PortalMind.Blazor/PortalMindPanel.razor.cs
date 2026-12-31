using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace PortalMind.Blazor;

public partial class PortalMindPanel : IAsyncDisposable
{
    [Parameter] public string Endpoint { get; set; } = "/portalmind";
    [Parameter] public string? PageKey { get; set; }
    [Parameter] public string? ContextVersion { get; set; }
    [Parameter] public string DefaultLanguage { get; set; } = "en";
    [Parameter] public bool Inline { get; set; }

    [Inject] private IJSRuntime Js { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    private readonly string titleId = "pm-title-" + Guid.NewGuid().ToString("N");
    private readonly string questionId = "pm-input-" + Guid.NewGuid().ToString("N");
    private readonly CancellationTokenSource lifetime = new();
    private readonly List<PortalMindMessage> messages = [];

    private (string Endpoint, string? PageKey, string? ContextVersion)? current;
    private Session? session;
    private IJSObjectReference? module;
    private Task<IJSObjectReference>? clientTask;
    private ElementReference log;
    private ElementReference launcher;
    private ElementReference closer;
    private string draft = "";
    private Notice notice = Notice.Loading;
    private int generation;
    private bool needsLoad;
    private bool needsScroll;
    private bool needsFocus;
    private bool open;
    private bool busy;
    private bool disposed;

    private bool IsVisible => Inline || open;
    private bool IsPersian => (session?.Brand.Language ?? DefaultLanguage) == "fa";
    private string Name => session?.Brand.AssistantName ?? Copy("Assistant", "دستیار");
    private string CurrentNotice => notice switch
    {
        Notice.Loading => Copy("Connecting…", "در حال اتصال…"),
        Notice.Replying => Copy("Preparing a reply…", "در حال آماده‌کردن پاسخ…"),
        Notice.Unavailable => Copy("The assistant is unavailable.", "دستیار در دسترس نیست."),
        Notice.Error => Copy("The assistant couldn’t reply. Try again.", "پاسخ دریافت نشد. دوباره تلاش کنید."),
        Notice.Changed => Copy("Your workspace changed. Start a new conversation.", "فضای کار تغییر کرد. گفت‌وگوی تازه‌ای شروع کنید."),
        _ => ""
    };

    private string? LogoUrl
    {
        get
        {
            var origin = new Uri(Navigation.BaseUri);
            if (session?.Brand.LogoUrl is not { Length: > 0 } logo || !Uri.TryCreate(origin, logo, out var url))
            {
                return null;
            }

            return string.IsNullOrEmpty(url.UserInfo) && (url.Scheme == Uri.UriSchemeHttps
                || (url.Scheme == Uri.UriSchemeHttp && url.GetLeftPart(UriPartial.Authority) == origin.GetLeftPart(UriPartial.Authority)))
                ? url.AbsoluteUri : null;
        }
    }

    private string Theme
    {
        get
        {
            var accent = session?.Brand.Accent;
            if (accent is not { Length: 7 } || accent[0] != '#' || !accent.Skip(1).All(Uri.IsHexDigit))
            {
                accent = "#5947ce";
            }

            var rgb = int.Parse(accent.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var luminance = .2126 * LinearChannel(rgb >> 16)
                + .7152 * LinearChannel((rgb >> 8) & 255)
                + .0722 * LinearChannel(rgb & 255);
            return $"--pm-accent:{accent};--pm-ink:{(luminance > .179 ? "#000" : "#fff")}";
        }
    }

    protected override void OnParametersSet()
    {
        var next = (Endpoint, PageKey, ContextVersion);
        if (current != next)
        {
            current = next;
            Reset();
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (needsFocus && !Inline)
        {
            needsFocus = false;
            try
            {
                await (open ? closer : launcher).FocusAsync();
            }
            catch (JSDisconnectedException)
            {
                return;
            }
        }

        if (needsLoad)
        {
            needsLoad = false;
            await LoadSessionAsync();
            if (!disposed)
            {
                StateHasChanged();
            }

            return;
        }

        if (needsScroll && IsVisible && clientTask?.IsCompletedSuccessfully == true)
        {
            needsScroll = false;
            try
            {
                var client = await clientTask;
                await client.InvokeVoidAsync("scroll", lifetime.Token, log);
            }
            catch (Exception error) when (error is JSDisconnectedException or OperationCanceledException)
            {
                // The browser disconnected before the log could scroll.
            }
        }
    }

    public Task RefreshAsync() => InvokeAsync(() =>
    {
        Reset();
        StateHasChanged();
    });

    private void Reset()
    {
        generation++;
        needsLoad = true;
        needsScroll = false;
        session = null;
        messages.Clear();
        draft = "";
        busy = false;
        notice = Notice.Loading;
    }

    private async Task LoadSessionAsync()
    {
        var version = generation;
        var endpoint = Endpoint;
        var pageKey = PageKey;
        try
        {
            if (clientTask is null || clientTask.IsFaulted || clientTask.IsCanceled)
            {
                clientTask = CreateClientAsync();
            }

            var client = await clientTask;
            if (disposed || version != generation)
            {
                return;
            }

            var result = await client.InvokeAsync<Session>("load", lifetime.Token, endpoint, pageKey);
            if (!disposed && version == generation)
            {
                session = result;
                notice = Notice.None;
            }
        }
        catch (Exception error) when (error is JSException or JSDisconnectedException or OperationCanceledException)
        {
            if (!disposed && version == generation)
            {
                notice = Notice.Unavailable;
            }
        }
    }

    private async Task<IJSObjectReference> CreateClientAsync()
    {
        module ??= await Js.InvokeAsync<IJSObjectReference>("import", lifetime.Token, "./_content/PortalMind.Blazor/panel.js");
        return await module.InvokeAsync<IJSObjectReference>("createClient", lifetime.Token);
    }

    private Task SubmitAsync() => SendAsync(draft, clearDraft: true);

    private async Task SendAsync(string value, bool clearDraft = false)
    {
        var content = value.Trim();
        if (busy || session is not { } activeSession || clientTask is null || content.Length is 0 or > 600)
        {
            return;
        }

        var version = generation;
        var endpoint = Endpoint;
        var pageKey = PageKey;
        var user = new PortalMindMessage("user", content);
        messages.Add(user);
        var turn = messages.TakeLast(19).ToArray();
        busy = true;
        needsScroll = true;
        notice = Notice.Replying;
        if (clearDraft)
        {
            draft = "";
        }

        try
        {
            var client = await clientTask;
            var result = await client.InvokeAsync<Turn>("send", lifetime.Token, endpoint, pageKey, activeSession, turn);
            if (disposed || version != generation)
            {
                return;
            }

            if (result.Status == 409)
            {
                Reset();
                needsLoad = false;
                var refreshed = generation;
                await LoadSessionAsync();
                if (!disposed && refreshed == generation && session is not null)
                {
                    notice = Notice.Changed;
                }

                return;
            }

            if (result.Answer is not { Length: > 0 } answer)
            {
                RestoreDraft(content);
                return;
            }

            messages.Add(new PortalMindMessage("assistant", answer));
            if (messages.Count > 20)
            {
                messages.RemoveRange(0, messages.Count - 20);
            }

            needsScroll = true;
            notice = Notice.None;
        }
        catch (Exception error) when (error is JSException or JSDisconnectedException or OperationCanceledException)
        {
            if (!disposed && version == generation)
            {
                RestoreDraft(content);
            }
        }
        finally
        {
            if (!disposed && version == generation)
            {
                busy = false;
            }
        }
    }

    private void RestoreDraft(string question)
    {
        messages.RemoveAt(messages.Count - 1);
        if (draft.Length == 0)
        {
            draft = question;
        }

        notice = Notice.Error;
    }

    private void Open()
    {
        open = needsFocus = needsScroll = true;
    }

    private void Close()
    {
        open = false;
        needsFocus = true;
    }

    private void HandleKey(KeyboardEventArgs keyboard)
    {
        if (!Inline && keyboard.Key == "Escape")
        {
            Close();
        }
    }

    public async ValueTask DisposeAsync()
    {
        disposed = true;
        await lifetime.CancelAsync();
        try
        {
            if (clientTask is { IsCompletedSuccessfully: true })
            {
                var client = await clientTask;
                await client.InvokeVoidAsync("abort");
                await client.DisposeAsync();
            }

            if (module is not null)
            {
                await module.DisposeAsync();
            }
        }
        catch (JSDisconnectedException)
        {
            // The browser circuit is already gone.
        }
        finally
        {
            lifetime.Dispose();
        }
    }

    private string Copy(string english, string persian) => IsPersian ? persian : english;

    private static double LinearChannel(int channel)
    {
        var value = channel / 255d;
        return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
    }

    private enum Notice { None, Loading, Replying, Unavailable, Error, Changed }

    private sealed record Session(PortalMindBrand Brand, string Scope, string HeaderName, string RequestToken);

    private sealed record Turn(int Status, string? Answer);
}
