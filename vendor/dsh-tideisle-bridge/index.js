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
const finished = new Set()
const tasks = new Map()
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

function clip(value, max = 120) {
  const text = String(value ?? '').replace(/\s+/g, ' ').trim()
  return text.length > max ? text.slice(0, max - 1) + '…' : text
}

function baseName(value) {
  return String(value ?? '').replace(/[\\/]+$/, '').split(/[\\/]/).pop() || ''
}

function parseArgs(raw) {
  if (typeof raw === 'string') {
    try { return JSON.parse(raw) } catch { return {} }
  }
  return raw && typeof raw === 'object' ? raw : {}
}

function patchTarget(input) {
  const match = String(input ?? '').match(/^\*\*\* (?:Update|Add|Delete) File: (.+)$/m)
  return match ? baseName(match[1]) : ''
}

// Human-readable, deliberately short step for the local task page. Raw commands stay in DSH.
export function toolStep(name, rawArgs) {
  const args = parseArgs(rawArgs)
  switch (name) {
    case 'pwsh':
    case 'bash':
    case 'shell':
      return { kind: 'command', detail: clip(args.description, 80) }
    case 'read':
    case 'read_image':
      return { kind: 'read', detail: clip(baseName(args.file_path), 60) }
    case 'write':
    case 'edit':
      return { kind: 'edit', detail: clip(baseName(args.file_path), 60) }
    case 'apply_patch':
      return { kind: 'edit', detail: clip(patchTarget(args.input), 60) }
    case 'grep':
    case 'glob':
      return { kind: 'search', detail: clip(args.pattern ?? args.query ?? args.path, 60) }
    case 'web_search': {
      const query = Array.isArray(args.queries) ? args.queries[0] : args.query
      return { kind: 'web', detail: clip(query, 60) }
    }
    case 'web_fetch': {
      let host = ''
      try { host = new URL(String(args.url ?? '')).host } catch { /* keep the label only */ }
      return { kind: 'web', detail: clip(host, 60) }
    }
    case 'skill':
      return { kind: 'skill', detail: clip(args.name, 60) }
    case 'todo_write':
      return { kind: 'todo', detail: '' }
    case 'ask_user_question':
      return { kind: 'waiting', detail: clip(args.questions?.[0]?.question, 80) }
    default:
      return { kind: 'tool', detail: clip(name, 40) }
  }
}

export function cleanTodos(value) {
  if (!Array.isArray(value)) return []
  const allowed = new Set(['pending', 'in_progress', 'completed'])
  return value.filter(item => item && typeof item.content === 'string' && item.content.trim()).slice(0, 30).map(item => ({
    content: clip(item.content, 160),
    status: allowed.has(item.status) ? item.status : 'pending',
  }))
}

function ensureTask(id, cwd = '', title = '') {
  let task = tasks.get(id)
  if (!task) {
    task = { id, cwd: '', title: '', active: false, startedAt: 0, phase: 'thinking', stepKind: 'thinking', stepDetail: '', todos: [], tools: new Map() }
    tasks.set(id, task)
  }
  if (!task.cwd && cwd) task.cwd = cwd
  if (!task.title && title) task.title = clip(title, 120)
  return task
}

function startTask(id, cwd = '', title = '') {
  const task = ensureTask(id, cwd, title)
  if (task.active) return task
  task.active = true
  task.startedAt = Date.now()
  task.phase = 'thinking'
  task.stepKind = 'thinking'
  task.stepDetail = ''
  task.todos = []
  task.tools.clear()
  const wasIdle = running.size === 0
  running.add(id)
  if (wasIdle) send('/activity?src=dsh', { hook_event_name: 'working' })
  return task
}

function snapshotOf(task) {
  return {
    hook_event_name: 'Progress',
    session_id: task.id,
    cwd: task.cwd || '',
    title: task.title || '',
    state: task.active ? task.phase : 'idle',
    step_kind: task.active ? task.stepKind : 'idle',
    step_detail: task.active ? task.stepDetail : '',
    started_at: task.startedAt || Date.now(),
    todos: task.active ? task.todos : [],
  }
}

function publishTask(task) {
  send('/tasks?src=dsh', snapshotOf(task))
}

function syncToolStep(task) {
  const activeTools = [...task.tools.values()]
  const current = activeTools[activeTools.length - 1]
  if (!current) {
    task.phase = 'thinking'
    task.stepKind = 'thinking'
    task.stepDetail = ''
    return
  }
  task.phase = current.kind === 'waiting' ? 'waiting' : 'tool'
  task.stepKind = current.kind
  task.stepDetail = current.detail
}

function markIdle(task) {
  if (!task?.active) return false
  task.active = false
  task.phase = 'idle'
  task.stepKind = 'idle'
  task.stepDetail = ''
  task.tools.clear()
  publishTask(task)
  return true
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

export function approvalNotice(session, event) {
  if (event?.type !== 'approval/asked') return null
  const header = session?.header
  if (header?.origin === 'subagent' || header?.origin === 'side') return null
  if (Number.isFinite(header?.delegationDepth) && header.delegationDepth > 0) return null
  const sessionId = String(header?.id ?? session?.id ?? '')
  if (sessionId && isAuxiliary(sessionId)) return null
  const data = event.data && typeof event.data === 'object' ? event.data : {}
  const cwd = summaries.get(sessionId)?.cwd || header?.cwd || ''
  return {
    hook_event_name: 'Approval',
    notification_type: 'approval',
    cwd,
    title: clip(data.toolName, 60),
    message: clip(data.reason, 120),
    session_id: sessionId,
  }
}

function handleProgress(session, event) {
  const header = session?.header
  if (header?.origin === 'subagent' || header?.origin === 'side') return
  if (Number.isFinite(header?.delegationDepth) && header.delegationDepth > 0) return
  const id = String(header?.id ?? session?.id ?? '')
  if (!id || isAuxiliary(id)) return
  const type = event?.type
  const data = event?.data && typeof event.data === 'object' ? event.data : {}
  const summary = summaries.get(id)
  const task = ensureTask(id, header?.cwd || summary?.cwd || '', typeof summary?.title === 'string' ? summary.title : '')
  if (type === 'session/title') {
    if (typeof data.title === 'string') {
      task.title = clip(data.title, 120)
      if (task.active) publishTask(task)
    }
    return
  }
  if (type === 'turn/end') return
  if (type === 'user/message' && !task.active) startTask(id)
  if (!task.active) {
    if (!['turn/start', 'todo/write', 'tool/call', 'approval/asked'].includes(type)) return
    startTask(id)
  }
  switch (type) {
    case 'turn/start':
      task.phase = 'thinking'
      task.stepKind = 'thinking'
      task.stepDetail = ''
      task.tools.clear()
      publishTask(task)
      break
    case 'todo/write':
      task.todos = cleanTodos(data.todos)
      publishTask(task)
      break
    case 'tool/call': {
      const callId = String(data.callId ?? '')
      const step = toolStep(data.name, data.arguments)
      task.tools.set(callId || '_last', step)
      syncToolStep(task)
      publishTask(task)
      break
    }
    case 'tool/result': {
      const callId = String(data?.message?.source?.callId ?? data?.callId ?? '')
      if (callId) task.tools.delete(callId)
      else task.tools.clear()
      syncToolStep(task)
      publishTask(task)
      break
    }
    case 'assistant/message':
      {
        const content = Array.isArray(data?.message?.content) ? data.message.content : []
        const hasToolCall = content.some(block => block?.type === 'tool-call' || block?.type === 'tool_call')
        const hasText = content.some(block => block?.type === 'text' && typeof block.text === 'string' && block.text.trim().length > 0)
        if (!hasToolCall && hasText && task.tools.size === 0) {
          task.phase = 'replying'
          task.stepKind = 'replying'
          task.stepDetail = ''
          publishTask(task)
        }
      }
      break
    case 'approval/asked':
      task.phase = 'waiting'
      task.stepKind = 'approval'
      task.stepDetail = clip(data.toolName, 60)
      publishTask(task)
      break
    case 'approval/decided':
      syncToolStep(task)
      publishTask(task)
      break
    default:
      break
  }
}

function onSessionEvent(session, event) {
  const notice = questionNotice(session, event)
  if (notice) send('/notify?src=dsh', notice)
  const approval = approvalNotice(session, event)
  if (approval) send('/notify?src=dsh', approval)
  handleProgress(session, event)
}

export function apply(ctx) {
  summaries.clear()
  ignored.clear()
  running.clear()
  finished.clear()
  tasks.clear()

  ctx.on('api-session/added', summary => {
    if (!summary?.sessionId) return
    summaries.set(summary.sessionId, summary)
    if (summary.origin === 'subagent' || summary.origin === 'side') ignored.add(summary.sessionId)
    else ensureTask(summary.sessionId, summary.cwd || '', typeof summary.title === 'string' ? summary.title : '')
  })

  ctx.on('api-session/removed', sessionId => {
    markIdle(tasks.get(sessionId))
    summaries.delete(sessionId)
    ignored.delete(sessionId)
    running.delete(sessionId)
    finished.delete(sessionId)
    tasks.delete(sessionId)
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
      finished.delete(sessionId)
      const summary = summaries.get(sessionId)
      const task = startTask(sessionId, summary?.cwd || '', typeof summary?.title === 'string' ? summary.title : '')
      publishTask(task)
      return
    }
    running.delete(sessionId)
    const task = tasks.get(sessionId)
    markIdle(task)
    if (finished.has(sessionId)) return
    finished.add(sessionId)
    const cwd = summaries.get(sessionId)?.cwd || task?.cwd || ''
    send('/notify?src=dsh', { hook_event_name: 'Stop', cwd, title: task?.title || '', session_id: sessionId })
  })
}
