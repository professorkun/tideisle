# TideIsle DSH bridge

DSH Host + Client bundle. The Host observes `api-session/status` for ordinary user sessions and posts task activity plus a per-session completion notice (`Stop` with `session_id`, title and cwd) to the local TideIsle bridge at `http://localhost:47811` using the existing `%USERPROFILE%\.atoll\bridge.token`. Each ordinary session's completion is reported even while another session is still running; a duplicate idle state is ignored. It also listens to `session/event` for `tool/call` named `ask_user_question` and posts the first question text plus its `session_id` (same event and argument shape as dsh-pet, MIT). TideIsle keeps that question on screen until the user clicks the notice.

For the agent page, the Host follows each ordinary session's `session/title`, `todo/write`, `tool/call`, `tool/result`, `turn/start` and `approval/asked` events and posts a snapshot to `/tasks?src=dsh`. A snapshot carries the session id, project/title, active state, current step type and short detail, start time, and up to 30 todo items (`content`, `status`). Step detail is deliberately short: a tool description, file basename, search pattern, skill name, question text or host name; raw shell commands, tool arguments, prompts, assistant replies and answers are not sent.

When the user clicks a question notice, TideIsle POSTs the session id to the Host's `/tideisle-focus` route (same bridge token). The Host hands it to the Client once; the Client polls `/tideisle-focus/pending` every 800 ms and calls DSH's own `uiWorkspace.openSession(sessionId)`, so the matching chat comes back to the front. The Host publishes the loopback origin in `%USERPROFILE%\.atoll\dsh-focus-url`.

- Only session lifecycle metadata, the first `ask_user_question` question text, session title/project, todo text/status and the concise current-step summary described above are sent. Everything stays on loopback to TideIsle.
- Subagent and side sessions are ignored, so only the main user task reports completion or questions.
- No token is embedded in the package; the bridge token is read at runtime and only sent to localhost.
- The focus route is loopback-only, accepts only the bridge token, and keeps only the latest session id in memory until the page collects it.
