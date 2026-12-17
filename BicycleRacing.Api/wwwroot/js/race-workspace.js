(() => {
    const workspace = document.querySelector("[data-race-workspace]");
    const preview = workspace.querySelector('[data-race-panel="preview"]');
    const editor = workspace.querySelector('[data-race-panel="edit"]');
    const form = editor.querySelector("form");
    const rails = [...workspace.querySelectorAll("[data-workspace-open]")];
    const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)");
    const panels = new Map([...workspace.querySelectorAll("[data-race-panel]")]
        .map(panel => [panel.dataset.racePanel, panel]));
    const hashSide = () => [...panels].find(([, panel]) => "#" + panel.id === location.hash)?.[0] ?? "preview";
    const finalize = panels.get("finalize")?.querySelector("form");
    if (finalize) {
        const schedule = finalize.querySelector("#SchedulePublish");
        const time = finalize.querySelector("#PublishAtUtc");
        function updateSchedule() {
            finalize.querySelector("#publish-time").hidden = !schedule.checked;
            time.disabled = !schedule.checked;
            time.required = schedule.checked;
            schedule.setAttribute("aria-expanded", String(schedule.checked));
        }
        schedule.addEventListener("change", updateSchedule);
        updateSchedule();
        finalize.addEventListener("submit", event => {
            if (editor.querySelector('[data-state="unsaved"]')) {
                event.preventDefault();
                finalize.querySelector("[data-finalize-error]").textContent = "Save your edits before finalizing.";
            }
        });
        form.addEventListener("account:saved", () => finalize.querySelector("[data-finalize-error]").textContent = "");
    }
    const previewFields = new Map([...preview.querySelectorAll("[data-race-field]")]
        .map(field => [field.dataset.raceField, field]));
    const pageTitleSuffix = document.querySelector("title").textContent.slice(previewFields.get("name").textContent.length);
    const editableFields = new Map(Object.entries({
        Name: "name",
        Category: "categoryLabel",
        WhatDescription: "whatDescription",
        WhoDescription: "whoDescription",
        WhereDescription: "whereDescription",
        WhenDescription: "whenDescription",
        StartDate: "startDateLabel",
        EndDate: "endDateLabel"
    }));
    const monthFormat = new Intl.DateTimeFormat("en-US", { month: "short", timeZone: "UTC" });
    let activeSide = "preview";
    let finishTransition;

    function formatScheduleDate(value) {
        if (!value) return "Not set";
        // The form already represents UTC, so keep its wall time as entered.
        const [year, month, day, time] = value.split(/[-T]/);
        const monthLabel = monthFormat.format(Date.UTC(2000, Number(month) - 1));
        return `${day} ${monthLabel} ${year}, ${time.slice(0, 5)}`;
    }

    function renderPreviewField(key, value) {
        const label = value || (key === "name" ? "Untitled race" : "No details added yet.");
        previewFields.get(key).textContent = label;
        if (key === "name") document.title = label + pageTitleSuffix;
    }

    function previewEdit(input) {
        const key = editableFields.get(input.name);
        if (!key) return;

        let value = input.value.trim();
        if (input.name === "Category") value = input.selectedOptions[0]?.text;
        if (input.type === "datetime-local") value = formatScheduleDate(value);
        renderPreviewField(key, value);
    }

    function updatePanels(transitioning) {
        for (const panel of panels.values()) {
            const hidden = panel.dataset.racePanel !== activeSide;
            panel.inert = transitioning || hidden;
            panel.setAttribute("aria-hidden", String(hidden));
        }
        for (const rail of rails) {
            const available = rail.dataset.workspaceOpen !== activeSide;
            rail.inert = !available;
            rail.disabled = transitioning || !available;
            rail.setAttribute("aria-hidden", String(!available));
        }
    }

    function selectSide(side, { animate = true, focus = true, updateHash = true } = {}) {
        if (side === activeSide) return;
        finishTransition?.(false);

        const leavingPanel = panels.get(activeSide);
        const enteringPanel = panels.get(side);
        const movingPanel = side === "preview" ? leavingPanel : enteringPanel;
        workspace.dispatchEvent(new CustomEvent("workspace:leaving", { bubbles: true, detail: { panel: leavingPanel } }));
        if (leavingPanel.contains(document.activeElement)) document.activeElement.blur();
        activeSide = side;
        const editing = side !== "preview";
        const shouldAnimate = animate && !reducedMotion.matches;
        if (!shouldAnimate) workspace.style.setProperty("--reveal-duration", "0ms");

        if (editing) document.documentElement.classList.add("race-editor-open");
        if (editing && leavingPanel !== preview) leavingPanel.classList.add("is-underneath");
        workspace.setAttribute("aria-busy", "true");
        updatePanels(true);
        workspace.dataset.side = side;

        if (updateHash) {
            history.replaceState(null, "", location.pathname + location.search + (editing ? "#" + enteringPanel.id : ""));
        }

        let fallback;
        function settle(restoreFocus = focus) {
            clearTimeout(fallback);
            movingPanel.removeEventListener("transitionend", onTransitionEnd);
            leavingPanel.classList.remove("is-underneath");
            finishTransition = null;
            updatePanels(false);
            workspace.removeAttribute("aria-busy");
            if (!editing) document.documentElement.classList.remove("race-editor-open");
            if (restoreFocus) {
                const target = editing ? enteringPanel.querySelector("h2") : rails.find(rail => rail.dataset.workspaceOpen === leavingPanel.dataset.racePanel);
                target.focus({ preventScroll: true });
            }
        }

        function onTransitionEnd(event) {
            if (event.target === movingPanel && event.propertyName === "clip-path") settle();
        }

        finishTransition = settle;
        if (shouldAnimate) {
            movingPanel.addEventListener("transitionend", onTransitionEnd);
            fallback = setTimeout(settle, parseFloat(getComputedStyle(movingPanel).transitionDuration) * 1000 + 100);
        } else {
            movingPanel.getBoundingClientRect();
            workspace.style.removeProperty("--reveal-duration");
            settle();
        }
    }

    form.addEventListener("input", event => previewEdit(event.target));
    form.addEventListener("change", event => previewEdit(event.target));
    form.addEventListener("account:saved", event => {
        const { race, changedFields } = event.detail;
        if (!race) return;

        for (const [name, key] of editableFields) {
            const input = form.elements.namedItem(name);
            if (changedFields.has(input)) previewEdit(input);
            else renderPreviewField(key, race[key]);
        }
        renderPreviewField("statusLabel", race.statusLabel);
    });

    workspace.dataset.side = activeSide;
    for (const rail of rails) {
        rail.hidden = false;
        rail.addEventListener("click", () => selectSide(rail.dataset.workspaceOpen));
    }
    updatePanels(false);
    workspace.classList.add("is-enhanced");
    if (workspace.dataset.openEditor === "true") {
        for (const name of editableFields.keys()) previewEdit(form.elements.namedItem(name));
    }
    const initialSide = finalize?.dataset.openFinalize === "true" ? "finalize"
        : workspace.dataset.openEditor === "true" ? "edit" : hashSide();
    selectSide(initialSide, { animate: false, focus: false, updateHash: false });

    window.addEventListener("hashchange", () => selectSide(hashSide(), { updateHash: false }));
    reducedMotion.addEventListener("change", () => {
        if (reducedMotion.matches) finishTransition?.();
    });
})();
