document.addEventListener("DOMContentLoaded", function () {
    const workspace = document.querySelector("[data-account-workspace]");
    if (!workspace) return;
    const uploads = new Map();

    function setImage(image, url) {
        image.hidden = !url;
        if (url) image.src = url;
        else image.removeAttribute("src");
    }

    workspace.querySelectorAll("[data-profile-upload]").forEach(input => {
        const kind = input.dataset.profileUpload;
        const preview = workspace.querySelector(`[data-image-preview="${kind}"]`);
        const placeholder = workspace.querySelector(`[data-image-placeholder="${kind}"]`);
        const remove = workspace.querySelector(`[data-profile-remove="${kind}"]`);
        const state = { input, preview, placeholder, remove, savedUrl: preview.getAttribute("src"), objectUrl: null };
        uploads.set(kind, state);

        function updatePreview() {
            if (state.objectUrl) URL.revokeObjectURL(state.objectUrl);
            state.objectUrl = null;
            const file = input.files[0];
            if (file && file.size <= 4 * 1024 * 1024 && ["image/png", "image/jpeg", "image/webp"].includes(file.type)) {
                state.objectUrl = URL.createObjectURL(file);
            }
            const url = remove.checked ? null : (state.objectUrl || state.savedUrl);
            setImage(preview, url);
            if (placeholder) placeholder.hidden = !!url;
        }
        input.addEventListener("change", () => {
            if (input.files.length) remove.checked = false;
            updatePreview();
        });
        remove.addEventListener("change", () => {
            if (remove.checked) input.value = "";
            updatePreview();
        });
    });

    workspace.addEventListener("account:saved", event => {
        const profile = event.detail.profile;
        if (!profile) return;
        const name = profile.name || profile.displayName?.trim() || profile.username;
        workspace.querySelector("[data-profile-name]").textContent = name;
        workspace.querySelector("[data-profile-handle]").textContent = "@" + profile.username;
        workspace.querySelector("[data-profile-initial]").textContent = profile.initial || name.slice(0, 1).toUpperCase();
        const bio = workspace.querySelector("[data-profile-bio]");
        bio.textContent = profile.bio?.trim() ? profile.bio : "Add a bio to tell people a little about yourself.";
        bio.classList.toggle("is-empty", !profile.bio?.trim());

        for (const [kind, state] of uploads) {
            const url = kind === "avatar" ? profile.avatarUrl : profile.bannerUrl;
            setImage(workspace.querySelector(`[data-profile-image="${kind}"]`), url);
            state.savedUrl = url;
            if (kind === "avatar") workspace.querySelector("[data-profile-initial]").hidden = !!url;
            // Saving Options must not clear a draft image selection in Customization.
            if (!event.target.classList.contains("customization-form")) continue;
            if (state.objectUrl) URL.revokeObjectURL(state.objectUrl);
            state.objectUrl = null;
            state.input.value = "";
            state.remove.checked = false;
            setImage(state.preview, url);
            if (state.placeholder) {
                state.placeholder.hidden = !!url;
                state.placeholder.textContent = profile.initial || name.slice(0, 1).toUpperCase();
            }
        }
    });

    window.addEventListener("pagehide", () => {
        for (const state of uploads.values()) {
            if (state.objectUrl) URL.revokeObjectURL(state.objectUrl);
        }
    });
});
