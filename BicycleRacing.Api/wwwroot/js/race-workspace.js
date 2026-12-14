(() => {
    const workspace = document.querySelector("[data-race-workspace]");
    const preview = workspace.querySelector('[data-race-panel="preview"]');
    const editor = workspace.querySelector('[data-race-panel="edit"]');
    const rails = [...workspace.querySelectorAll("[data-workspace-open]")];
    const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)");
    const editorHash = "#" + editor.id;
    const pageTitleSuffix = document.title.slice(preview.querySelector('[data-race-field="name"]').textContent.length);
    let activeSide = "preview";
    let finishTransition;

    function updatePanels(transitioning) {
        for (const panel of [preview, editor]) {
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

        const leavingPanel = activeSide === "edit" ? editor : preview;
        workspace.dispatchEvent(new CustomEvent("workspace:leaving", { bubbles: true, detail: { panel: leavingPanel } }));
        if (leavingPanel.contains(document.activeElement)) document.activeElement.blur();
        activeSide = side;
        const editing = side === "edit";
        const shouldAnimate = animate && !reducedMotion.matches;
        if (!shouldAnimate) workspace.style.setProperty("--reveal-duration", "0ms");

        if (editing) document.documentElement.classList.add("race-editor-open");
        workspace.setAttribute("aria-busy", "true");
        updatePanels(true);
        workspace.dataset.side = side;

        if (updateHash && (editing || location.hash === editorHash)) {
            history.replaceState(null, "", location.pathname + location.search + (editing ? editorHash : ""));
        }

        let fallback;
        function settle(restoreFocus = focus) {
            clearTimeout(fallback);
            editor.removeEventListener("transitionend", onTransitionEnd);
            finishTransition = null;
            updatePanels(false);
            workspace.removeAttribute("aria-busy");
            if (!editing) document.documentElement.classList.remove("race-editor-open");
            if (restoreFocus) {
                const target = editing ? editor.querySelector("h2") : rails.find(rail => rail.dataset.workspaceOpen === "edit");
                target.focus({ preventScroll: true });
            }
        }

        function onTransitionEnd(event) {
            if (event.target === editor && event.propertyName === "clip-path") settle();
        }

        finishTransition = settle;
        if (shouldAnimate) {
            editor.addEventListener("transitionend", onTransitionEnd);
            fallback = setTimeout(settle, parseFloat(getComputedStyle(editor).transitionDuration) * 1000 + 100);
        } else {
            editor.getBoundingClientRect();
            workspace.style.removeProperty("--reveal-duration");
            settle();
        }
    }

    workspace.addEventListener("account:saved", event => {
        const race = event.detail.race;
        if (!race) return;

        for (const field of preview.querySelectorAll("[data-race-field]")) {
            field.textContent = race[field.dataset.raceField] || "No details added yet.";
        }
        const banner = preview.querySelector("[data-race-preview-banner]");
        banner.hidden = !race.bannerUrl;
        if (race.bannerUrl) banner.src = race.bannerUrl;
        else banner.removeAttribute("src");
        document.title = race.name + pageTitleSuffix;
    });

    workspace.dataset.side = activeSide;
    for (const rail of rails) {
        rail.hidden = false;
        rail.addEventListener("click", () => selectSide(rail.dataset.workspaceOpen));
    }
    updatePanels(false);
    workspace.classList.add("is-enhanced");
    if (location.hash === editorHash || workspace.dataset.openEditor === "true") {
        selectSide("edit", { animate: false, focus: false, updateHash: false });
    }

    window.addEventListener("hashchange", () =>
        selectSide(location.hash === editorHash ? "edit" : "preview", { updateHash: false }));
    reducedMotion.addEventListener("change", () => {
        if (reducedMotion.matches) finishTransition?.();
    });
})();
