$(function () {
    const workspaceSelector = "[data-account-workspace], [data-race-workspace]";
    const trackedForms = new Map();
    const savedPanels = new Set();

    function editableFields(form) {
        return [...form.elements].filter(field => field.name
            && !["hidden", "submit", "button", "reset"].includes(field.type)
            && field.matches("input, textarea, select"));
    }

    function fieldValue(field) {
        if (field.type === "file") return JSON.stringify([...field.files].map(file => [file.name, file.size, file.lastModified, file.type]));
        if (field.type === "checkbox" || field.type === "radio") return field.checked;
        if (field.multiple) return JSON.stringify([...field.selectedOptions].map(option => option.value));
        return field.value;
    }

    function snapshot(form) {
        return new Map(editableFields(form).map(field => [field, fieldValue(field)]));
    }

    function updateSaveState(panel) {
        if (!panel) return;
        const badge = panel.querySelector("[data-save-state]");
        if (!badge) return;
        const dirty = [...trackedForms.values()].some(state => state.panel === panel
            && [...state.baseline].some(([field, value]) => fieldValue(field) !== value));
        const status = dirty ? "unsaved" : savedPanels.has(panel) ? "saved" : "";
        if (badge.dataset.state === status) return;
        if (status) badge.dataset.state = status;
        else badge.removeAttribute("data-state");
        badge.textContent = status;
    }

    document.addEventListener("workspace:leaving", event => {
        savedPanels.delete(event.detail.panel);
        updateSaveState(event.detail.panel);
    });

    $("form[data-account-form]").each(function () {
        const form = $(this);
        const validator = form.validate();
        const button = form.find(":submit");
        const summary = form.find('[data-form-error], [data-valmsg-for="Signup"]');
        const status = form.find("[data-form-status]");
        const buttonText = button.text();
        let submitting = false;
        const workspace = this.closest(workspaceSelector);
        const panel = this.closest("[data-account-panel], [data-race-panel]");
        if (panel?.querySelector("[data-save-state]")) {
            trackedForms.set(this, { panel, baseline: snapshot(this) });
            // Run after upload previews update their paired file/remove controls.
            this.addEventListener("input", () => queueMicrotask(() => updateSaveState(panel)));
            this.addEventListener("change", () => queueMicrotask(() => updateSaveState(panel)));
            this.addEventListener("reset", () => queueMicrotask(() => updateSaveState(panel)));
        }

        // Validate changed fields on blur, including fields that were cleared.
        const focusValues = new WeakMap();
        form.on("focusin", "input:not([type='hidden']), textarea", function () {
            focusValues.set(this, this.value);
        });
        validator.settings.onkeyup = false;
        validator.settings.onfocusout = function (element) {
            if (element.value !== focusValues.get(element) || this.invalid[element.name]) {
                this.element(element);
            }
        };

        form.find("[data-remote-validation]").each(function () {
            const element = this;
            const data = {
                field: element.name,
                __RequestVerificationToken: () => form.find('[name="__RequestVerificationToken"]').val()
            };
            const compareField = element.dataset.compareField;
            if (compareField) {
                data[compareField] = () => form.find(`[name="${compareField}"]`).val();
            }

            $(element).rules("add", {
                remote: {
                    url: form.data("validation-url"),
                    type: "POST",
                    data,
                    error: function (_xhr, status) {
                        if (status === "abort") return;
                        $(element).removeData("previousValue");
                        validator.invalid[element.name] = true;
                        validator.showErrors({ [element.name]: "Couldn't validate this field. Please try again." });
                        validator.stopRequest(element, false);
                    }
                }
            });
        });

        validator.settings.submitHandler = function () {
            if (submitting) return false;
            submitting = true;
            summary.empty();
            status.empty();
            button.prop("disabled", true).text("Saving…");
            form.attr("aria-busy", "true");

            const multipart = form.attr("enctype") === "multipart/form-data";
            const submittedValues = snapshot(form[0]);

            $.ajax({
                url: form.attr("action"),
                type: "POST",
                data: multipart ? new FormData(form[0]) : form.serialize(),
                processData: !multipart,
                contentType: multipart ? false : "application/x-www-form-urlencoded; charset=UTF-8",
                dataType: "json"
            }).done(function (response) {
                if (response.redirectUrl) {
                    window.location.assign(response.redirectUrl);
                    return;
                }
                status.text(response.message);
                const changedFields = new Set([...submittedValues]
                    .filter(([field, value]) => fieldValue(field) !== value).map(([field]) => field));
                if (form.is("[data-clear-on-save]")) {
                    // Preserve anything typed while this request was in flight.
                    for (const field of submittedValues.keys()) {
                        if (!changedFields.has(field)) field.value = field.defaultValue;
                    }
                    validator.resetForm();
                    form.find("input").removeData("previousValue");
                }
                form[0].dispatchEvent(new CustomEvent("account:saved", {
                    bubbles: true, detail: { ...response, changedFields }
                }));
                const tracked = trackedForms.get(form[0]);
                if (tracked) {
                    for (const [field, value] of submittedValues) {
                        // Uploaded files and removal switches are cleared after a successful save.
                        const baseline = field.type === "file" ? "[]"
                            : field.hasAttribute("data-profile-remove") ? false
                            : form.is("[data-clear-on-save]") ? field.defaultValue : value;
                        tracked.baseline.set(field, baseline);
                    }
                    // A save that finishes after leaving the tab must not restore its dismissed badge.
                    if (workspace.dataset.side === (panel.dataset.accountPanel ?? panel.dataset.racePanel)) savedPanels.add(panel);
                    updateSaveState(panel);
                }
            }).fail(function (xhr) {
                if (xhr.status === 422 && xhr.responseJSON?.errors) {
                    const fieldErrors = {};
                    for (const [name, messages] of Object.entries(xhr.responseJSON.errors)) {
                        if (!form.find(`[name="${name}"]`).length) {
                            summary.text(messages.join(" "));
                        } else {
                            // jQuery validation renders messages as HTML; encode server-provided text.
                            fieldErrors[name] = $("<div>").text(messages.join(" ")).html();
                            validator.invalid[name] = true;
                        }
                    }
                    validator.showErrors(fieldErrors);
                    if (!form[0].closest("[inert]")) validator.focusInvalid();
                } else {
                    summary.text(xhr.status === 413 ? "The selected images are too large. Choose images up to 4 MB each." : "Couldn't save your changes. Please try again.");
                }
            }).always(function () {
                submitting = false;
                button.prop("disabled", false).text(buttonText);
                form.removeAttr("aria-busy");
            });
            return false;
        };
    });
});
