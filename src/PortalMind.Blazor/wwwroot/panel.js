import { loadPortalMindSession, sendPortalMindTurn } from "../PortalMind/portalmind-client.js";

export function createClient() {
    let controller;
    return {
        load(endpoint, pageKey) {
            controller?.abort();
            controller = new AbortController();
            return loadPortalMindSession(endpoint, pageKey, { signal: controller.signal });
        },
        send(endpoint, pageKey, session, messages) {
            return sendPortalMindTurn(endpoint, pageKey, session, messages, { signal: controller.signal });
        },
        scroll(log) {
            log.scrollTop = log.scrollHeight;
        },
        abort() {
            controller?.abort();
        }
    };
}
