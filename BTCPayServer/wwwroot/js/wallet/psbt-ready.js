document.addEventListener("DOMContentLoaded", () => {
    const form = document.querySelector(".wallet-psbt__actions");
    if (!form) return;

    const warnBeforeLeaving = event => {
        event.preventDefault();
        event.returnValue = "";
    };
    const enableWarning = () => window.addEventListener("beforeunload", warnBeforeLeaving);
    const disableWarning = () => window.removeEventListener("beforeunload", warnBeforeLeaving);
    enableWarning();
    window.addEventListener("pageshow", enableWarning);

    document.querySelector(".wallet-psbt__navigation").addEventListener("click", event => {
        const link = event.target.closest("a");
        if (!link || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
        if (!window.confirm(form.dataset.leaveMessage)) {
            event.preventDefault();
            return;
        }
        disableWarning();
    });

    form.addEventListener("submit", event => {
        if (!event.defaultPrevented) disableWarning();
    });
});
