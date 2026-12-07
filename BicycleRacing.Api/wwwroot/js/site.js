// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

document.addEventListener("account:saved", function (event) {
    const profile = event.detail.profile;
    if (!profile) return;

    const name = profile.name || profile.displayName?.trim() || profile.username;
    document.querySelectorAll("[data-account-name]").forEach(element => { element.textContent = name; });
    document.querySelectorAll("[data-account-handle]").forEach(element => { element.textContent = "@" + profile.username; });
    document.querySelectorAll("[data-account-initial]").forEach(element => {
        element.textContent = profile.initial || name.slice(0, 1).toUpperCase();
        element.hidden = !!profile.avatarUrl;
    });
    document.querySelectorAll("[data-account-avatar]").forEach(image => {
        image.hidden = !profile.avatarUrl;
        if (profile.avatarUrl) image.src = profile.avatarUrl;
        else image.removeAttribute("src");
    });
});
