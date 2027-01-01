window.addEventListener("load", () => {
    let outputIndex = null;
    initCameraScanningApp("Scan address or payment link", data => {
        const bip21 = data.match(/bitcoin:(\w+)(?:\?(.*))?/i)
        if (bip21 && outputIndex == null) {
            document.getElementById("BIP21").value = data;
            document.getElementById("SendForm").submit();
        } else if (bip21 && bip21.length >= 2) {
            // BIP 321: query keys are case-insensitive, and a URI with a
            // req- parameter we do not implement is invalid as a whole.
            const params = bip21.length === 3 && bip21[2]
                ? [...new URLSearchParams(bip21[2])].map(([k, v]) => [k.toLowerCase(), v])
                : [];
            if (!params.some(([k]) => k.startsWith('req-'))) {
                document.querySelector(`[name="Outputs[${outputIndex}].DestinationAddress"]`).value = bip21[1];
                const amount = params.find(([k]) => k === 'amount');
                if (amount) {
                    document.querySelector(`[name="Outputs[${outputIndex}].Amount"]`).value = amount[1];
                }
            }
        } else {
            document.querySelector(`[name="Outputs[${outputIndex}].DestinationAddress"]`).value = data;
        }
    }, 'scanModal');
    const $scanModal = document.getElementById('scanModal');
    $scanModal.addEventListener('show.bs.modal', e => {
        const { index } = e.relatedTarget.dataset;
        outputIndex = index ? index : null;
    });
    $scanModal.addEventListener('hide.bs.modal', e => {
        outputIndex = null;
    });
});
