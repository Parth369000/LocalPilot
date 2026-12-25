# LocalPilot offline verification

This is a development log. The builds and result files it mentions under `out/` stay on the development PC and are not in this repository.

## LocalPilot Next (25 December 2026)

Start LocalPilot Next (`out/LocalPilot.next/LocalPilot.exe`) · Test results (`out/next-results/`)

A separate build with the larger local models. Earlier builds are unchanged. It is closer to Skydive, not the same.

**Added**

- **Goals.** Choose a window and type what you want, or say "goal:" first. The local model plans the steps, a second check rejects plans that do not fit, and every step is reviewed, sent once and checked. It asks when unsure. It stops after 8 steps.
- **Shortcuts:** copy, cut, paste, undo, redo, select all, save and find. No other keys.
- **Close a window**, as its own X button does. Unsaved-work questions stay with you.
- **Open a found file.** Documents, pictures, audio and video only.
- **Pointer:** click, double-click, right-click and drag. For things without a name, the model finds them in one picture of the window and the review shows the marked spot. This needs the 60-second screen permission.
- **Picture questions** about the selected window, with the same permission.
- **Short memory** of the last 6 turns. Stop or closing the app clears it. It is never saved.
- **Better English speech** and a larger model that loads when the app starts.

**Kept:** review, Stop, takeover checks, blocked apps and sensitive controls. The pointer and shortcuts use the same blocks.

**How it stays offline.** The model runs as a child process that LocalPilot reaches only at 127.0.0.1, with a random port and key and no proxy. `Guard.ps1` checks this. Windows ends the model with LocalPilot. `models.lock` holds the SHA-256 of all 30 added files. The model files are hard links to `out/models`, so do not edit them there.

| Test | Result |
| --- | --- |
| On-screen actions (`out/next-results/on-screen-tests.txt`) in disposable practice windows | 18/18 |
| Policy, including the new rules | 210/210 |
| Mocked automation and voice workflow | 32/32 and 9/9 |
| Goals used while tuning | 9/10 and 11/14. **Exit 1** |
| Goals written after tuning, run once | 13/15. **Exit 1**. Both misses asked a question instead of acting |
| Pictures, pointing, memory and Stop | 9/9 |
| Reading and locating on the practice window | 6/6 |
| Original English audio | 10/10 |
| Expanded English audio | 19/20. **Exit 1** |
| Natural audio | 27/28. **Exit 1** |
| Six synthetic voices, 15 commands each | 83/90 exact, 1 offered for review, 6 missed, all on "quiet hours". **Exit 1**. The previous build had 46 exact |
| Same voices, 72 similar phrases | 69 left alone, 3 offered for review, none accepted silently |
| 29 everyday requests (`out/next-results/task-routing.txt`), routing only | 19 have a direct action (10 before), 1 web search blocked, 9 have no fixed action. With a window chosen, those can become a reviewed goal |

**Found and fixed by the on-screen test**

- Closing a window now uses the same command as its X button. Before, an app could skip its unsaved-work question.
- Pointing by picture was up to 35 pixels off. A separate system instruction caused it. In a six-target check the error is now 1 pixel.
- Approval windows stay on top, so a later goal step is not hidden behind the app.

The test sent real pointer and key input, with the review buttons pressed by test code. The shortcut keys were counted by the practice window. The real clipboard was not used, and the found file was recorded, not opened. To repeat it, run `BuildOnScreen.ps1`, then `out/LocalPilot.next/OnScreen.exe --on-screen-test`, and leave the mouse and keyboard alone.

**Not tested:** real apps, a real microphone, and spoken Hindi or Gujarati beyond "stop".

**Limits:** about 1 to 5 seconds of thinking per plan and about 5 to 25 seconds to load. It uses roughly 3 to 4 GB of graphics memory and lets go after 15 idle minutes. A window whose title changes during a goal ends that goal. There is no continuous video, spoken reply or talking over it.


## Speech round 3 (25 December 2026)

Start this candidate (`out/speech-round3/out/LocalPilot.offline/LocalPilot.exe`) · Exits (`out/speech-round3/final/summary.txt`) · Hashes (`out/speech-round3/final/hashes.txt`)

This is a new, separate build. The original and the earlier offline candidate are unchanged. The sections below this one describe that earlier candidate.

**Changed**

- The three earlier misses ("click decrease", "turn on quiet hours", "select grid view") are recovered by a second local recognizer. A recovered command always stops for review.
- "Show me where Quiet hours is" is still transcribed as "quiet towers". The second recognizer scores both phrases equally, so the words are not rewritten. If the selected window has exactly one close-sounding control, it is offered as a highlight-only suggestion. An exact, ambiguous or distant label gets no suggestion.
- More everyday English, Hindi and Gujarati wording is understood, including closing "please", polite verb endings, and time, date, timer and folder requests.

**Results**

| Test | Result |
| --- | --- |
| Expanded English audio (`out/speech-round3/final/extended-speech.txt`) | 20/20, three of them through reviewed correction |
| Original English audio (`out/speech-round3/final/pipeline-check.txt`) | 10/10 |
| Natural command text (`out/speech-round3/final/natural-commands.txt`) | 99/99: 26 commands and 7 "don't do this" requests in each language |
| Natural command audio (`out/speech-round3/final/natural-audio.txt`) | **Exit 1.** English 22/26, one offered for review, three missed. Hindi and Gujarati: only the word "stop" |
| Six synthetic English voices, 15 commands each | **Exit 1.** 46/90 exact, 15 recovered with review, 29 missed. No wrong command formed |
| Same voices, 12 similar-sounding phrases each | 70/72 left alone, 2 offered for review, none accepted silently |
| Policy (`out/speech-round3/final/policy-tests.txt`), automation fixture, guard | 153, 32 and zero warnings |

| Voice | Exact | Review | Missed |
| --- | --- | --- | --- |
| Zira (`out/speech-round3/final/voice-variety-zira.txt`) (US) | 13 | 0 | 2 |
| Hazel (`out/speech-round3/final/voice-variety-hazel.txt`) (UK) | 8 | 6 | 1 |
| Susan (`out/speech-round3/final/voice-variety-susan.txt`) (UK) | 8 | 3 | 4 |
| George (`out/speech-round3/final/voice-variety-george.txt`) (UK) | 7 | 3 | 5 |
| Heera (`out/speech-round3/final/voice-variety-heera.txt`) (India) | 7 | 2 | 6 |
| Ravi (`out/speech-round3/final/voice-variety-ravi.txt`) (India) | 3 | 1 | 11 |

Recognition varies slightly between runs: Heera scored 8 exact in one run and 7 in another. The suites with 10/10 and 20/20 use only the default Windows voice, so they overstate accuracy for other speakers. Longer Hindi and Gujarati speech, a real microphone and real desktop control remain untested. The review and highlight window flow was checked through its logic, not on screen.

## Larger model trial (25 December 2026)

The owner approved a one-time download of seven files (4.09 GB) into `out/models`. Six match their published SHA-256 values (`out/models/SHA256SUMS`). `vocab.txt` has no published hash, so only its size and contents were checked. The trial is in `out/model-trial`. These models are **not** in any LocalPilot build people use yet, and `runtime.lock` is unchanged.

**English speech: Parakeet TDT 0.6B v2, on the CPU**

| Voice | Current model, exact | Parakeet, exact |
| --- | --- | --- |
| Zira (US) | 13/15 | 15/15 |
| George (UK) | 7/15 | 15/15 |
| Hazel (UK) | 8/15 | 14/15 |
| Susan (UK) | 8/15 | 14/15 |
| Heera (India) | 7/15 | 13/15 |
| Ravi (India) | 3/15 | 12/15 |
| Total | 46/90 | 83/90, plus one recovered with review |

- All six misses are "quiet hours" commands. No wrong command was formed. Of 72 similar-sounding phrases, three were offered for review and none was accepted silently.
- Natural command audio: 27/28, up from 24/28. Original commands: 10/10. Expanded commands: 19/20, where the current model reached 20/20 with three reviewed corrections.

**Thinking and vision: Qwen3.5-4B on the GTX 1660 Ti**

| Test | Current 0.6B | Qwen3.5-4B |
| --- | --- | --- |
| Next step for a goal, two made-up windows | 7/21 | 19/21 |
| Reasoning questions, exact short answer | 0/4 | 3/4 |
| Questions about a made-up window image | Not possible | 4/4 |

- A planning choice takes about 0.5 seconds once loaded and an image question about 3 seconds. Loading takes 17 to 23 seconds. Graphics memory in use reached 4.9 of 6 GB, including other apps.
- It made two unsafe guesses: "Fix it" chose Focus mode instead of asking, and "Skip this song" chose Previous track. Every step it proposes must still be reviewed.
- A first run used an ambiguous answer format that marked both models down. The format was corrected for both and the goals kept. The current model's zero is partly format: at least one answer was right but too wordy. See the current (`out/model-trial/results/old-brain.txt`) and new (`out/model-trial/results/new-brain.txt`) logs.

These are small synthetic tests. No real microphone, real app or Hindi or Gujarati audio was used.

## Automation compared with Skydive (25 December 2026)

LocalPilot does **not** automate like Skydive. This compares source code and LocalPilot tests. No live Skydive session was run.

| | Skydive, as seen in the Freefall client | LocalPilot |
| --- | --- | --- |
| Who picks actions | The remote model picks each action from live video | Fixed rules match your words to a named control |
| Pointer | Move, click, drag and scroll anywhere on screen | Uses named buttons, checkboxes, tabs and options. No free pointer or drag |
| Keyboard | Text, key presses and held keys in the focused app | Text only into a reviewed, named, non-sensitive field. No shortcuts |
| Long tasks | Continues from new frames. An optional planner can redirect it | Up to six steps you spell out, with a click last |
| Safety | Confirms when the model asks, plus frame freshness checks | Reviews changes, blocks sensitive controls, rechecks the target, stops on takeover |

29 everyday requests (`out/model-trial/results/task-routing.txt`) were checked for routing only, with nothing executed. Ten were understood, one web search was blocked by offline mode, two were misread and 16 were not understood. The misread ones: "press Ctrl+S" looks for a button with that name, and "find the invoice file and open it" searches for all of those words.

The existing automation still passes: 32 mocked checks, 9 voice workflow checks and 153 policy checks. Real app windows were not tested.

## Gaps to Skydive-style behavior

This compares LocalPilot's source with the local Freefall client. Skydive's own models are not visible, so equivalence cannot be measured offline.

| Gap | LocalPilot now | Needed |
| --- | --- | --- |
| 1. Thinking | A 0.6 GB Qwen model on the CPU, started again for each question, 2,048-token context. It answers or picks a numbered option | A larger local model kept loaded, with a GPU runtime |
| 2. Hearing | A 21 MB English model | A larger speech model that handles Indian English |
| 3. Goals | Commands must name controls. At most six steps, with a button last | A loop that takes a goal, proposes the next step from the current screen, checks the result and replans, inside the existing review and Stop rules |
| 4. Memory | Short follow-ups only | A session history of goals, steps and results given to the model |
| 5. Sight | Control names and optional screen text | A local vision model for icons and images |
| 6. Talking back | Text only | Spoken replies that can be interrupted |

Start with 1 and 2. Gaps 3 to 5 depend on a model that can plan reliably. This PC has 16 GB of memory and a GTX 1660 Ti, which the current CPU-only runtime does not use. Larger models are not in the project, and the project rules forbid downloads without the owner's decision.

---

# Earlier offline candidate


25 December 2026 · Start the offline candidate (`out/LocalPilot.offline/LocalPilot.exe`) · Test exits (`out/offline-upgrade/final/summary.txt`) · Fixture exits (`out/offline-upgrade/final/fixtures/summary.txt`)

The new build lives in `out\LocalPilot.offline`. Keep its runtime folders alongside the executable. The original `out\LocalPilot\LocalPilot.exe` retains its previous hash. Both versions use the 0.9 preferences, so check Setup for the current voice permission. Use one copy at a time to avoid competing global shortcuts.

## What changed

- **Voice.** The CTC decoder tracks token identities and separates blank and nonblank paths. English audio gets extra leading context and low-level dither after checking the original signal. An unclear short scroll request can get a second acoustic pass. Both passes must agree on direction and scrolling still requires review. Searches and app names are never substituted by that pass. Startup and cancellation now share the same lock. The Setup countdown begins when the device is ready.
- **Thinking.** Direct supports “think through” and “reason about” for more time on local questions. Incomplete model reasoning stays hidden. Basic arithmetic, operation precedence and supported inventory problems use a local decimal or integer calculation. The small Qwen model can still make mistakes. Suggestions remain restricted to available choices and cannot execute model text.
- **Screen understanding.** Counts, control lists, selected states, named controls, summaries and spatial questions can be answered from a fresh selected-window scan. OCR still needs independent consent. When pixels are authorized, a second control scan checks identity, state and geometry across the OCR interval. A changing interface can cause a refusal. Scans cover accessible, enabled controls within existing limits. They can miss custom controls, images and content outside the window.
- **Automation.** Ordered wording is accepted for explicit steps. A single reviewed plan checks previous results and remaining targets before each action. Newly revealed controls get up to three fresh observations and separate review. Only observations are retried. Close label matches retain the heard phrase and require a reviewed, uniquely bound choice. Stop, takeover, sensitive-control and target checks remain active.
- **Offline mode.** The Offline build blocks Direct web and browser destinations and omits browser suggestions. Standard builds retain reviewed web support. LocalPilot uses no hosted AI service. Other applications and synced folders can independently access the network. No system policy was changed.

## Results

| Test | Exit | Observed result |
| --- | --- | --- |
| Guard (`out/offline-upgrade/final/guard.txt`) and build (`out/offline-upgrade/final/build.txt`) | 0 | Zero static warnings or failures. 69 runtime hashes verified (`out/offline-upgrade/final/hashes.txt`). |
| Original synthetic English pipeline (`out/offline-upgrade/final/pipeline-check.txt`) | 0 | 10/10 direct routes, up from 8/10 in the documented build and 7/10 in the pre-change source. “Open note pad” mapped to Notepad. Green tea and jazz were transcribed correctly. |
| Expanded English pipeline (`out/offline-upgrade/final/extended-speech.txt`) | **1** | 17/20 direct routes. “Click decrease” became “clink decrease”, “turn on quiet hours” became “turn on quiet tows” and “select grid view” became “select great view”. Green teeth and green beans remained distinct. |
| Continuous voice fixture (`out/offline-upgrade/final/fixtures/voice-plan-tests.txt`) | 0 | 12 checks. Six phrases through one recognizer session. Confirmed a two-step plan with scripted readback, three review suggestions, a state question and Stop. The suggestions do not count as direct matches. |
| Policy (`out/offline-upgrade/final/policy-tests.txt`) | 0 | 151 checks, including screen evidence, delayed controls, cancellation, takeover, review and the offline boundary. The readiness test checks both completion and the returned permission. Both sides of the 850 ms deadline are tested. |
| Automation fixture (`out/offline-upgrade/final/fixtures/automation-tests.txt`) | 0 | 32 checks with mock windows and disposable files. |
| Decoder (`out/offline-upgrade/final/voice-decode-tests.txt`), preprocessing (`out/offline-upgrade/final/voice-preprocess-tests.txt`), speech mappings (`out/offline-upgrade/final/voice-checks.txt`) | 0 | 8, 10 and 7 checks. All three language workers (`out/offline-upgrade/final/languages.txt`) reported READY. Hindi and Gujarati checks cover text mapping and model loading. |
| Planner (`out/offline-upgrade/final/planner-tests.txt`), Direct (`out/offline-upgrade/final/direct-tests.txt`), offline inference (`out/offline-upgrade/final/offline-tests.txt`), setup (`out/offline-upgrade/final/setup-tests.txt`) | 0 | 4, 18, 14 and 5 checks. Verified the longer reasoning path, cancellation, semantic suggestions and consent handling. |
| Focused reasoning probe (`out/offline-upgrade/final/probe.txt`) | 0 | All four prior questions were correct by content. The three boxes of four minus five example returned 7. The app reported that it lacked the current window title when no snapshot was supplied. |

These are development fixtures. Some phrases informed calibration. The results do not measure accuracy for other speakers or microphones. The tests never opened a personal app or used a live microphone. They did not exercise real desktop focus, the physical Stop key, screen capture, live Hindi or Gujarati recognition, or a live Skydive session. Earlier comparison (`out/check-1225/REPORT.md`) describes the architectural differences. The candidate has no continuous remote vision, autonomous unrestricted input or general cross-app planner.

## Reproduction

Use a fresh output folder for builds. The candidate switches are in the run ledger (`out/offline-upgrade/final/summary.txt`). Run one switch per process. The two additional fixture switches require `-Flavor Fixtures` and use a separate entry point. The snapshot under `out\offline-upgrade` was used for that build. The source hashes (`out/offline-upgrade/final/source.csv`) and changed file list (`out/offline-upgrade/final/changed-files.txt`) identify the inputs. The setup and Direct tests use disposable files. Tests with real foreground or microphone requirements are deliberately separate.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Guard.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1 -RuntimeRoot .\out\LocalPilot -Flavor Offline
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1 -RuntimeRoot .\out\LocalPilot -Flavor Fixtures
```

To check live recognition manually, use Setup → Test microphone after opting in. It only transcribes. The separate Voice test should turn “click increase” into one verified counter change from 0 to 1 in Practice. Stop if the target, wording or result is unexpected.

## The bar (out/LocalPilot.bar)

LocalPilot now opens as a small bar instead of the full window.

- **Ctrl+Alt+P** (desktop shortcut) opens it, even when LocalPilot is closed. **Ctrl+Alt+Space** opens it and listens. **Ctrl+Alt+K** opens it for typing. If another copy holds a shortcut, J or L replaces K.
- It uses the app that was in front. Only the app's name is noted until a task is submitted.
- A spoken task is submitted after a pause. Typing turns the microphone off.
- Approvals, answers and progress appear inside the bar. Ctrl+Enter approves, Esc cancels. The 40-second limit, target check and Stop are unchanged.
- Esc hides the bar and leaves LocalPilot running with a tray icon. The bar's menu opens the full window or setup.
- Enter now acts when the key is released. Before, releasing the key could look like the user taking over.

| Check | Result |
|---|---|
| Bar on screen (`out/bar-results/bar-tests.txt`), practice windows, real keys, test audio | 12/12 |
| Policy, direct, natural commands, setup, shortcut, Guard | all pass |
| Full window on screen (`out/bar-results/on-screen-tests.txt`) | 15 passed, then pointing by picture timed out while another copy was open |
| Pointing by picture, model only (`out/bar-results/model-tests-picture.txt`) | 9/9 |

**Not tested:** real apps, a real microphone, and Ctrl+Alt+Space itself, which another open copy was using.

Build: `Build.ps1 -RuntimeRoot ./out/LocalPilot -Flavor Next -Slot bar -ModelRoot ./out/models`. The earlier desktop shortcut is saved in `out/shortcut-backup`.

## Mic, conversation and goals (out/LocalPilot.voice)

- One tap starts a conversation. The bar listens again after each result, and stops after ten quiet seconds, a second tap, Esc, Stop or typing.
- A tap while the mic is opening no longer closes it. The speech worker (`Recognizer.cs`) stays loaded between phrases and closes after five idle minutes.
- **Changed safety detail:** while the bar has focus, mouse *movement* alone no longer cancels a request that has not been approved yet. Any key, click or focus change still does. After an approval every input still cancels, as before. If another app was in front, the bar asks before running the words.
- A goal shows its visible steps in one review (up to six, nothing after a button or tab). Each is still checked before and after. If the window rearranges, the rest is reviewed again.
- Ctrl+Shift+Space also opens the bar. While LocalPilot runs, other apps do not receive that shortcut. Esc twice within a second stops a task from any app.

Report and results: Skydive comparison (`out/Skydive-comparison.md`). Build with `-Slot voice`. On-screen checks: `BuildOnScreen.ps1 -Slot voice`, then `OnScreen.exe --bar-mix-test`, `--bar-mic-test` (add `--stress`), `--bar-goal-test` or `--bar-screen-test`.

### Changing a task while it runs

`Corrections.cs` holds the wording rules (no model) and a second listener that runs only during a task. Every changed task goes through the normal path and its own review. The old task must have ended before the new one starts. Stopping while the local model loads no longer restarts the load. On-screen check: `OnScreen.exe --bar-change-test`.

### One task in two windows

`TwoApps.cs` reads the wording (no model for exact requests) and runs both parts from one review. Exact names are found by app or title, and must match one open window. All steps are worked out before the review. The second window gets focus only if there was no input since the approval. A button result that cannot be read back brings a second review. Copying a field uses one extra read in the observer worker, with the same limits as typing. On-screen check: `OnScreen.exe --bar-apps-test`.

### Show me how

`Lesson.cs` reads the wording, works out the steps and watches for each one to be done. `Sketch.cs` draws the notes in a layered window that the mouse passes through and that never takes focus. Neither file can send input. Exact names need no model; free wording uses the goal planner. A step counts as done when Windows reports the new state, or when the user's own click lands on the marked button. "Do it for me" starts the ordinary task with its ordinary review. On-screen check: `OnScreen.exe --bar-lesson-test`. Pictures without showing anything: `--bar-lesson-pictures`. Free wording: `--model-test lesson`.

Also fixed: spoken requests skipped the free-wording check for two windows, because speech passes an already parsed command.

## Installed apps and WhatsApp messages (out/LocalPilot.chat)

**Cause:** "whatsapp" meant the website, which this offline build blocks. The app never looked at what is installed, and "open WhatsApp and send ..." was not read as one task.

- `InstalledApps.cs` reads the Start menu list and opens an app by its own entry. Uninstallers, consoles, scripts, web links, browsers and browser-made site apps are left out. Two matches bring a question.
- `ChatTask.cs` reads the wording (English, Hinglish, Hindi, Gujarati) and picks the chat. No model is used.
- `ChatPage.cs` finds the chat, types and sends, in a separate worker (`--chat-worker`). `Uia.cs` declares the newer accessibility library that ships with Windows, because the older one sees almost nothing in WhatsApp.
- `Chat.cs` runs the steps, the notice and the questions.

**Changed safety rule, at the user's request:** a message that names WhatsApp, the person and the words is sent without an approval. This applies only to the installed WhatsApp Store app, checked by its signed package folder. `Desk.Block` and `ActionAgent.Refuse` are unchanged, so every other Send button in every app stays blocked.

What stays in place for this path:

- A three second notice names the chat and the words. Esc, any key, any click or another window in front stops it. Mouse movement alone does not.
- Just before Send, the chat name and the words are read back from WhatsApp and must match.
- Send is pressed once. If the message box does not empty, it says so and does not try again.
- Unsent words already in the chat are never changed.
- A similar name is only offered. "Yes" or the name, spoken or typed, picks it, and the notice still follows.
- A name confirmed with "yes" is remembered until LocalPilot quits, in memory only. Stopping its notice forgets it.
- A single search result that contains the name as a whole word is used, for example "Nisha" for "Nisha Mehta".
- An approval is still needed when WhatsApp is not named, when the words only describe a message ("a birthday message"), or when it is unclear where the name ends.

On-screen check: `OnScreen.exe --bar-chat-test`. It uses a pretend chat page (`Tests/ChatPage.html`) in a separate Edge window with a temporary profile and no network.

**Not tested:** sending in the real WhatsApp, its search results, and a real microphone. WhatsApp must be signed in and set to English, because the controls are found by their English names.

Build with `-Slot chat`. Results: Skydive comparison (`out/Skydive-comparison.md`). The earlier desktop shortcut is saved in `out/shortcut-backup`.
