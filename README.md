# PortalMind

<div lang="fa" dir="rtl">

PortalMind یک دستیار متن‌باز برای نصب داخل سامانه‌های موجود است. دو روش نصب دارد. ویجت وب با یک تگ HTML اضافه می‌شود و در فرانت‌اندهای مختلف کار می‌کند. کامپوننت بومی Blazor را می‌توان با یک پروفایل در بک‌اند ثبت کرد و داخل چیدمان سامانه گذاشت. هر دو روش نام، لوگو، رنگ و زبان را از سامانهٔ میزبان می‌گیرند.

سامانهٔ میزبان تعیین می‌کند هر کاربر به کدام فضای کار دسترسی دارد و دستیار چه داده‌ای از صفحه می‌بیند. داشبورد فروشگاه فقط نمونهٔ نصب است. دمو با دو برند فارسی و انگلیسی و دادهٔ ساختگی، بدون کلید API اجرا می‌شود.

</div>

## Demo screenshots

### Floating widget in Persian

![PortalMind's floating assistant open at the bottom left of the Persian Abr store dashboard](docs/screenshots/floating-widget-fa.png)

<details>
<summary>Inline widget and Blazor previews</summary>

### Inline web widget

![Fieldwork's branded PortalMind widget answering an order question next to the dashboard](docs/screenshots/inline-widget-en.png)

### Native Blazor component

![PortalMind's Blazor panel answering a question about the latest order from the Fieldwork orders page](docs/screenshots/blazor-orders-en.png)

</details>

## Install as a web widget

Use the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Add a project reference to [src/PortalMind/PortalMind.csproj](src/PortalMind/PortalMind.csproj), or build a package with `dotnet pack src/PortalMind -o ./packages` and install it from that local feed.

Register the assistant alongside the host's existing authentication and authorization:

```csharp
using PortalMind;

builder.Services.AddPortalMind<HostContextProvider, HostResponder>();

// On the existing WebApplication
app.MapStaticAssets();
app.MapPortalMind();
```

Reuse the host's existing `MapStaticAssets()` call if present. The two assistant endpoints require authentication by default. Add the host's authorization policy to the route group with `app.MapPortalMind().RequireAuthorization("YourPolicy")` when needed.

### Floating widget

Include the widget in the host layout. The button sits in the bottom-right corner in English and the bottom-left corner in Persian. Clicking it opens the chat over the current page. Close it with the close button or press Escape while focus is inside the chat.

```html
<script type="module" src="/_content/PortalMind/portalmind.js"></script>
<portal-mind endpoint="/portalmind" page-key="orders"></portal-mind>
```

For an always-visible panel inside the page, add the `inline` attribute. Serve the module and its stylesheet and API on the same origin as the host page. The widget uses the host's cookie session by default. A bearer-authenticated frontend can set the element's `fetcher` property to its authenticated fetch function. Pass through the widget's request options, including its antiforgery header, and call `refresh()` after assigning the function.

<div lang="fa" dir="rtl">

برای حالت شناور، تگ را بدون ویژگی <code>inline</code> در چیدمان سامانه بگذارید. در نسخهٔ فارسی دکمه پایینِ سمت چپ و در نسخهٔ انگلیسی پایینِ سمت راست ظاهر می‌شود. <a href="http://localhost:5252/b/abr/floating">دموی فارسی</a> · <a href="http://localhost:5252/b/fieldwork/floating">دموی انگلیسی</a>

</div>

## Install as a native Blazor component

Reference [PortalMind.Blazor](src/PortalMind.Blazor/PortalMind.Blazor.csproj) from the host, or build its NuGet package alongside the base PortalMind package. Register a profile for the assistant and map it to a host route:

```csharp
using PortalMind;

builder.Services.AddPortalMindProfile<HostContextProvider, HostResponder>("operations");

// On the existing WebApplication
app.MapPortalMindProfile("operations", "/assist/operations");
```

Named profiles can use different context providers, responders, and authorization policies. For the OpenAI-compatible responder, use `AddPortalMindOpenAi<TContext>(endpoint, model, apiKey, profile: "operations")`.

Place `PortalMindPanel` in a layout or page of a Blazor Web App with Interactive Server enabled:

```razor
@using PortalMind.Blazor
@using static Microsoft.AspNetCore.Components.Web.RenderMode

<PortalMindPanel Endpoint="/assist/operations" PageKey="orders" @rendermode="InteractiveServer" />
```

Use the host's existing `AddInteractiveServerComponents()`, `AddInteractiveServerRenderMode()`, Blazor script, and app CSS isolation bundle. When the layout or page is already interactive, the panel can use its render mode. By default, the launcher opens a docked side panel. Set `Inline="true"` to render inside the layout. The component calls the same authorized, same-origin API using the browser's session cookies.

Pass the current page identifier as `PageKey`. Change `ContextVersion` or call `RefreshAsync()` via a component reference when the signed-in user or workspace changes on the same page.

### Context and responses

Implement [IPortalMindContextProvider](src/PortalMind/PortalMindContext.cs) with the host's current identity and workspace permissions. Return a `PortalMindContext` with:

- `Scope` as a short, stable server-side identifier for the authenticated user and the selected workspace. PortalMind protects this value before sending it to the browser and rejects a chat turn if the current scope has changed.
- `Brand` for the assistant name, accent, logo URL, language (`fa` or `en`), and suggested questions.
- `Data` from the host's authorized read services. Treat `page-key` and any route or query values as user input. Return `null` when the workspace or page is unavailable to the user.

Implement `IPortalMindResponder` with the host's own logic, or register the included OpenAI-compatible responder:

```csharp
builder.Services.AddPortalMindOpenAi<HostContextProvider>(
    new Uri(builder.Configuration["Assistant:Endpoint"]!),
    builder.Configuration["Assistant:Model"]!,
    builder.Configuration["Assistant:ApiKey"]);
```

Use an HTTPS chat completions URL or loopback HTTP for a local model. Supply credentials through the host's secret configuration. The model receives the data your context provider returns and recent chat messages.

The browser holds the current conversation in memory. Changing `page-key` or `endpoint` reloads the context and clears the chat. If a single-page app changes sign-in or workspace while both attributes stay the same, call `document.querySelector("portal-mind").refresh()`.

### HTTP interface

`MapPortalMind()` registers `GET /portalmind/session?pageKey=...` and `POST /portalmind/chat`. The session returns `brand`, a protected `scope`, and the antiforgery `headerName` and `requestToken`. For chat, send the scope, optional page key, and alternating user/assistant messages ending in a user turn as JSON. Use the session's antiforgery header and cookies. A successful reply contains an `answer` string. A scope mismatch returns `409` and requires a new session. ASP.NET Core antiforgery header validation must be enabled, which is the default.

## Run the sample host

```sh
dotnet run --project samples/PortalMind.Demo
```

Use the display switcher in either sample to compare the three demos.

| Display mode | Persian | English |
| --- | --- | --- |
| Floating web widget | [Abr](http://localhost:5252/b/abr/floating) | [Fieldwork](http://localhost:5252/b/fieldwork/floating) |
| Inline web widget | [Abr](http://localhost:5252/b/abr) | [Fieldwork](http://localhost:5252/b/fieldwork) |
| Inline Blazor component | [Abr](http://localhost:5252/b/abr/native) | [Fieldwork](http://localhost:5252/b/fieldwork/native) |

The [sample context provider](samples/PortalMind.Demo/Workspaces/DemoContextProvider.cs) shows how the host supplies different data and settings for each business. The demo permits anonymous access to its synthetic data. The library endpoints used in an existing host require authorization by default.

PortalMind is distributed under the [MIT License](LICENSE).
