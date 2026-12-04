function confirmCopy(el, message) {
    if (el.dataset.clipboardConfirming) return;
    const hasIcon = !!el.innerHTML.match('icon-actions-copy')
    const confirmMessage = document.createElement('span');
    confirmMessage.className = 'text-success';
    confirmMessage.textContent = message;
    if (hasIcon) {
        el.innerHTML = el.innerHTML.replace('#actions-copy', '#checkmark');
    } else {
        const { width, height } = el.getBoundingClientRect();
        el.dataset.clipboardInitial = el.innerHTML;
        el.style.minWidth = width + 'px';
        el.style.minHeight = height + 'px';
        el.textContent = '';
        el.appendChild(confirmMessage);
    }
    el.dataset.clipboardConfirming = 'true';
    if (el.dataset.clipboardHandler) {
        clearTimeout(parseInt(el.dataset.clipboardHandler));
    }
    const timeoutId = setTimeout(function () {
        if (hasIcon) {
            el.innerHTML = el.innerHTML.replace('#checkmark', '#actions-copy');
        } else if (el.dataset.clipboardInitial) {
            el.innerHTML = el.dataset.clipboardInitial;
        }
        delete el.dataset.clipboardConfirming;
        el.dataset.clipboardHandler = null;
    }, 2500);
    el.dataset.clipboardHandler = timeoutId.toString();
}

window.copyToClipboard = async function (e, data) {
    e.preventDefault();
    const item = e.target.closest('[data-clipboard]') || e.target.closest('[data-clipboard-target]') || e.target;
    const modal = item.closest('.modal.show');
    const confirm = item.dataset.clipboardConfirmElement
        ? document.querySelector(item.dataset.clipboardConfirmElement) || item
        : item.querySelector('[data-clipboard-confirm]') || item;
    const message = confirm.getAttribute('data-clipboard-confirm') || 'Copied';
    // Check compatibility and permissions:
    // https://web.dev/async-clipboard/#security-and-permissions
    let hasPermission = true;
    if (navigator.clipboard && navigator.permissions) {
        try {
            const permissionStatus = await navigator.permissions.query({ name: 'clipboard-write', allowWithoutGesture: false });
            hasPermission = permissionStatus.state === 'granted';
        } catch (err) {}
    }
    if (navigator.clipboard && hasPermission) {
        await navigator.clipboard.writeText(data);
        confirmCopy(confirm, message);
    } else {
        const copyEl = document.createElement('textarea');
        copyEl.style.position = 'absolute';
        copyEl.style.opacity = '0';
        copyEl.value = data;
        (modal || document.body).appendChild(copyEl);
        copyEl.select();
        const copied = document.execCommand('copy');
        copyEl.remove();
        if (copied) {
            confirmCopy(confirm, message);
        }
    }
    if (!modal) {
        item.blur();
    } else if (modal.classList.contains('show') && !modal.contains(document.activeElement)) {
        item.focus({ preventScroll: true });
    }
}

window.copyUrlToClipboard = function (e) {
    window.copyToClipboard(e, window.location)
}

document.addEventListener("DOMContentLoaded", function () {
    delegate('click', '[data-clipboard]', function (e) {
        const target = e.target.closest('[data-clipboard]');
        const data = target.getAttribute('data-clipboard') ||  target.innerText || target.value;
        window.copyToClipboard(e, data)
    })
    delegate('click', '[data-clipboard-target]', function (e) {
        const selector = e.target.closest('[data-clipboard-target]').getAttribute('data-clipboard-target');
        const target = document.querySelector(selector)
        const data = target.innerText || target.value;
        window.copyToClipboard(e, data)
    })
})
