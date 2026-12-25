# LocalPilot 0.9 local validation

**Built locally with unresolved recognition errors.** The app is in `out\LocalPilot\LocalPilot.exe`. The earlier 0.9 executable had SHA-256 `E0394C82EA72ACC47EEC46D5DEFA50244F851C2D3BA4F162C4512DD41361033E`. Each build checked 69 local runtime files against the existing manifest. No install, new download, paid model, network search, GitHub change or deployment was needed for 0.9.

## Microphone follow-up build

The replacement 0.9 executable has SHA-256 `57F14466608E1ED357FFA01EA3640AE75BE045EA9F39666ECC219B37DB8E3904`. Its local build and dependency verification succeeded. `--policy-test` passed 111 recorded checks including held audio and proof of dispatch before declaring a practice success. `--speech-test` passed 16 checks including two samples each for English, Hindi and Gujarati. These two test switches use generated or prerecorded data. The other results below belong to earlier 0.9 builds.

The original microphone trial opened the opted-in input, produced speech activity and stopped with the practice counter at 0. The user missed the two timed trials. This does not establish that an intended command was understood or missed. The updated exercise must be started by the user. A successful spoken command is still needed for live validation.

## Earlier 0.9 build checks

| Test switch | Result | Coverage |
| --- | --- | --- |
| `--policy-test` | Passed, 110 recorded checks | Command routing, multilingual phrases, Stop, input and focus invalidation, corrected queries, literal content, timing, noise, held audio, plan validation, stale observations and simulated delayed readback. Some checks cover groups of assertions. |
| `--planner-test` | Passed, 4 cases | Local suggestions for arithmetic, plain text, drawing and a selected practice control. No action dispatched. |
| `--speech-test` with local sample folder | 15 of 16 passed on 25 December 2026 | One long English sample now misses the word "communication". An earlier run on 22 December passed all 16. That run: Includes six previously available FLEURS samples, two per language. Both expected keywords were found per clip. Also tested silence, mapped commands, a partial, endpoint and repeated phrases. Keyword matching cannot establish transcription accuracy. |
| `--speech-pipeline-test` | **Failed strict acceptance, 8 of 10 direct matches** | Windows generated English audio in memory. The test checked one final transcript and the expected request and review policy without launching a task. |

The English speech pipeline mapped click Increase, Focus mode, Calculator, jazz search, time, scrolling, Quiet hours and Stop correctly. Repeated consonants are tolerated for standalone Stop. “Open Notepad” was decoded as “open notdee padd” and offers the right app with additional confirmation. “Search for green tea” became “search for green teeth”. The query is editable and still requires confirmation. No correction of a free-form search topic is inferred. Neither case is counted as a direct pass.

## Other checks during 0.9 development

These passed on preceding 0.9 builds. They were not all rerun after the final changes to Stop and Notepad recognition.

| Switch | Recorded passes | What was exercised |
| --- | ---: | --- |
| `--setup-test` | 5 | Temporary preference file, missing consent, revocation and invalid settings |
| `--direct-test` | 18 | Fixed launch and search parsing, multilingual text, temporary file search and local answer |
| `--offline-test` | 13 | Local models, cancellation, limits, ambiguity, synthetic English recognizer |
| `--agent-test` | 28 | Parse-only apps and websites, temporary notes and window changes in the disposable fixture |
| `--test` | 24 | Isolated practice controls, counter, steps, stale state, no overwrite, OCR and readback |
| `--scroll-test` | 3 | Scrolling a synthetic WPF window down and up, rejection of stale position |
| `--voice-action-test` | 8 | Synthetic audio through local ASR, command selection and two practice actions |
| `--handsfree-test` | 8 | WPF hands-free session, synthetic English speech and follow-ups, verified three-step Direct workflow, injected clipped and corrected text, missing topic, interruption and Stop |

Some practice runs stopped when focus was unavailable or manual input changed. The fixture now offers up to eight seconds to select it before starting. The final two interactive practice runs passed with the same input protection enabled. Two offline suites could not access local speech components or the local model inside the restricted environment. They passed in the normal user context. The tests did not use a physical microphone or issue commands to personal apps.

## Remaining validation

Use the [manual plan](TEST-PLAN.md) for physical microphone, live accents, room noise, actual hotkeys, holding and releasing a chord, ordinary-app compatibility, app sequences, newly revealed controls, current-window consent, editing a query in the dialog, timer expiry and real-world interruption. These remain unverified. No personal screen was captured, no real search was sent and no personal document was modified. No claim of universal Windows automation or equivalence to a commercial assistant is supported. Keep the 0.8 copy available.
