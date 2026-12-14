document.querySelectorAll("[data-race-descriptions]").forEach(descriptions => {
    const tablist = descriptions.querySelector("[data-race-tabs]");
    const tabs = Array.from(tablist.querySelectorAll("[data-race-tab]"));

    const workspace = descriptions.closest("[data-race-workspace]");
    const wheel = tablist.querySelector("[data-race-wheel]");
    const navbar = document.querySelector("body > header .navbar");
    const footer = document.querySelector("body > footer");
    const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)");
    if (!tabs.length) return;

    let selectedIndex = 0;
    let targetPosition = 0;
    let animation;
    let radius;
    let centerX;
    let centerY;
    let angleStep;
    let exitOffset;
    const buttonAngle = .08;
    const wrap = (value, length) => ((value % length) + length) % length;
    const offsetFor = (index, position) => wrap(index - position + tabs.length / 2, tabs.length) - tabs.length / 2;
    let offsets = tabs.map((_, index) => offsetFor(index, 0));

    function render() {
        tabs.forEach((tab, index) => {
            const offset = offsets[index];
            const angle = offset * angleStep + buttonAngle;
            const x = centerX - radius * Math.cos(angle);
            const y = centerY + radius * Math.sin(angle);
            const scale = 1.2 - Math.min(Math.abs(offset), 1) * .2;
            tab.style.transform = `translate(${x}px, ${y}px) translate(-50%, -50%) scale(${scale})`;
            tab.style.zIndex = String(tabs.length - Math.round(Math.abs(offset)));
        });
    }

    function updateFooterInset() {
        const footerInset = footer ? Math.max(0, window.innerHeight - footer.getBoundingClientRect().top) : 0;
        workspace.style.setProperty("--race-footer-inset", `${footerInset}px`);
    }

    function resize() {
        const navbarBottom = Math.max(0, navbar?.getBoundingClientRect().bottom ?? 0);
        workspace.style.setProperty("--toolbar-offset", `${navbarBottom}px`);
        updateFooterInset();
        const height = tablist.clientHeight;
        const width = tablist.clientWidth;
        if (!height || !width) return;
        centerY = height / 2;
        // A smaller circle still extends offscreen, with room for all four buttons.
        radius = Math.max(height * .64, height / 2 + 80);
        const edgePadding = Math.min(84, height * .18);
        angleStep = Math.asin((height / 2 - edgePadding) / radius) / (tabs.length / 2);
        // Wrapping buttons leave the viewport completely before entering again.
        exitOffset = (Math.asin((height / 2 + 60) / radius) + buttonAngle + .04) / angleStep;
        const arcWidth = radius * (1 - Math.cos(angleStep * tabs.length / 2));
        const inwardShift = width <= 575 ? 12 : Math.min(80, width * .055);
        const inset = (width <= 575 ? Math.max(62, arcWidth + 58) : Math.max(175, arcWidth + 90)) + inwardShift;
        centerX = width - inset + radius;
        wheel.style.width = wheel.style.height = `${radius * 2}px`;
        wheel.style.left = `${centerX - radius}px`;
        wheel.style.top = `${centerY - radius}px`;
        render();
    }

    function selectTab(index, immediate = false) {
        selectedIndex = index;
        tabs.forEach((tab, tabIndex) => {
            const active = tabIndex === index;
            tab.setAttribute("aria-selected", String(active));
            tab.tabIndex = active ? 0 : -1;
            document.getElementById(tab.getAttribute("aria-controls")).hidden = !active;
        });

        cancelAnimationFrame(animation);
        // Choose the shortest rotation; ties bring the topmost button down directly.
        let distance = wrap(index - targetPosition, tabs.length);
        if (distance >= tabs.length / 2) distance -= tabs.length;
        targetPosition += distance;
        const destination = targetPosition;
        const startOffsets = offsets.slice();
        const endOffsets = tabs.map((_, tabIndex) => offsetFor(tabIndex, destination));
        if (immediate || reducedMotion.matches) {
            offsets = endOffsets;
            render();
            return;
        }

        const start = performance.now();
        const duration = 650;
        function frame(now) {
            const progress = Math.min((now - start) / duration, 1);
            const eased = 1 - Math.pow(1 - progress, 3);
            offsets = startOffsets.map((from, tabIndex) => {
                const to = endOffsets[tabIndex];
                if ((to - from) * distance <= 0) return from + (to - from) * eased;

                // Take the wrapping button out of view, then bring it in from the other side.
                const direction = Math.sign(distance);
                const exit = -direction * exitOffset;
                const entry = direction * exitOffset;
                const outgoing = Math.abs(exit - from);
                const incoming = Math.abs(to - entry);
                const travel = (outgoing + incoming) * eased;
                return travel <= outgoing
                    ? from - direction * travel
                    : entry - direction * (travel - outgoing);
            });
            render();
            if (progress < 1) animation = requestAnimationFrame(frame);
        }
        animation = requestAnimationFrame(frame);
    }

    tabs.forEach((tab, index) => {
        tab.addEventListener("click", () => selectTab(index));
        tab.addEventListener("keydown", event => {
            let next;
            if (event.key === "ArrowDown" || event.key === "ArrowRight") next = (selectedIndex + 1) % tabs.length;
            else if (event.key === "ArrowUp" || event.key === "ArrowLeft") next = (selectedIndex - 1 + tabs.length) % tabs.length;
            else if (event.key === "Home") next = 0;
            else if (event.key === "End") next = tabs.length - 1;
            else return;
            event.preventDefault();
            selectTab(next);
            tabs[next].focus({ preventScroll: true });
        });
    });

    tablist.hidden = false;
    resize();
    selectTab(0, true);
    window.addEventListener("resize", resize);
    window.addEventListener("scroll", updateFooterInset, { passive: true });
    const observer = new ResizeObserver(resize);
    if (navbar) observer.observe(navbar);
    if (footer) observer.observe(footer);
    observer.observe(workspace);
    reducedMotion.addEventListener("change", () => selectTab(selectedIndex, true));
});
