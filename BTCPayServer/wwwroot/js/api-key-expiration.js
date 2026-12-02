document.querySelectorAll('.api-key-expiration').forEach(component => {
    const preset = component.querySelector('.api-key-expiration__preset')
    const custom = component.querySelector('.api-key-expiration__custom')
    const date = component.querySelector('.api-key-expiration__date')
    const instant = component.querySelector('.api-key-expiration__instant')
    component.querySelector('.api-key-expiration__timezone').textContent =
        `(${Intl.DateTimeFormat().resolvedOptions().timeZone})`

    const update = () => {
        custom.hidden = preset.value !== 'custom'
        date.required = !custom.hidden
        instant.value = ''
        if (!custom.hidden && date.value) {
            const [year, month, day] = date.value.split('-').map(Number)
            // Construct the next local midnight, rather than adding 24 hours across DST.
            const cutoff = new Date(year, month - 1, day + 1)
            if (!Number.isNaN(cutoff.getTime()))
                instant.value = cutoff.toISOString()
        }
    }
    preset.addEventListener('change', update)
    date.addEventListener('input', update)
    component.closest('form').addEventListener('submit', update)
    document.querySelector('.api-key-authorization__back')?.addEventListener('submit', event => {
        update()
        const form = component.closest('form')
        for (const name of ['Expiration', 'CustomExpirationDate', 'CustomExpiresAt'])
            event.target.elements.namedItem(name).value = form.elements.namedItem(name).value
    })
    update()
})
