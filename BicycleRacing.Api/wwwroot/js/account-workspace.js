document.addEventListener("DOMContentLoaded", function () {
    const workspace = document.querySelector("[data-account-workspace]");
    if (!workspace) return;

    const shell = workspace.closest(".account-workspace-shell");
    const panels = new Map([...workspace.querySelectorAll("[data-account-panel]")]
        .map(panel => [panel.dataset.accountPanel, panel]));
    const controls = [...shell.querySelectorAll("[data-workspace-open], [data-account-open]")];
    const customizationRail = workspace.querySelector(".account-rail-customization");
    const optionsRail = workspace.querySelector(".account-rail-options");
    const profileRail = workspace.querySelector(".account-rail-profile");
    const rails = [customizationRail, optionsRail, profileRail];
    const title = shell.querySelector("[data-workspace-title]");
    const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)");
    const titles = { overview: "Your profile", customization: "Customization", options: "Options" };
    let activeSide = "overview";
    let transitioning = false;
    let pendingNavigation = null;
    let finishTransition = null;

    workspace.dataset.side = "overview";
    workspace.dataset.editor = "customization";
    // Keep every rail mounted so its contents can fade without losing their position.
    rails.forEach(rail => { rail.hidden = false; });
    workspace.classList.add("is-enhanced");

    function updateToolbarSize() {
        workspace.style.setProperty("--toolbar-offset", `${workspace.querySelector(".account-toolbar").getBoundingClientRect().height}px`);
    }
    const headerObserver = new ResizeObserver(updateToolbarSize);
    headerObserver.observe(workspace.querySelector(".account-toolbar"));
    updateToolbarSize();

    function updateRails(side) {
        for (const rail of rails) {
            const destination = rail.dataset.workspaceOpen;
            const available = destination === "overview" ? side !== "overview" : destination !== side;
            rail.inert = !available;
            rail.setAttribute("aria-hidden", String(!available));
            rail.disabled = transitioning || !available;
            if (rail.disabled) rail.setAttribute("aria-disabled", "true");
            else rail.removeAttribute("aria-disabled");
        }
    }

    function selectSide(side, { animate = true, focus = true, updateHash = true, target = null } = {}) {
        if (!panels.has(side)) return;
        if (transitioning) {
            pendingNavigation = { side, options: { animate, focus, updateHash, target } };
            return;
        }

        const previousSide = activeSide;
        if (previousSide !== side) workspace.dispatchEvent(new CustomEvent("workspace:leaving", {
            bubbles: true,
            detail: { panel: panels.get(previousSide) }
        }));
        activeSide = side;
        transitioning = true;
        workspace.setAttribute("aria-busy", "true");
        for (const panel of panels.values()) {
            if (panel.contains(document.activeElement)) document.activeElement.blur();
            panel.inert = true;
            panel.setAttribute("aria-hidden", "true");
        }
        controls.forEach(control => {
            control.setAttribute("aria-disabled", "true");
            if (control.tagName === "BUTTON") control.disabled = true;
        });
        updateRails(side);
        title.textContent = titles[side];

        if (updateHash) {
            const hash = side === "overview" ? "" : "#" + side;
            history.replaceState(null, "", location.pathname + location.search + hash);
        }

        let fallback;
        const movingLayer = panels.get(side === "overview" ? previousSide : side);
        function completeTransition() {
            if (finishTransition !== completeTransition) return;
            clearTimeout(fallback);
            movingLayer.removeEventListener("transitionend", onTransitionEnd);
            finishTransition = null;
            transitioning = false;
            workspace.removeAttribute("aria-busy");
            controls.forEach(control => {
                control.removeAttribute("aria-disabled");
                if (control.tagName === "BUTTON") control.disabled = false;
            });
            for (const [name, panel] of panels) {
                panel.inert = name !== activeSide;
                panel.setAttribute("aria-hidden", String(name !== activeSide));
            }
            updateRails(side);

            const panel = panels.get(activeSide);
            if (target && panel.contains(target)) {
                const scrollRoot = panel.querySelector(".settings-content") || panel;
                scrollRoot.scrollTop += target.getBoundingClientRect().top - scrollRoot.getBoundingClientRect().top - 16;
            }
            if (focus) {
                const heading = target?.querySelector("h2, h3") || panel.querySelector(".account-panel-title");
                heading?.setAttribute("tabindex", "-1");
                heading?.focus({ preventScroll: true });
            }
            workspace.dispatchEvent(new Event("account:revealed"));
            if (pendingNavigation) {
                const next = pendingNavigation;
                pendingNavigation = null;
                selectSide(next.side, next.options);
            }
        }

        function onTransitionEnd(event) {
            if (event.target === movingLayer && event.propertyName === "clip-path") completeTransition();
        }

        finishTransition = completeTransition;
        const shouldAnimate = animate && !reducedMotion.matches && previousSide !== side;
        if (!shouldAnimate) workspace.style.setProperty("--reveal-duration", "0ms");
        if (previousSide === "overview" && side !== "overview") {
            // Start a newly appearing profile rail underneath the correct edge button.
            // Between editors it stays visible and follows the existing sweep instead.
            profileRail.style.transition = "none";
            workspace.dataset.editor = side;
            profileRail.getBoundingClientRect();
            profileRail.style.removeProperty("transition");
        }
        workspace.getBoundingClientRect();
        movingLayer.addEventListener("transitionend", onTransitionEnd);
        // Two complementary masks expose persistent layers; the profile rail moves with the sweep.
        workspace.dataset.side = side;
        if (side !== "overview") workspace.dataset.editor = side;
        if (shouldAnimate) {
            const duration = parseFloat(getComputedStyle(movingLayer).transitionDuration) * 1000;
            fallback = setTimeout(completeTransition, duration + 100);
        } else {
            workspace.getBoundingClientRect();
            workspace.style.removeProperty("--reveal-duration");
            completeTransition();
        }
    }

    function navigateToHash(animate) {
        let hash;
        try { hash = decodeURIComponent(location.hash.slice(1)); }
        catch { hash = ""; }
        const target = hash ? document.getElementById(hash) : null;
        const panel = target?.closest("[data-account-panel]");
        const side = panel?.dataset.accountPanel || (panels.has(hash) ? hash : "overview");
        selectSide(side, { animate, focus: animate, updateHash: false, target });
    }

    controls.forEach(control => control.addEventListener("click", function (event) {
        if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
        event.preventDefault();
        if (!transitioning) selectSide(control.dataset.workspaceOpen ?? control.dataset.accountOpen);
    }));
    window.addEventListener("hashchange", () => navigateToHash(true));
    reducedMotion.addEventListener("change", () => {
        if (reducedMotion.matches) finishTransition?.();
    });
    navigateToHash(false);
});
