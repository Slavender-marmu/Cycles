document.querySelectorAll("[data-race-banner-upload]").forEach(input => {
    const form = input.closest("form");
    const preview = form.querySelector("[data-race-banner-preview]");
    const image = preview.querySelector("img");
    let savedUrl = image.getAttribute("src");
    let objectUrl;

    function releaseObjectUrl() {
        if (objectUrl) URL.revokeObjectURL(objectUrl);
        objectUrl = null;
    }

    function updatePreview() {
        releaseObjectUrl();
        const file = input.files[0];
        if (file && file.size <= 4 * 1024 * 1024 && ["image/png", "image/jpeg", "image/webp"].includes(file.type)) {
            objectUrl = URL.createObjectURL(file);
        }
        const url = objectUrl || savedUrl;
        if (url) image.src = url;
        else image.removeAttribute("src");
        preview.hidden = !url;
    }

    input.addEventListener("change", updatePreview);
    form.addEventListener("account:saved", event => {
        if (!event.detail.race) return;
        savedUrl = event.detail.race.bannerUrl;
        if (!event.detail.changedFields.has(input)) input.value = "";
        updatePreview();
    });
    image.addEventListener("error", () => {
        releaseObjectUrl();
        image.removeAttribute("src");
        preview.hidden = true;
    });
    window.addEventListener("pagehide", event => {
        if (!event.persisted) releaseObjectUrl();
    });
});
