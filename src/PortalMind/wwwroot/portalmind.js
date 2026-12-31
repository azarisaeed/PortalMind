import { loadPortalMindSession, sendPortalMindTurn } from "./portalmind-client.js";

const labels = {
    en: {
        name: "Assistant", open: "Open assistant", close: "Close assistant", you: "You",
        greeting: "What can I help you with on this page?", question: "Your question", send: "Send",
        placeholder: "Ask a question…", loading: "Connecting…", replying: "Preparing a reply…",
        unavailable: "The assistant is unavailable.", error: "The assistant couldn’t reply. Try again.",
        changed: "Your workspace changed. Start a new conversation.", retry: "Reconnect", suggestions: "Suggested questions"
    },
    fa: {
        name: "دستیار", open: "باز کردن دستیار", close: "بستن دستیار", you: "شما",
        greeting: "در این صفحه چطور می‌توانم کمکتان کنم؟", question: "سؤال شما", send: "ارسال",
        placeholder: "سؤالتان را بپرسید…", loading: "در حال اتصال…", replying: "در حال آماده‌کردن پاسخ…",
        unavailable: "دستیار در دسترس نیست.", error: "پاسخ دریافت نشد. دوباره تلاش کنید.",
        changed: "فضای کار تغییر کرد. گفت‌وگوی تازه‌ای شروع کنید.", retry: "اتصال دوباره", suggestions: "سؤال‌های پیشنهادی"
    }
};

function element(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text) node.textContent = text;
    return node;
}

class PortalMind extends HTMLElement {
    static observedAttributes = ["endpoint", "page-key", "inline"];

    #request;
    #session;
    #history = [];
    #busy = false;
    #copy = labels.en;
    #ui;

    connectedCallback() {
        if (!this.#ui) this.#mount();
        this.refresh();
    }

    disconnectedCallback() {
        this.#request?.abort();
    }

    attributeChangedCallback(name, previous, current) {
        if (previous === current || !this.isConnected || !this.#ui) return;
        if (name === "inline") this.#setPanelState(this.hasAttribute("inline"));
        else this.refresh();
    }

    async refresh() {
        if (!this.isConnected || !this.#ui) return;
        this.#request?.abort();
        const request = new AbortController();
        const { signal } = request;
        this.#request = request;
        this.#session = null;
        this.#history = [];
        this.#busy = false;
        this.#ui.log.replaceChildren();
        this.#ui.prompts.replaceChildren();
        this.#ui.input.value = "";
        this.#ui.retry.hidden = true;
        this.#setBrand({ language: document.documentElement.lang.split("-")[0] });
        this.#notice("loading");
        this.#updateControls();

        try {
            const session = await loadPortalMindSession(this.getAttribute("endpoint"), this.getAttribute("page-key"),
                { signal, fetcher: this.#fetcher() });

            if (signal.aborted) return;
            this.#session = session;
            this.#setBrand(session.brand);
            this.#append({ role: "assistant", content: this.#copy.greeting });
            this.#notice();

            for (const question of (session.brand.suggestedQuestions || []).slice(0, 5)) {
                if (typeof question !== "string" || !question.trim() || question.length > 600) continue;
                const button = element("button", "", question);
                button.type = "button";
                button.addEventListener("click", () => this.#send(question));
                this.#ui.prompts.append(button);
            }
        } catch (error) {
            if (!signal.aborted) {
                this.#notice("unavailable");
                this.#ui.retry.hidden = false;
            }
        } finally {
            if (!signal.aborted) this.#updateControls();
        }
    }

    #mount() {
        const root = this.attachShadow({ mode: "open" });
        const style = element("link");
        style.rel = "stylesheet";
        style.href = new URL("./portalmind.css", import.meta.url).href;

        const frame = element("div", "frame");
        const launcher = element("button", "launcher");
        const launcherMark = element("span", "launcher-mark", "✦");
        launcherMark.setAttribute("aria-hidden", "true");
        const launcherName = element("span");
        launcher.append(launcherMark, launcherName);
        launcher.type = "button";
        launcher.setAttribute("aria-controls", "portal-mind-panel");
        launcher.setAttribute("aria-expanded", "false");

        const panel = element("section", "panel");
        panel.id = "portal-mind-panel";
        panel.setAttribute("aria-labelledby", "portal-mind-name");
        panel.hidden = true;

        const header = element("header", "header");
        const mark = element("span", "mark", "✦");
        mark.setAttribute("aria-hidden", "true");
        const title = element("h2");
        title.id = "portal-mind-name";
        const close = element("button", "close", "×");
        close.type = "button";
        header.append(mark, title, close);

        const log = element("div", "log");
        log.setAttribute("role", "log");
        log.setAttribute("aria-relevant", "additions");
        log.tabIndex = 0;
        const prompts = element("div", "prompts");
        prompts.setAttribute("role", "group");
        const status = element("p", "status");
        status.setAttribute("role", "status");
        const retry = element("button", "retry");
        retry.type = "button";
        retry.hidden = true;

        const form = element("form", "composer");
        const label = element("label", "sr-only");
        label.htmlFor = "portal-mind-question";
        const input = element("input");
        input.id = "portal-mind-question";
        input.type = "text";
        input.maxLength = 600;
        input.autocomplete = "off";
        input.dir = "auto";
        const send = element("button", "send", "↑");
        send.type = "submit";
        form.append(label, input, send);
        panel.append(header, log, prompts, status, retry, form);
        frame.append(launcher, panel);
        root.append(style, frame);

        this.#ui = { frame, launcher, launcherName, panel, mark, title, close, log, prompts, status, retry, label, input, send };
        this.#setPanelState(this.hasAttribute("inline"));
        launcher.addEventListener("click", () => this.#toggle(true));
        close.addEventListener("click", () => this.#toggle(false));
        frame.addEventListener("keydown", event => {
            if (event.key === "Escape" && !panel.hidden && !this.hasAttribute("inline")) this.#toggle(false);
        });
        retry.addEventListener("click", () => this.refresh());
        input.addEventListener("input", () => this.#updateControls());
        form.addEventListener("submit", event => {
            event.preventDefault();
            this.#send(input.value, true);
        });
    }

    #setBrand(brand) {
        const { frame, launcher, launcherName, mark, title, close, log, prompts, retry, label, input, send } = this.#ui;
        const isPersian = brand.language === "fa";
        this.#copy = isPersian ? labels.fa : labels.en;
        frame.dir = isPersian ? "rtl" : "ltr";
        frame.lang = isPersian ? "fa" : "en";
        const accent = /^#[\da-f]{6}$/i.test(brand.accent || "") ? brand.accent : "#5947ce";
        const rgb = accent.slice(1).match(/../g).map(value => parseInt(value, 16) / 255);
        const linear = rgb.map(value => value <= .04045 ? value / 12.92 : ((value + .055) / 1.055) ** 2.4);
        const luminance = .2126 * linear[0] + .7152 * linear[1] + .0722 * linear[2];
        frame.style.setProperty("--accent", accent);
        frame.style.setProperty("--accent-ink", luminance > .179 ? "#000" : "#fff");

        title.textContent = launcherName.textContent = brand.assistantName || this.#copy.name;
        launcher.setAttribute("aria-label", this.#copy.open + " · " + title.textContent);
        close.setAttribute("aria-label", this.#copy.close);
        log.setAttribute("aria-label", title.textContent);
        prompts.setAttribute("aria-label", this.#copy.suggestions);
        retry.textContent = this.#copy.retry;
        label.textContent = this.#copy.question;
        input.placeholder = this.#copy.placeholder;
        send.setAttribute("aria-label", this.#copy.send);
        mark.textContent = "✦";
        if (brand.logoUrl) {
            try {
                const logo = new URL(brand.logoUrl, document.baseURI);
                if (logo.protocol === "https:" || (logo.protocol === "http:" && logo.origin === location.origin)) {
                    const image = element("img");
                    image.src = logo.href;
                    image.alt = "";
                    image.referrerPolicy = "no-referrer";
                    image.addEventListener("error", () => {
                        if (image.isConnected) mark.textContent = "✦";
                    });
                    mark.replaceChildren(image);
                }
            } catch {
                // The default mark remains visible if a host supplies a malformed URL.
            }
        }
    }

    #toggle(open) {
        const { launcher, input, close } = this.#ui;
        this.#setPanelState(open);
        if (open) (input.disabled ? close : input).focus();
        else launcher.focus();
    }

    #setPanelState(open) {
        const { panel, launcher } = this.#ui;
        panel.hidden = !open;
        launcher.hidden = open;
        launcher.setAttribute("aria-expanded", String(open));
    }

    async #send(value, clearDraft = false) {
        const content = value.trim();
        const session = this.#session;
        if (this.#busy || !session || !content || content.length > 600) return;

        const signal = this.#request.signal;
        const { input, log } = this.#ui;
        const message = { role: "user", content };
        this.#busy = true;
        const bubble = this.#append(message);
        if (clearDraft) input.value = "";
        this.#notice("replying");
        this.#updateControls();

        try {
            const result = await sendPortalMindTurn(this.getAttribute("endpoint"), this.getAttribute("page-key"),
                session, [...this.#history.slice(-18), message], { signal, fetcher: this.#fetcher() });

            if (signal.aborted) return;
            if (result.status === 409) {
                const refreshed = this.refresh();
                const request = this.#request;
                await refreshed;
                if (request === this.#request && this.#session) this.#notice("changed");
                return;
            }
            const reply = { role: "assistant", content: result.answer };
            this.#history = [...this.#history.slice(-18), message, reply];
            this.#append(reply);
            while (log.children.length > 21) log.children[1].remove();
            this.#scrollToLatest();
            this.#notice();
        } catch (error) {
            if (!signal.aborted) {
                bubble.remove();
                if (!input.value) input.value = content;
                this.#notice("error");
            }
        } finally {
            if (!signal.aborted) {
                this.#busy = false;
                this.#updateControls();
            }
        }
    }

    #append(message) {
        const user = message.role === "user";
        const bubble = element("p", "message " + (user ? "user" : "reply"));
        const speaker = user ? this.#copy.you : this.#ui.title.textContent;
        bubble.append(element("span", "sr-only", speaker), element("span", "message-text", message.content));
        bubble.dir = "auto";
        this.#ui.log.append(bubble);
        this.#scrollToLatest();
        return bubble;
    }

    #scrollToLatest() {
        const log = this.#ui.log;
        log.scrollTop = log.scrollHeight;
    }

    #fetcher() {
        return typeof this.fetcher === "function" ? this.fetcher.bind(this) : fetch;
    }

    #notice(key) {
        this.#ui.status.textContent = key ? this.#copy[key] : "";
    }

    #updateControls() {
        const { input, send, prompts } = this.#ui;
        input.disabled = !this.#session;
        send.disabled = !this.#session || this.#busy || !input.value.trim();
        for (const button of prompts.children) button.disabled = this.#busy;
    }
}

if (!customElements.get("portal-mind")) customElements.define("portal-mind", PortalMind);
