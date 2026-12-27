import { mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { homedir } from 'node:os'
import { join } from 'node:path'

const bridge = 'http://localhost:47811'
const atollDir = process.env.TIDEISLE_BRIDGE_ATOLL_DIR || join(homedir(), '.atoll')
const tokenFile = join(atollDir, 'bridge.token')
const focusUrlFile = join(atollDir, 'dsh-focus-url')
const summaries = new Map()
const ignored = new Set()
const running = new Set()
const userQuestionTool = 'ask_user_question' // dsh-pet notify-events.ts (MIT, PC2005-cloud)
const pendingFocus = { sessionId: '' }

export const name = 'tideisle-dsh-bridge'
export const inject = ['webServer']

function readToken() {
  try {
    const token = readFileSync(tokenFile, 'utf8').trim()
    return token.length >= 32 ? token : ''
  } catch { return '' }
}

function rememberOrigin(server) {
  try {
    mkdirSync(atollDir, { recursive: true })
    writeFileSync(focusUrlFile, server.getOrigin())
  } catch { /* the web server may not have finished binding yet */ }
}

function send(path, payload) {
  const token = readToken()
  if (!token) return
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

// Same DSH hook as dsh-pet: tool/call carries ask_user_question arguments as JSON text.
export function askedQuestion(event) {
  if (event?.type !== 'tool/call' || event.data?.name !== userQuestionTool) return null
  let args = event.data.arguments
  if (typeof args === 'string') {
    try { args = JSON.parse(args) } catch { return null }
  }
  const questions = args?.questions
  if (!Array.isArray(questions) || questions.length === 0) return null
  return typeof questions[0]?.question === 'string' ? questions[0].question.trim() : ''
}

export function questionNotice(session, event) {
  const question = askedQuestion(event)
  if (question === null) return null
  const header = session?.header
  if (header?.origin === 'subagent' || header?.origin === 'side') return null
  if (Number.isFinite(header?.delegationDepth) && header.delegationDepth > 0) return null
  const sessionId = String(header?.id ?? session?.id ?? '')
  if (sessionId && isAuxiliary(sessionId)) return null
  const cwd = summaries.get(sessionId)?.cwd || header?.cwd || ''
  return { hook_event_name: 'Question', notification_type: 'question', cwd, message: question, session_id: sessionId }
}

function onSessionEvent(session, event) {
  const notice = questionNotice(session, event)
  if (notice) send('/notify?src=dsh', notice)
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

  ctx.on('session/event', onSessionEvent)

  rememberOrigin(ctx.webServer)
  ctx.effect(() => ctx.webServer.register({
    kind: 'prefix',
    path: '/tideisle-focus',
    auth: 'anonymous',
    handler: async (req, res) => {
      const path = (req.url ?? '').split('?')[0]
      if (path === '/tideisle-focus/pending' && req.method === 'GET') {
        rememberOrigin(ctx.webServer)
        res.setHeader('Content-Type', 'application/json')
        res.setHeader('Cache-Control', 'no-store')
        res.end(JSON.stringify({ sessionId: pendingFocus.sessionId }))
        pendingFocus.sessionId = ''
        return
      }
      if (path === '/tideisle-focus' && req.method === 'POST') {
        if (req.headers['x-island-token'] !== readToken()) { res.statusCode = 403; res.end(); return }
        let body = ''
        for await (const chunk of req) {
          body += chunk
          if (body.length > 2048) { res.statusCode = 413; res.end(); return }
        }
        let sessionId
        try { sessionId = JSON.parse(body)?.sessionId } catch { res.statusCode = 400; res.end(); return }
        if (typeof sessionId !== 'string' || sessionId.length === 0 || sessionId.length > 200) { res.statusCode = 400; res.end(); return }
        pendingFocus.sessionId = sessionId
        res.statusCode = 204
        res.end()
        return
      }
      res.statusCode = 404
      res.end()
    },
  }), 'tideisle: focus session route')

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
