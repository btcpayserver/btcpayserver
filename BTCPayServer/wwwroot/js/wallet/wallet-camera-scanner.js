window.addEventListener("load", () => {
    let outputIndex = null;
    initCameraScanningApp("Scan address or payment link", data => {
        const bip21 = data.match(/bitcoin:(\w+)(?:\?(.*))?/i)
        if (bip21 && outputIndex == null) {
            document.getElementById("BIP21").value = data;
            document.getElementById("SendForm").submit();
        } else if (bip21 && bip21.length >= 2) {
            // BIP 321: query keys are case-insensitive. A URI with a req-
            // parameter we do not implement is invalid as a whole, and so
            // is one that repeats a singleton key (amount/label/message/
            // pop/payout) in any casing: filling in one of two amounts
            // would be guessing, and two payout values name two different
            // payouts, matching the server parser where payout is also a
            // singleton. Reject before touching the row, so the previous
            // destination and amount stay in place. Reject those with a
            // visible message instead of silently keeping the previous
            // destination and amount.
            // Unknown keys, repeats included, do not block the scan.
            // The fragment is not part of the query (the server parser
            // separates it too), so req- text after '#' must not reject
            // the scan.
            const query = bip21.length === 3 && bip21[2] ? bip21[2].split('#')[0] : '';
            const params = query
                ? [...new URLSearchParams(query)].map(([k, v]) => [k.toLowerCase(), v])
                : [];
            const singletons = ['amount', 'label', 'message', 'pop', 'payout'];
            const seen = new Set();
            let invalid = false;
            for (const [k] of params) {
                if (k.startsWith('req-') || (singletons.includes(k) && seen.has(k))) {
                    invalid = true;
                    break;
                }
                seen.add(k);
            }
            if (invalid) {
                showInvalidPaymentLinkMessage();
                return;
            }
            document.getElementById('invalidPaymentLinkMessage')?.remove();
            document.querySelector(`[name="Outputs[${outputIndex}].DestinationAddress"]`).value = bip21[1];
            const amount = params.find(([k]) => k === 'amount');
            if (amount) {
                const amountInput = document.querySelector(`[name="Outputs[${outputIndex}].Amount"]`);
                amountInput.value = amount[1];
                // WalletSend.js recalculates the fiat value on 'input';
                // setting .value alone would leave the old fiat amount.
                amountInput.dispatchEvent(new Event('input', { bubbles: true }));
            }
        } else {
            document.getElementById('invalidPaymentLinkMessage')?.remove();
            document.querySelector(`[name="Outputs[${outputIndex}].DestinationAddress"]`).value = data;
        }
    }, 'scanModal');

    function showInvalidPaymentLinkMessage() {
        document.getElementById('invalidPaymentLinkMessage')?.remove();
        const bip21Input = document.getElementById('BIP21');
        const message = bip21Input?.dataset.invalidLinkMessage
            || 'The provided BIP21 payment URI was malformed';
        const alert = document.createElement('div');
        alert.id = 'invalidPaymentLinkMessage';
        alert.className = 'alert alert-danger alert-dismissible fade show';
        alert.setAttribute('role', 'alert');
        alert.textContent = message;
        const close = document.createElement('button');
        close.type = 'button';
        close.className = 'btn-close';
        close.setAttribute('data-bs-dismiss', 'alert');
        close.setAttribute('aria-label', bip21Input?.dataset.closeLabel || 'Close');
        alert.appendChild(close);
        const form = document.getElementById('SendForm');
        if (form) {
            form.parentNode.insertBefore(alert, form);
        } else {
            document.body.prepend(alert);
        }
        alert.scrollIntoView({ block: 'center' });
    }

    const $scanModal = document.getElementById('scanModal');
    $scanModal.addEventListener('show.bs.modal', e => {
        const { index } = e.relatedTarget.dataset;
        outputIndex = index ? index : null;
    });
    $scanModal.addEventListener('hide.bs.modal', e => {
        outputIndex = null;
    });
});
