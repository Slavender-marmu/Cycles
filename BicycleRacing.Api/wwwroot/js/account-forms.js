$(function () {
    $("form[data-account-form]").each(function () {
        const form = $(this);
        const validator = form.validate();
        const button = form.find(":submit");
        const summary = form.find('[data-form-error], [data-valmsg-for="Signup"]');
        const status = form.find("[data-form-status]");
        const buttonText = button.text();
        let submitting = false;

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
                if (response.username) $("[data-account-greeting]").text(`Hello ${response.username}!`);
                form[0].dispatchEvent(new CustomEvent("account:saved", { bubbles: true, detail: response }));
                if (form.is("[data-clear-on-save]")) {
                    form[0].reset();
                    validator.resetForm();
                    form.find("input").removeData("previousValue");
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
