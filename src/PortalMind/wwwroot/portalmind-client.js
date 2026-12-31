function endpointUrl(value) {
    const url = new URL(value || "/portalmind", document.baseURI);
    if (url.origin !== location.origin || url.username || url.password || url.search || url.hash) {
        throw new Error("Invalid PortalMind endpoint");
    }

    return url.href.replace(/\/+$/, "");
}

export async function loadPortalMindSession(endpoint, pageKey, { signal, fetcher = fetch } = {}) {
    const query = pageKey == null ? "" : "?" + new URLSearchParams({ pageKey });
    const response = await fetcher(endpointUrl(endpoint) + "/session" + query, {
        signal, credentials: "same-origin", headers: { Accept: "application/json" }
    });
    if (!response.ok) throw new Error("PortalMind session unavailable");
    const session = await response.json();
    if (!session.brand || !session.scope || !session.headerName || !session.requestToken) {
        throw new Error("Invalid PortalMind session");
    }

    return session;
}

export async function sendPortalMindTurn(endpoint, pageKey, session, messages, { signal, fetcher = fetch } = {}) {
    const response = await fetcher(endpointUrl(endpoint) + "/chat", {
        method: "POST", signal, credentials: "same-origin",
        headers: { "Content-Type": "application/json", [session.headerName]: session.requestToken },
        body: JSON.stringify({ scope: session.scope, pageKey, messages })
    });

    if (response.status === 409) return { status: 409 };
    if (!response.ok) throw new Error("PortalMind reply unavailable");
    const { answer } = await response.json();
    if (typeof answer !== "string" || !answer.trim()) throw new Error("Invalid PortalMind reply");
    return { status: response.status, answer };
}
