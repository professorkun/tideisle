# TideIsle DSH bridge

DSH Host + Client bundle. The Host observes `api-session/status` for ordinary user sessions and posts task start/stop to the local TideIsle bridge at `http://localhost:47811` using the existing `%USERPROFILE%\.atoll\bridge.token`. It also listens to `session/event` for `tool/call` named `ask_user_question` and posts the first question text plus its `session_id` (same event and argument shape as dsh-pet, MIT). TideIsle keeps that question on screen for five minutes.

When the user clicks a question notice, TideIsle POSTs the session id to the Host's `/tideisle-focus` route (same bridge token). The Host hands it to the Client once; the Client polls `/tideisle-focus/pending` every 800 ms and calls DSH's own `uiWorkspace.openSession(sessionId)`, so the matching chat comes back to the front. The Host publishes the loopback origin in `%USERPROFILE%\.atoll\dsh-focus-url`.

- Only session lifecycle metadata (start or stop, the working directory basename, a generic DSH agent name) and the first `ask_user_question` question text are sent. Other tool calls, their arguments, prompts, replies and answers are not sent.
- Subagent and side sessions are ignored, so only the main user task reports completion or questions.
- No token is embedded in the package; the bridge token is read at runtime and only sent to localhost.
- The focus route is loopback-only, accepts only the bridge token, and keeps only the latest session id in memory until the page collects it.
