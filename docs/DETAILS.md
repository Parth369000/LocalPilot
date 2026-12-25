# LocalPilot 0.9 details

An offline voice and typing assistant for Windows, with local speech recognition for English, Hindi and Gujarati. It answers questions, opens apps, works controls in a window you choose and checks the result. Speech and answers run on your own PC. No API key is needed.

This page holds the technical details. To install and try LocalPilot, start with the [README](../README.md).

**This repository holds source code only.** The models and runtime libraries come in the release ZIP. See [Build requirements](#build-requirements).

## Offline candidate · 25 December 2026

The offline build is made with `-Flavor Offline`, as shown below. This separate build blocks website requests, browser searches and explicit Chrome or Edge launches. The existing standard build and its browser review flow are unchanged. The examples below involving online services apply to the standard build. Windows and third-party applications can still communicate independently. LocalPilot does not impose network restrictions on other programs.

In Direct, try “think through how to organize a small project” or “calculate (12 - 2) * 3”. With a window selected, try “how many buttons are visible?”, “which checkboxes are off?” or “which button is below Quiet hours?”. Relative locations are for guidance. In Practice, try “first turn on Focus mode, then click Increase”. Check all suggested controls before confirming.

The candidate matched 10 of 10 original and 17 of 20 additional synthetic English commands. Three additional phrases still needed help. The [offline verification report](../OFFLINE-UPGRADE.md) records the exact test scope and limitations. The prior build results below are historical.

Build a fresh copy into an unused output with `powershell -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1 -RuntimeRoot .\out\LocalPilot -Flavor Offline`. The build verifies the same 69 local runtime files. Normal answers use up to 112 generated tokens. “Think through” allows up to 512 tokens including the model's internal processing. Both use the same local model.

**Standard build for Windows 11 x64.** After building, open `out\LocalPilot\LocalPilot.exe`. Keep the entire output directory together. Close other versions before starting so they release the global shortcuts. Choose typing only or explicitly allow a microphone. The built app needs no API key or installation.

## Live microphone check

Click **Voice test** in the top right when ready. The microphone stays off until you start. With English selected, say “click Increase” once after the practice window appears and the strip shows Listening. Leave the practice window in front and the mouse and keyboard still. For Hindi say “बढ़ाओ पर क्लिक करो” and for Gujarati say “વધારો પર ક્લિક કરો”. The dedicated exercise enables automatic steps only on its own controls. A pass requires a dispatched Increase action and a verified change from 0 to 1. The app then turns off the microphone. If any check fails, review the status or press Stop. The hands-free limit is 60 seconds.

Setup → Test microphone transcribes one phrase and does not perform a task. The input hint is based on the selected device’s actual stream. A nonempty fragment or a timed-out utterance cannot pass the test. When starting with Ctrl+Alt+Space, release all three keys and wait for the strip before speaking. The Ctrl+Alt+F6 review path preserves quiet frames during the hold and never triggers a command on release.

## Try these first

| Goal | Example | What to expect |
| --- | --- | --- |
| Speak after setup | In Direct, turn on Auto actions and press Ctrl+Alt+Space | Up to one minute of hands-free listening. The floating panel shows the recognized words separately from the result. Use Edit words for typing. |
| Speak with pauses | Hold Ctrl+Alt+F6 in Direct, speak, release, check the text and press Enter | Requires voice consent and available keys. Always waits for Enter because releasing a key changes the Windows input state. The per-phrase limit still applies. |
| Ask for a search | “Search on YouTube for Gujarati songs” or “search for” followed by “how to make tea” | Edit the query before confirming. The destination stays fixed. No silent web search. |
| Recover an unfamiliar phrase | “I need an app for arithmetic” | With no target, a local model may offer Calculator. In the same hands-free session say “use suggestion” or select Review idea. Suggestions require a second review before changes. |
| Reuse the last phrase | “Search that” or “ask offline” after an unclear request | Only a recent pending phrase can be reused. The turn expires after 35 seconds, on Stop, on a new request or when input changes. |
| Ask the window | “What is selected?” or “where is Focus mode” | Reads accessible names and states. Optional pixels require a separate 60-second grant. Without a selected window, an explicit spoken control request from another app can offer that foreground window for review. |
| Work with a field | “Type Hello team into the Draft field” | Requires one accessible non-sensitive empty field. Reviews the exact text and verifies the result. Never presses Enter. |
| Use a visible region | “Scroll down one page”, “नीचे स्क्रॉल करो”, “ઉપર સ્ક્રોલ કરો” | Reviews a single accessible vertical region and checks the reported direction. Some browsers and custom controls expose no usable region. |
| Run a workflow | “Turn on Focus mode then click Increase” | Verifies each state. In Direct a newly revealed control requires separate review. Use the dedicated Voice test for isolated hands-free practice. |
| Arrange new apps | “Open Notepad then maximize it” or “open Calculator and Paint” | Review first. Only these three fixed Windows apps are supported for combined launches. Existing windows or unverifiable app identities stop the sequence. |
| Time a task | “Set a timer for five minutes”, “how much time is left”, “cancel timer” | One visual timer inside LocalPilot. Stop or exit cancels it. No background service or audible alarm. |

**If speech is cut off** — Isolated fragments such as “you” no longer replace a complete request in Direct. If the audio limit is reached during a sentence, edit the partial transcript or give a fresh instruction. No automatic action runs on an incomplete phrase. The recognizer handles steady low noise and can begin decoding during a pause. It waits for finalization and discards speculative results when speech resumes. Hardware gain, active background speech and the wrong language can still cause misses. In Dictate the words are literal.

**Recognition limits** — On this laptop, the ten-command English synthetic test passed eight routes directly. One Notepad phrase needed an extra app review after a phonetic match. One query misheard “green tea” as “green teeth”. Always check the editable search query before confirming. The test intentionally returns failure on these discrepancies. The full app is a local candidate, with no live microphone validation.

## Speech and screen behavior

- English, Hindi and Gujarati speech use separate local recognizers. Preview words never launch tasks. Same-phrase corrections can replace a complete instruction. A clear new correction can supersede a prior request in a hands-free session. If the previous task is busy, the app cancels pending work and asks you to check what already happened.
- Choosing a window authorizes inspection of its accessible labels and states. Optional Windows OCR adds text and geometry for the same window. Questions use a bounded snapshot. Some selection questions use state directly. Other answers use the local Qwen text model. Model replies can be wrong. For suggestions, MiniLM and a bounded Qwen fallback select from fixed app descriptions or current, named controls. They cannot execute model-generated commands.
- Guidance can highlight visible text or a uniquely aligned control. An exact accessible label and a fresh identity check are required for changes. Spatial hints and OCR-only matches cannot authorize input. Multi-step plans recheck each control, act once, then read back the result. Practice has specific counter verification. For a general button click, a changed screen is only evidence of a change. The app reports the effect as unverified.
- Unrecognized input stays local. Web requests, new notes, VS Code startup and changes in ordinary apps have a separate review step. Known sensitive controls are blocked. Automatic practice actions are confined to the dedicated voice exercise. Explicit fixed app launches and window management can still happen without a second prompt.

## Build requirements

Use an interactive Windows 11 x64 desktop, a normal user account, PowerShell and the Microsoft .NET Framework 4.8 x64 compiler. The build expects `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`, WPF, WinForms, System.Speech, UI Automation, System.Runtime.WindowsRuntime, netstandard facades and Windows metadata in `%WINDIR%\System32\WinMetadata`. A modern dotnet SDK alone does not supply that layout. Windows OCR needs a supported installed OCR language. English synthetic tests also need suitable Microsoft speech components. The optional desktop shortcut uses Windows Script Host. No GPU, API key, service account, subscription or local server is required.

**A source-only checkout cannot build by itself.** Extract the release ZIP and pass that folder as `-RuntimeRoot`. It holds the same 69 files as the older LocalPilot Studio 0.7 bundle. [runtime.lock](../runtime.lock) enumerates the 69 required runtime files by relative path and SHA-256, derived from the 0.7 package manifest. These records are build inputs, not release verification or a source-authenticity guarantee. The supplied build checks copied bytes against them. It performs no network requests. There is no bundled dependency installer or reproducible upstream download recipe.

| Required local input | Purpose |
| --- | --- |
| NAudio.Core and NAudio.WinMM 2.2.1 | WinMM input at 16 kHz, mono PCM16 |
| Speech | CPU ONNX Runtime, managed dependencies, NeMo features, vocabulary files and int8 English NVIDIA Conformer, Hindi and Gujarati AI4Bharat IndicConformer models |
| Language | CPU ONNX Runtime, MiniLM-L6-v2 model and vocabulary for optional Find suggestions |
| Brain | llama.cpp CPU runtime, its DLLs and Qwen3-0.6B Q8 GGUF for local text answers |

Keep the separate native libraries in their respective directories. See [THIRD-PARTY.txt](../THIRD-PARTY.txt) for component versions, public source references and licensing notes. The application, voice worker and matcher are built here. The upstream llama.cpp runtime is a prebuilt external input. Allow roughly 1 GB of space for the additional build output plus working memory. Recognition runs only in a requested session. Qwen uses four CPU threads, a 2,048-token context and at most 112 generated tokens per answer. No sustained performance or battery benchmark has been performed.

## Rebuild from source

To rebuild from this source, use Windows PowerShell in this directory. For a fresh source-only checkout use the command below.

```powershell
.\Build.ps1 -RuntimeRoot '..\LocalPilot-Studio-0.7'
```

For an existing 0.9 output, close 0.9 first and add `-Recompile` to recheck the existing dependencies and replace the three compiled executables. Without it, the script protects previous output. A failure can leave partial output. Do not run it. Check the first error, move the partial folder aside and retry with a complete trusted runtime. The script rebuilds Voice.exe and Match.exe with the separate helper scripts. It builds the unsigned WPF app last.

```powershell
Start-Process -FilePath '.\out\LocalPilot\LocalPilot.exe'
```

Keep the output tree together. Multiple running copies can compete for hotkeys. Use the shortcuts actually shown in the footer. No installation, autostart or elevation is required. Creating a desktop shortcut is a separate optional action in Setup.

## First session

1. Choose **Use typing only**, or choose a microphone and language and explicitly allow voice. The Setup microphone test listens for up to eight seconds. It never submits commands. The 0.9 preference file is separate from 0.7 and 0.8. Reopen Setup to change or revoke voice access.
2. Choose **Practice**. Review the prefilled checkbox and counter steps. Cancel should leave both untouched. On a fresh run, approving once should produce Focus mode On and Count 1. Use **Voice test** in Direct to try “click increase” in an isolated practice window. That exercise explicitly allows practice actions even if Auto actions is off.
3. For an ordinary app, choose a visible restored window in Direct or Window explorer. Type a task and press Enter in Direct. Use Ctrl+Enter in other modes. Try `where is Zoom in`, `ask window which options are checked?`, or `click Zoom in` if that exact button exists. Select a new target to work in a different app. `switch to Notepad` changes focus but does not transfer screen consent.
4. For combined vision and controls, click **Screen off** and confirm the named window for up to 60 seconds. The screen indicator shows the app and remaining time. Snapshots are taken on demand, including step checks. Try `where is the button below Display` with a suitable layout. In Ask AI, ask a question about visible words. **Read text** is a separate one-time OCR request. Double-clicking an OCR line requires a fresh authorized read. **Live text** is a separate periodic OCR mode lasting up to a minute. **Follow controls** polls accessibility data without pixels.
5. In Direct, enable **Auto actions** if desired. It starts off. Use **Speak** or F4 for one phrase, or **Hands-free** for 60 seconds. Ctrl+Alt+Space starts hands-free in Direct when available. Ctrl+Alt+K normally brings back Direct. Try “open calculator, no actually open notepad” before pausing. In the same hands-free session try “where is Quiet hours” and then “turn it on” within 40 seconds. An ordinary control change still requires review. Reviews end voice capture.
6. Use **Stop** or the displayed global stop chord, normally Ctrl+Alt+F8, F9 or F10. Escape stops locally in the main app. In command modes say “stop”, “रुको” or “રોકો”. **Pause keeps the microphone on** for resume or stop. In Dictate, speech is literal, including the word stop. Use the button or key there. Stop cannot undo a request Windows already received. Mouse or keyboard input can interrupt recognition or pending actions, including a manual Finish during speech. Inspect the app before retrying.

Select one speech language per utterance. Hindi examples include “फोकस मोड चालू करो” and “बढ़ाओ पर क्लिक करो”. Gujarati examples include “ફોકસ મોડ ચાલુ કરો” and “વધારો પર ક્લિક કરો”. The interface is in English. Spoken labels, grammar, OCR coverage and accuracy differ across languages. Dictate inserts one reviewed line into a selected empty, accessible edit field and does not press Enter.

## Data and cost boundaries

- The app has no paid AI backend, telemetry endpoint or model download path. Speech, OCR, matching and inference are local. Audio, screenshots, text and model prompts are processed in memory and local process pipes. Normal app use does not intentionally write a transcript or image history. Text can remain in the editor and on screen. Windows memory, crash reporting and the behavior of other applications are outside this guarantee.
- Preferences under `%LOCALAPPDATA%\LocalPilot\preferences-09.txt` store the language, consent and approved device name. Use typing only to revoke consent. Removing this file after closing the app resets setup. Stop disconnects the window and cancels pending operations. The interface does not authenticate speakers.
- Choosing a window can expose names and states. Pixel access covers the entire selected window, even if partly covered. Password-control detection is best effort. Avoid sensitive content. A 60-second grant is bound to the window, title and process. A page change within the same window and title can still change the visible data. Stop before navigating to sensitive material.
- Explicit reviewed searches open Google or YouTube in a browser. Other supported sites include Gmail, Maps, Google Drive, GitHub, WhatsApp Web, ChatGPT and Claude. The browser sends the destination URL including any query, normal headers, IP address and applicable cookies. Browser history and account activity may sync. No audio or screen image is attached. LocalPilot does not read search results back from the provider. Browser usage, site plans, network charges and other applications’ background activity remain subject to their own settings and terms.
- "Open" followed by a name also finds apps in this PC's Start menu, such as WhatsApp. Browsers, consoles and uninstallers are not opened this way.
- WhatsApp messages are the one case where LocalPilot presses Send without an approval step, and only when the request names WhatsApp, the person and the words. A three second notice comes first. LocalPilot reads chat names, the message box and the search box in the WhatsApp window for this. WhatsApp itself uses the internet to deliver the message.
- File search scans names under Desktop, Documents, Downloads and Pictures. A file choice reveals it in Explorer. Approved notes create new UTF-8 files under Documents in LocalPilot Notes. Redirected or cloud-synced folders, browsers and other launched apps can transfer data independently. Do not use private material in test scenarios.

## Status, tests and limitations

See [offline test results](../OFFLINE-RESULTS.md) and the [acceptance plan](../TEST-PLAN.md). See the follow-up section for microphone test status. The initial offline checks used no microphone, personal apps or real searches. Test switches can create reports next to the executable. Keep test data, screenshots, runtime files and reports private.

This is a Windows helper with bounded commands. It cannot interpret arbitrary video, icons, canvas controls or every layout, reason reliably across apps without a selected target, complete arbitrary multi-app goals, or guarantee desktop effects. It declines ambiguous matches, unsupported patterns and changed controls. OCR conflicts can block a correct action. The local text model is small and can hallucinate. The reviewed workflow uses up to six different controls with only a final button click. Direct can ask again when a later control becomes visible after a verified state change. Actions already invoked are never automatically retried. Check results manually if readback fails.

## License

LocalPilot's own source code is released under the [MIT License](../LICENSE).

That license does not cover the external runtime libraries and models. They keep their own licenses, listed in [THIRD-PARTY.txt](../THIRD-PARTY.txt). [NAudio-license.txt](../NAudio-license.txt) preserves the upstream NAudio notice. The provenance list is inherited, not a legal review. Verify all upstream terms, attribution and redistribution rights before sharing binaries, weights or test audio. No model weights, captured samples, third-party executables or credentials belong in this repository.
