# Provider resume acceptance on Windows

The installed native Codex app-server identified itself as 0.178.0. Against an isolated synthetic rollout, its stdio `thread/read` and `thread/resume` returned the requested UUID. A different UUID produced an error. Claude Code accepted an explicitly resumed synthetic conversation in stream-json mode, acknowledged initialization, and rejected the missing UUID with an error identifying that UUID. Claude's successful initialization response did not contain a session ID. Neither check sent a model turn.

Run `rtk proxy python -B tests/Integration/Sessions/provider_resume.py --codex <absolute-native-codex.exe> --claude <absolute-native-claude.exe> --root <isolated-build-directory>`. Both provider checks passed under `F:\Build\AL\provider-resume`. The probe supplies private provider directories, omits credential environment variables, and directs the model endpoints and HTTP proxies to an unused loopback address.

The Desktop recovery flow validates the chosen executable and arguments and requests interactive recovery. Launching the executable confirms creation of a terminal. The confirmation from a separate protocol client does not identify the conversation inside that terminal. Desktop labels an explicit request accordingly.

Both providers document a SessionStart hook with the resume source and conversation ID. A production adapter still needs a receiver bound to the approved launched process, host generation, account/project context and individual attempt. A user-configurable hook's text or a file under the user's profile alone does not establish those properties. The SQLite transition to a confirmed outcome remains open for both providers.

[Codex app-server protocol](https://developers.openai.com/codex/app-server/) · [Codex hooks](https://learn.chatgpt.com/docs/hooks) · [Claude Code hooks](https://code.claude.com/docs/en/hooks)
