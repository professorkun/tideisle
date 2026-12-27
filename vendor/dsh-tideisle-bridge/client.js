// Client half: after TideIsle clicks a DSH question notice, ask the Host which
// session to reveal and open it through DSH's own Workspace navigation.
window.__ModuleLoader__.load({
  id: 'tideisle-dsh-bridge',
  factory() {
    return {
      apply(ctx) {
        let disposed = false
        let polling = false
        const poll = async () => {
          if (disposed || polling) return
          polling = true
          try {
            const response = await fetch('/tideisle-focus/pending', { cache: 'no-store' })
            if (!response.ok) return
            const { sessionId } = await response.json()
            if (!sessionId || disposed) return
            try { ctx.get('uiWorkspace')?.openSession?.(sessionId) } catch { /* session may be gone */ }
            window.focus()
          } catch { /* DSH may be reconnecting */ } finally {
            polling = false
          }
        }
        const timer = setInterval(poll, 800)
        ctx.effect(() => () => { disposed = true; clearInterval(timer) }, 'tideisle: focus poll')
      },
    }
  },
})
