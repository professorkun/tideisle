# TideIsle task bridge

DSH host-only bundle. It observes `api-session/status` for ordinary user sessions and posts task start/stop to the local TideIsle bridge at `http://localhost:47811` using the existing `%USERPROFILE%\.atoll\bridge.token`.

- Only session lifecycle metadata is sent: start or stop, the working directory basename, and a generic DSH agent name.
- Conversation text, tool arguments, prompts and responses are never read or sent.
- Subagent and side sessions are ignored, so only the main user task reports completion.
- No token is embedded in the package; the bridge token is read at runtime and only sent to localhost.
