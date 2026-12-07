document.querySelectorAll("[data-race-banner-upload]").forEach(input => {
    const preview = input.closest("form").querySelector("[data-race-banner-preview]");
    const image = preview.querySelector("img");
    let objectUrl;

    function clearPreview() {
        if (objectUrl) URL.revokeObjectURL(objectUrl);
        objectUrl = null;
        image.removeAttribute("src");
        preview.hidden = true;
    }

    input.addEventListener("change", () => {
        clearPreview();
        const file = input.files[0];
        if (!file || file.size > 4 * 1024 * 1024 || !["image/png", "image/jpeg", "image/webp"].includes(file.type)) return;
        objectUrl = URL.createObjectURL(file);
        image.src = objectUrl;
        image.style.cssText = "width:100%;aspect-ratio:3/1;object-fit:cover";
        preview.hidden = false;
    });
    image.addEventListener("error", clearPreview);
    window.addEventListener("pagehide", clearPreview);
});
