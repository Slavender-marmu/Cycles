document.addEventListener("DOMContentLoaded", function () {
    const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)");
    document.querySelectorAll(".settings-layout").forEach(layout => {
        const links = [...layout.querySelectorAll(".settings-nav a")];
        const sections = [...layout.querySelectorAll(".settings-section")].filter(section =>
            links.some(link => link.hash === "#" + section.id));
        if (!sections.length) return;
        const panel = layout.closest("[data-account-panel]");
        const content = panel?.querySelector(".settings-content");
        const scrollRoot = content || window;

        links.forEach(link => link.addEventListener("click", function (event) {
            if (event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
            const section = document.getElementById(new URL(link.href).hash.slice(1));
            if (!section || !layout.contains(section)) return;
            event.preventDefault();
            history.replaceState(null, "", link.hash);
            const behavior = reducedMotion.matches ? "instant" : "smooth";
            if (content) {
                content.scrollTo({
                    top: content.scrollTop + section.getBoundingClientRect().top - content.getBoundingClientRect().top - 16,
                    behavior
                });
            } else {
                section.scrollIntoView({ behavior, block: "start" });
            }
            const heading = section.querySelector("h2");
            heading.setAttribute("tabindex", "-1");
            heading.focus({ preventScroll: true });
        }));

        let scheduled = false;
        function updateActiveSection() {
            scheduled = false;
            const viewportTop = content ? content.getBoundingClientRect().top : 0;
            let active = sections[0];
            for (const section of sections) {
                if (section.getBoundingClientRect().top <= viewportTop + 100) active = section;
            }
            const scrollTop = content ? content.scrollTop : window.scrollY;
            const height = content ? content.clientHeight : window.innerHeight;
            const fullHeight = content ? content.scrollHeight : document.documentElement.scrollHeight;
            if (scrollTop > 0 && height + scrollTop >= fullHeight - 2) {
                // A section near the bottom cannot always scroll all the way to the header.
                // Preserve a visible deep link, including the old password/two-factor anchors.
                const target = document.getElementById(location.hash.slice(1));
                const linkedSection = target?.closest(".settings-section");
                active = sections.includes(linkedSection) && target.getBoundingClientRect().bottom > viewportTop
                    ? linkedSection : sections.at(-1);
            }
            links.forEach(link => {
                const selected = link.hash === "#" + active.id;
                link.classList.toggle("active", selected);
                if (selected) link.setAttribute("aria-current", "location");
                else link.removeAttribute("aria-current");
            });
        }
        scrollRoot.addEventListener("scroll", function () {
            if (!scheduled) {
                scheduled = true;
                requestAnimationFrame(updateActiveSection);
            }
        }, { passive: true });
        panel?.closest("[data-account-workspace]")?.addEventListener("account:revealed", updateActiveSection);
        updateActiveSection();
    });
});
