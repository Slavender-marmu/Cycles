(() => {
    const feedback = document.querySelector("[data-club-feedback]");
    const chat = document.querySelector("[data-club-chat]");
    const refreshChat = chat ? startChat(chat) : null;
    const errors = {
        400: "Check the values and try again.",
        403: "You don't have access to perform this action.",
        404: "The requested item is unavailable.",
        409: "This action is unavailable in the current state. Refresh and try again."
    };

    for (const form of document.querySelectorAll("form[data-club-action]")) {
        for (const row of form.querySelectorAll("[data-rider-id]")) {
            const outcome = row.querySelector("[name=outcome]");
            const time = row.querySelector("[name=time]");
            function updateTime() {
                time.disabled = outcome.value !== "0";
                time.required = !time.disabled;
            }
            outcome.addEventListener("change", updateTime);
            updateTime();
        }
        form.addEventListener("submit", async event => {
            event.preventDefault();
            if (form.dataset.confirm && !window.confirm(form.dataset.confirm)) return;
            const status = form.querySelector("[data-action-status]") ?? feedback;
            const button = event.submitter ?? form.querySelector("button[type=submit]");
            const formData = new FormData(form, event.submitter);
            const request = { method: "POST", body: formData };

            if (form.hasAttribute("data-result-form")) {
                const results = [...form.querySelectorAll("[data-rider-id]")]
                    .map(row => ({
                        userId: row.dataset.riderId,
                        outcome: Number(row.querySelector("[name=outcome]").value),
                        time: row.querySelector("[name=time]").disabled ? null : row.querySelector("[name=time]").value.trim()
                    }));

                request.headers = {
                    "Content-Type": "application/json",
                    RequestVerificationToken: formData.get("__RequestVerificationToken")
                };
                request.body = JSON.stringify(results);
            }

            button.disabled = true;
            showStatus(status, "");
            try {
                const response = await fetch(form.action, request);
                if (response.redirected) {
                    window.location.assign(response.url);
                    return;
                }
                if (!response.ok) {
                    showStatus(status, errors[response.status] ?? `Request failed (${response.status}).`);
                    return;
                }
                if (form.hasAttribute("data-reload")) {
                    window.location.reload();
                    return;
                }
                if (form.hasAttribute("data-send-chat")) {
                    form.reset();
                    showStatus(status, "Message sent.");
                    await refreshChat();
                    return;
                }
                showStatus(status, form.dataset.success ?? "Saved.");
            } catch {
                showStatus(status, "Could not reach the server. Try again.");
            } finally {
                button.disabled = false;
            }
        });
    }

    function showStatus(element, message) {
        element.textContent = message;
        element.hidden = !message;
        if (element === feedback && message) {
            element.scrollIntoView({ block: "nearest" });
        }
    }

    function startChat(section) {
        const messages = section.querySelector("[data-chat-messages]");
        const status = section.querySelector("[data-chat-status]");
        const olderButton = section.querySelector("[data-chat-older]");
        const refreshButton = section.querySelector("[data-chat-refresh]");
        let oldestId;
        let newestId;
        let canLoadOlder = false;
        let loading = false;

        olderButton.addEventListener("click", () => load(true));
        refreshButton.addEventListener("click", () => load());
        load();
        window.setInterval(() => {
            if (!document.hidden) {
                load();
            }
        }, 5000);
        return load;

        async function load(older = false) {
            if (loading) {
                return;
            }

            loading = true;
            olderButton.disabled = true;
            refreshButton.disabled = true;
            const url = new URL(section.dataset.messagesUrl, window.location.href);
            if (older && oldestId !== undefined) {
                url.searchParams.set("before", oldestId);
            } else if (newestId !== undefined) {
                url.searchParams.set("after", newestId);
            }

            try {
                const response = await fetch(url);
                if (!response.ok || response.redirected) {
                    showStatus(status, "Chat is unavailable. Refresh the page to check access.");
                    return;
                }

                const page = await response.json();
                const items = page.messages.map(renderMessage);
                if (older || newestId === undefined) {
                    canLoadOlder = page.hasMore;
                }
                if (items.length) {
                    if (older) {
                        oldestId = page.messages[0].id;
                        messages.prepend(...items);
                    } else {
                        oldestId ??= page.messages[0].id;
                        newestId = page.messages.at(-1).id;
                        messages.append(...items);
                    }
                }
                showStatus(status, messages.childElementCount ? "" : "No messages yet.");
            } catch {
                showStatus(status, "Could not load messages. Try Refresh.");
            } finally {
                loading = false;
                olderButton.disabled = !canLoadOlder;
                refreshButton.disabled = false;
            }
        }
    }

    function renderMessage(message) {
        const item = document.createElement("li");
        item.className = "list-group-item py-1";
        const author = document.createElement("strong");
        author.textContent = message.authorDisplayName ?? (message.authorUsername ? `@${message.authorUsername}` : "Former rider");
        const time = document.createElement("time");
        time.className = "text-muted small ms-2";
        time.dateTime = message.sentAt;
        time.textContent = new Date(message.sentAt).toLocaleString();
        const body = document.createElement("div");
        body.className = "text-break";
        body.style.whiteSpace = "pre-wrap";
        body.textContent = message.text;
        item.append(author, time, body);
        return item;
    }
})();
