import test from 'node:test'
import assert from 'node:assert/strict'
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

const testHome = mkdtempSync(join(tmpdir(), 'tideisle-bridge-'))
process.env.TIDEISLE_BRIDGE_ATOLL_DIR = testHome
writeFileSync(join(testHome, 'bridge.token'), 'A'.repeat(64))
const { apply, approvalNotice, askedQuestion, cleanTodos, toolStep } = await import('./index.js')

test.after(() => rmSync(testHome, { recursive: true, force: true }))

const toolCall = question => ({
  type: 'tool/call',
  data: { name: 'ask_user_question', arguments: JSON.stringify({ questions: [{ id: 'q1', question }] }) },
})

test('reads the first question from ask_user_question tool calls', () => {
  assert.equal(askedQuestion(toolCall('  选哪个方案？ ')), '选哪个方案？')
  assert.equal(askedQuestion(toolCall('')), '')
  const two = toolCall('a')
  two.data.arguments = JSON.stringify({ questions: [{ question: 'first' }, { question: 'second' }] })
  assert.equal(askedQuestion(two), 'first')
})

test('ignores other tools, malformed arguments and empty question lists', () => {
  assert.equal(askedQuestion({ type: 'tool/call', data: { name: 'pwsh', arguments: '{}' } }), null)
  assert.equal(askedQuestion({ type: 'tool/call', data: { name: 'ask_user_question', arguments: 'not json' } }), null)
  assert.equal(askedQuestion({ type: 'tool/call', data: { name: 'ask_user_question', arguments: '{"questions":[]}' } }), null)
  assert.equal(askedQuestion({ type: 'tool/call', data: { name: 'ask_user_question', arguments: '{}' } }), null)
  assert.equal(askedQuestion({ type: 'tool/result', data: { name: 'ask_user_question' } }), null)
  assert.equal(askedQuestion(null), null)
})

test('approvalNotice carries the requested operation without subagent noise', () => {
  const event = { type: 'approval/asked', data: { id: 'a1', toolName: 'pwsh', reason: '需要运行系统命令' } }
  assert.deepEqual(approvalNotice({ header: { id: 's1', origin: 'user' } }, event), {
    hook_event_name: 'Approval',
    notification_type: 'approval',
    cwd: '',
    title: 'pwsh',
    message: '需要运行系统命令',
    session_id: 's1',
  })
  assert.equal(approvalNotice({ header: { id: 'sub', origin: 'subagent' } }, event), null)
  assert.equal(approvalNotice({ header: { id: 'deep', origin: 'user', delegationDepth: 1 } }, event), null)
  assert.equal(approvalNotice({ header: { id: 's1' } }, { type: 'approval/decided', data: { id: 'a1' } }), null)
  assert.deepEqual(approvalNotice({ header: { id: 's1' } }, { type: 'approval/asked', data: {} }).title, '')
})

test('toolStep shows concise local step details without raw shell commands', () => {
  assert.deepEqual(toolStep('pwsh', { description: '运行测试', command: 'secret-token --flag' }), { kind: 'command', detail: '运行测试' })
  assert.deepEqual(toolStep('pwsh', { command: 'secret-token --flag' }), { kind: 'command', detail: '' })
  assert.deepEqual(toolStep('read', JSON.stringify({ file_path: 'F:\\work\\src\\Main.cs' })), { kind: 'read', detail: 'Main.cs' })
  assert.deepEqual(toolStep('apply_patch', { input: '*** Begin Patch\n*** Update File: F:\\work\\a.cs\n@@\n*** End Patch' }), { kind: 'edit', detail: 'a.cs' })
  assert.deepEqual(toolStep('grep', { pattern: 'TODO' }), { kind: 'search', detail: 'TODO' })
  assert.deepEqual(toolStep('web_search', { queries: ['news'] }), { kind: 'web', detail: 'news' })
  assert.deepEqual(toolStep('web_fetch', { url: 'https://example.com/secret?q=1' }), { kind: 'web', detail: 'example.com' })
  assert.deepEqual(toolStep('skill', { name: 'dsh-doc' }), { kind: 'skill', detail: 'dsh-doc' })
  assert.deepEqual(toolStep('todo_write', '{}'), { kind: 'todo', detail: '' })
  assert.deepEqual(toolStep('ask_user_question', { questions: [{ question: '选哪个？' }] }), { kind: 'waiting', detail: '选哪个？' })
  assert.deepEqual(toolStep('custom_tool', {}), { kind: 'tool', detail: 'custom_tool' })
})

test('cleanTodos keeps order and valid statuses, drops empty items and caps length', () => {
  assert.deepEqual(cleanTodos(null), [])
  assert.deepEqual(cleanTodos([{ content: ' 第一步 ', status: 'completed' }, { content: '', status: 'pending' }, { content: '第二步', status: 'weird' }]), [
    { content: '第一步', status: 'completed' },
    { content: '第二步', status: 'pending' },
  ])
  assert.equal(cleanTodos(Array.from({ length: 40 }, (_, i) => ({ content: 't' + i, status: 'pending' }))).length, 30)
})

const handlers = new Map()
const routes = new Map()
const origin = 'http://127.0.0.1:1677'
apply({
  on: (name, fn) => { handlers.set(name, fn); return () => {} },
  effect: fn => fn(),
  webServer: {
    getOrigin: () => origin,
    register: route => { routes.set(route.path, route); return () => {} },
  },
})

const calls = []
const originalFetch = globalThis.fetch
globalThis.fetch = async (url, init) => {
  calls.push({ url: String(url), body: JSON.parse(init.body), token: init.headers['X-Island-Token'] })
  return { ok: true }
}

function request(method, url, body = '', headers = {}) {
  const res = {
    statusCode: 200,
    headers: {},
    body: '',
    setHeader(name, value) { this.headers[name] = value },
    end(value = '') { this.body = value === undefined ? '' : String(value) },
  }
  const req = {
    method, url, headers,
    async *[Symbol.asyncIterator]() { if (body) yield Buffer.from(body) },
  }
  return { req, res }
}

test('apply forwards only real user-session questions with the asking session', () => {
  globalThis.fetch = async (url, init) => {
    calls.push({ url: String(url), body: JSON.parse(init.body), token: init.headers['X-Island-Token'] })
    return { ok: true }
  }
  const event = handlers.get('session/event')
  handlers.get('api-session/added')({ sessionId: 'main', origin: 'user', cwd: 'F:\\001\\灵动岛\\潮汐岛' })
  event({ header: { id: 'main', origin: 'user' } }, toolCall('选哪个方案？'))

  const notices = () => calls.filter(c => c.url.endsWith('/notify?src=dsh'))
  assert.equal(notices().length, 1)
  assert.equal(notices()[0].url, 'http://localhost:47811/notify?src=dsh')
  assert.deepEqual(notices()[0].body, {
    hook_event_name: 'Question',
    notification_type: 'question',
    cwd: 'F:\\001\\灵动岛\\潮汐岛',
    message: '选哪个方案？',
    session_id: 'main',
  })
  assert.equal(notices()[0].token, 'A'.repeat(64))

  event({ header: { id: 'sub', origin: 'subagent' } }, toolCall('子代理不该通知'))
  handlers.get('api-session/added')({ sessionId: 'side', origin: 'side', cwd: 'x' })
  event({ header: { id: 'side' } }, toolCall('侧边会话不该通知'))
  event({ header: { id: 'nested', origin: 'user', delegationDepth: 1 } }, toolCall('深层委派不该通知'))
  event({ header: { id: 'main' } }, { type: 'tool/call', data: { name: 'pwsh', arguments: '{}' } })
  event({ header: { id: 'main' } }, { type: 'tool/call', data: { name: 'ask_user_question', arguments: 'not json' } })
  assert.equal(notices().length, 1)
})

test('progress reports every active session with todos and the current step', () => {
  const ctx = {
    on: (name, fn) => { handlers.set(name, fn); return () => {} },
    effect: fn => fn(),
    webServer: {
      getOrigin: () => origin,
      register: route => { routes.set(route.path, route); return () => {} },
    },
  }
  apply(ctx)
  calls.length = 0
  const added = handlers.get('api-session/added')
  const status = handlers.get('api-session/status')
  const event = handlers.get('session/event')
  const progress = () => calls.filter(c => c.url.endsWith('/tasks?src=dsh')).map(c => c.body)
  const notices = () => calls.filter(c => c.url.endsWith('/notify?src=dsh')).map(c => c.body)
  const header = id => ({ header: { id, origin: 'user', cwd: 'F:\\实训\\实训项目' } })

  added({ sessionId: 's1', origin: 'user', cwd: 'F:\\实训\\实训项目', title: '优化登录流程' })
  status('s1', true)
  assert.equal(calls.filter(c => c.url.endsWith('/activity?src=dsh')).length, 1)
  assert.equal(progress().at(-1).state, 'thinking')

  event(header('s1'), { type: 'tool/call', data: { callId: 'c1', name: 'pwsh', arguments: JSON.stringify({ description: '运行单元测试', command: 'secret-command' }) } })
  let step = progress().at(-1)
  assert.equal(step.title, '优化登录流程')
  assert.equal(step.step_kind, 'command')
  assert.equal(step.step_detail, '运行单元测试')
  assert.equal(step.state, 'tool')
  assert.equal(JSON.stringify(calls).includes('secret-command'), false)

  event(header('s1'), { type: 'todo/write', data: { todos: [
    { content: '定位问题', status: 'completed' },
    { content: '修改代码', status: 'in_progress' },
    { content: '补充回归测试', status: 'pending' },
  ] } })
  step = progress().at(-1)
  assert.deepEqual(step.todos.map(t => t.status), ['completed', 'in_progress', 'pending'])
  assert.equal(step.todos[1].content, '修改代码')

  event(header('s1'), { type: 'tool/result', data: { message: { source: { callId: 'c1' } } } })
  assert.equal(progress().at(-1).state, 'thinking')
  assert.equal(progress().at(-1).todos.length, 3)

  const beforeToolOnly = progress().length
  event(header('s1'), { type: 'assistant/message', data: { message: { content: [{ type: 'reasoning', text: 'next' }, { type: 'tool-call', name: 'read' }] } } })
  assert.equal(progress().length, beforeToolOnly)
  event(header('s1'), { type: 'assistant/message', data: { message: { content: [{ type: 'text', text: '处理好了' }] } } })
  assert.equal(progress().at(-1).state, 'replying')

  event(header('s1'), { type: 'tool/call', data: { callId: 'c2', name: 'ask_user_question', arguments: JSON.stringify({ questions: [{ question: '要保守还是激进？' }] }) } })
  assert.equal(progress().at(-1).state, 'waiting')
  assert.equal(progress().at(-1).step_detail, '要保守还是激进？')
  assert.equal(notices().at(-1).message, '要保守还是激进？')
  event(header('s1'), { type: 'tool/result', data: { message: { source: { callId: 'c2' } } } })
  assert.equal(progress().at(-1).state, 'thinking')

  event(header('s1'), { type: 'approval/asked', data: { id: 'a1', toolName: 'pwsh', callId: 'c9', reason: '需要运行系统命令' } })
  assert.equal(progress().at(-1).state, 'waiting')
  assert.equal(progress().at(-1).step_kind, 'approval')
  assert.equal(progress().at(-1).step_detail, 'pwsh')
  assert.deepEqual(notices().at(-1), {
    hook_event_name: 'Approval',
    notification_type: 'approval',
    cwd: 'F:\\实训\\实训项目',
    title: 'pwsh',
    message: '需要运行系统命令',
    session_id: 's1',
  })
  event(header('s1'), { type: 'approval/decided', data: { id: 'a1', outcome: 'approved' } })
  assert.equal(progress().at(-1).state, 'thinking')

  // A second ordinary session is shown alongside the first; closing one does not hide the other.
  added({ sessionId: 's2', origin: 'user', cwd: 'F:\\另一个项目', title: '整理发布说明' })
  status('s2', true)
  assert.equal(progress().at(-1).session_id, 's2')
  assert.equal(calls.filter(c => c.url.endsWith('/activity?src=dsh')).length, 1)
  status('s2', false)
  assert.equal(progress().at(-1).session_id, 's2')
  assert.equal(progress().at(-1).state, 'idle')
  assert.equal(notices().length, 3)
  assert.deepEqual(notices().at(-1), {
    hook_event_name: 'Stop',
    cwd: 'F:\\另一个项目',
    title: '整理发布说明',
    session_id: 's2',
  })
  status('s2', false)
  assert.equal(notices().length, 3)

  // A subagent never appears as a task.
  event({ header: { id: 'sub', origin: 'subagent', delegationDepth: 1 } }, { type: 'tool/call', data: { name: 'read', arguments: '{}' } })
  assert.equal(progress().some(p => p.session_id === 'sub'), false)

  status('s1', false)
  assert.equal(progress().at(-1).session_id, 's1')
  assert.equal(progress().at(-1).state, 'idle')
  assert.deepEqual(progress().at(-1).todos, [])
  assert.equal(notices().length, 4)
  assert.deepEqual(notices().at(-1), {
    hook_event_name: 'Stop',
    cwd: 'F:\\实训\\实训项目',
    title: '优化登录流程',
    session_id: 's1',
  })
})

test('host publishes its origin and hands a token-protected focus click to the client once', async () => {
  assert.equal(readFileSync(join(testHome, 'dsh-focus-url'), 'utf8'), origin)
  const route = routes.get('/tideisle-focus')
  assert.equal(route.kind, 'prefix')
  assert.equal(route.auth, 'anonymous')

  const denied = request('POST', '/tideisle-focus', JSON.stringify({ sessionId: 'main' }), { 'x-island-token': 'wrong' })
  await route.handler(denied.req, denied.res)
  assert.equal(denied.res.statusCode, 403)

  const accepted = request('POST', '/tideisle-focus', JSON.stringify({ sessionId: 'session-42' }), { 'x-island-token': 'A'.repeat(64) })
  await route.handler(accepted.req, accepted.res)
  assert.equal(accepted.res.statusCode, 204)

  const first = request('GET', '/tideisle-focus/pending')
  await route.handler(first.req, first.res)
  assert.equal(first.res.statusCode, 200)
  assert.equal(first.res.headers['Cache-Control'], 'no-store')
  assert.deepEqual(JSON.parse(first.res.body), { sessionId: 'session-42' })

  const second = request('GET', '/tideisle-focus/pending')
  await route.handler(second.req, second.res)
  assert.deepEqual(JSON.parse(second.res.body), { sessionId: '' })
})

test.after(() => { globalThis.fetch = originalFetch })
