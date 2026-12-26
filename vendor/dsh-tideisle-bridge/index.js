import { readFileSync } from 'node:fs'
import { homedir } from 'node:os'
import { join } from 'node:path'

const bridge = 'http://localhost:47811'
const tokenFile = join(homedir(), '.atoll', 'bridge.token')
const summaries = new Map()
const ignored = new Set()
const running = new Set()

export const name = 'tideisle-dsh-bridge'

function send(path, payload) {
  let token
  try { token = readFileSync(tokenFile, 'utf8').trim() } catch { return }
  if (token.length < 32) return
  const controller = new AbortController()
  const timer = setTimeout(() => controller.abort(), 1500)
  timer.unref?.()
  fetch(bridge + path, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'X-Island-Token': token },
    body: JSON.stringify(payload),
    signal: controller.signal,
  }).catch(() => {}).finally(() => clearTimeout(timer))
}

function isAuxiliary(sessionId) {
  if (ignored.has(sessionId)) return true
  const s = summaries.get(sessionId)
  if (s?.origin === 'subagent' || s?.origin === 'side') {
    ignored.add(sessionId)
    return true
  }
  return false
}

export function apply(ctx) {
  summaries.clear()
  ignored.clear()
  running.clear()

  ctx.on('api-session/added', summary => {
    if (!summary?.sessionId) return
    summaries.set(summary.sessionId, summary)
    if (summary.origin === 'subagent' || summary.origin === 'side') ignored.add(summary.sessionId)
  })

  ctx.on('api-session/removed', sessionId => {
    summaries.delete(sessionId)
    ignored.delete(sessionId)
    running.delete(sessionId)
  })

  ctx.on('subagent/start', info => {
    if (info?.id) ignored.add(info.id)
  })

  ctx.on('api-session/status', (sessionId, isRunning) => {
    if (!sessionId || isAuxiliary(sessionId)) return
    if (isRunning) {
      const wasIdle = running.size === 0
      running.add(sessionId)
      if (wasIdle) send('/activity?src=dsh', { hook_event_name: 'working' })
      return
    }
    running.delete(sessionId)
    if (running.size > 0) return
    const cwd = summaries.get(sessionId)?.cwd || ''
    send('/notify?src=dsh', { hook_event_name: 'Stop', cwd })
  })
}
