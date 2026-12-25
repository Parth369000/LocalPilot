# LocalPilot project guard (for humans and coding agents)

This file is **project-scoped guidance**. It is not an enforcement boundary by itself.
Enforceable controls in this repo are listed below; follow both.

## Goal
- Correct LocalPilot's behavior to work as closely as practical like Skydive, using the local Freefall reference for behavior/architecture ideas.
- Preserve LocalPilot's existing offline, local-first, review/consent, and stop/interrupt safety model.
- Do **not** claim Skydive/Freefall parity or success without verification (isolated tests, logs, and/or explicit manual evidence).

## Intent / allowed work
- Work only inside this project unless the user names specific external reference paths.
- Make minimal, intentional, reviewable changes that preserve existing behavior, user control, and stop/interrupt safeguards.
- Prefer isolated/mocked tests. Do not automate the user's real apps or use a real microphone in tests.
- Do not claim parity/success without evidence (commands, exit codes, logs).

## Unsafe actions (do not do)
- No downloads, installs, package restores, paid/token APIs, credentials, network calls, telemetry, or external communications.
- No system-setting changes, startup/registry/service/scheduler changes, elevation, or desktop shortcut creation unless explicitly requested.
- Do not run desktop actions against real user apps/windows during tests; use disposable fixtures/mocked tests only.
- Do not overwrite/copy runtime/model assets from untrusted sources; do not bypass `runtime.lock` hash checks.
- Do not disable or weaken safety checks: input-stamp/takeover checks, focus/target identity checks, review/confirmation gates, stop/cancel handling, sensitive-control blocking, or test assertions.
- Do not close/kill running LocalPilot processes or replace locked executables. Build to a separate candidate when output is locked.

## Existing enforceable controls (actual)
- `Build.ps1` refuses to reuse existing output without `-Recompile` and verifies copied runtime files against `runtime.lock` SHA-256 entries (69 expected).
- Build requires an explicit local `-RuntimeRoot`; scripts have no download/install logic.
- `Package.ps1` makes the release ZIP from a fresh Offline build. It rechecks all 69 hashes and packs only listed files. It has no network access and never publishes.
- App code uses local-only components (NAudio/ONNX/llama.cpp workers, UIA/Win32). Tests include policy/grounding/readback/speech/endpoint/direct/setup checks.
- `.gitignore` excludes outputs, runtime/model assets, captures, logs, secrets, and test artifacts.

## Practical checks before/after changes
- Read relevant source/tests first; keep diffs small.
- Run focused checks when feasible: `--policy-test`, `--speech-test`, `--direct-test`, `--setup-test`, `--planner-test` (isolated; no mic/real apps/network).
- Run `powershell -ExecutionPolicy Bypass -File .\Guard.ps1` for a read-only static guard check.
- If a test requires foreground/focus/real desktop interaction, report it as unverified; do not fake or weaken it.

## Limitations
- This file cannot technically prevent an agent or user from making changes.
- `Guard.ps1` is a static, best-effort check (string/pattern based). It can miss unsafe behavior and can produce false positives; it does not prove runtime safety.
- Passing tests do not prove real microphone, real-app, accessibility, or end-to-end desktop safety.
