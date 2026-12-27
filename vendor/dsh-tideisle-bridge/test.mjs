import test from 'node:test'
import assert from 'node:assert/strict'
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

const testHome = mkdtempSync(join(tmpdir(), 'tideisle-bridge-'))
process.env.TIDEISLE_BRIDGE_ATOLL_DIR = testHome
writeFileSync(join(testHome, 'bridge.token'), 'A'.repeat(64))
const { apply, askedQuestion } = await import('./index.js')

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

  assert.equal(calls.length, 1)
  assert.equal(calls[0].url, 'http://localhost:47811/notify?src=dsh')
  assert.deepEqual(calls[0].body, {
    hook_event_name: 'Question',
    notification_type: 'question',
    cwd: 'F:\\001\\灵动岛\\潮汐岛',
    message: '选哪个方案？',
    session_id: 'main',
  })
  assert.equal(calls[0].token, 'A'.repeat(64))

  event({ header: { id: 'sub', origin: 'subagent' } }, toolCall('子代理不该通知'))
  handlers.get('api-session/added')({ sessionId: 'side', origin: 'side', cwd: 'x' })
  event({ header: { id: 'side' } }, toolCall('侧边会话不该通知'))
  event({ header: { id: 'nested', origin: 'user', delegationDepth: 1 } }, toolCall('深层委派不该通知'))
  event({ header: { id: 'main' } }, { type: 'tool/call', data: { name: 'pwsh', arguments: '{}' } })
  event({ header: { id: 'main' } }, { type: 'tool/call', data: { name: 'ask_user_question', arguments: 'not json' } })
  assert.equal(calls.length, 1)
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
