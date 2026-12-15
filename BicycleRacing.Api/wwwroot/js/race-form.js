document.querySelectorAll("[data-race-banner-upload]").forEach(input => {
    const form = input.closest("form");
    const preview = form.querySelector("[data-race-banner-preview]");
    const image = preview.querySelector("img");
    const raceBanner = form.closest("[data-race-workspace]")?.querySelector("[data-race-preview-banner]");
    let savedUrl = image.getAttribute("src");
    let objectUrl;

    function releaseObjectUrl() {
        if (objectUrl) URL.revokeObjectURL(objectUrl);
        objectUrl = null;
    }

    function renderPreview(url) {
        for (const target of [image, raceBanner]) {
            if (!target) continue;
            if (url) target.src = url;
            else target.removeAttribute("src");
        }
        preview.hidden = !url;
        if (raceBanner) raceBanner.hidden = !url;
    }

    function updatePreview() {
        releaseObjectUrl();
        const file = input.files[0];
        if (file && file.size <= 4 * 1024 * 1024 && ["image/png", "image/jpeg", "image/webp"].includes(file.type)) {
            objectUrl = URL.createObjectURL(file);
        }
        renderPreview(objectUrl || savedUrl);
    }

    input.addEventListener("change", updatePreview);
    form.addEventListener("account:saved", event => {
        if (!event.detail.race) return;
        savedUrl = event.detail.race.bannerUrl;
        if (!event.detail.changedFields.has(input)) input.value = "";
        updatePreview();
    });
    image.addEventListener("error", () => {
        const fallbackUrl = objectUrl ? savedUrl : null;
        releaseObjectUrl();
        renderPreview(fallbackUrl);
    });
    window.addEventListener("pagehide", event => {
        if (!event.persisted) releaseObjectUrl();
    });
});
