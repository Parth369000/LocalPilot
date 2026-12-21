# LocalPilot 0.8 for Windows

**Source candidate. Unbuilt and untested.** LocalPilot takes typed or spoken requests, inspects a selected window and can perform a limited set of Windows actions. It has no general-purpose video model, no model-directed input and no hosted AI requirement. Keep a working 0.7 installation separate until the [acceptance plan](TEST-PLAN.md) passes.

## What changed

- English, Hindi and Gujarati speech use separate local recognizers. Preview words never launch tasks. Same-phrase corrections can replace a complete instruction. A clear new correction can supersede a prior request in a hands-free session. If the previous task is busy, the app cancels pending work and asks you to check what already happened.
- Choosing a window authorizes inspection of its accessible labels and states. Optional Windows OCR adds text and geometry for the same window. Questions use a bounded snapshot. Some selection questions use state directly. Other answers use the local Qwen text model. Model replies can be wrong and have no authority to act.
- Guidance can highlight visible text or a uniquely aligned control. An exact accessible label and a fresh identity check are required for changes. Spatial hints and OCR-only matches cannot authorize input. Multi-step plans recheck each control, act once, then read back the result. Practice has specific counter verification. For a general button click, a changed screen is only evidence of a change. The app reports the effect as unverified.
- Unrecognized input stays local. Web requests, new notes, VS Code startup and changes in ordinary apps have a separate review step. Known sensitive controls are blocked. Automatic practice actions are confined to the dedicated voice exercise. Explicit fixed app launches and window management can still happen without a second prompt.

## Build requirements

Use an interactive Windows 11 x64 desktop, a normal user account, PowerShell and the Microsoft .NET Framework 4.8 x64 compiler. The build expects `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`, WPF, WinForms, System.Speech, UI Automation, System.Runtime.WindowsRuntime, netstandard facades and Windows metadata in `%WINDIR%\System32\WinMetadata`. A modern dotnet SDK alone does not supply that layout. Windows OCR needs a supported installed OCR language. English synthetic tests also need suitable Microsoft speech components. The optional desktop shortcut uses Windows Script Host. No GPU, API key, service account, subscription or local server is required.

**A source-only checkout cannot build by itself.** Provide an already trusted, extracted LocalPilot Studio 0.7 runtime directory. [runtime.lock](runtime.lock) enumerates the 69 required runtime files by relative path and SHA-256, derived from the 0.7 package manifest. These records are build inputs, not release verification or a source-authenticity guarantee. The supplied build checks copied bytes against them. It performs no network requests. There is no bundled dependency installer or reproducible upstream download recipe.

| Required local input | Purpose |
| --- | --- |
| NAudio.Core and NAudio.WinMM 2.2.1 | WinMM input at 16 kHz, mono PCM16 |
| Speech | CPU ONNX Runtime, managed dependencies, NeMo features, vocabulary files and int8 English NVIDIA Conformer, Hindi and Gujarati AI4Bharat IndicConformer models |
| Language | CPU ONNX Runtime, MiniLM-L6-v2 model and vocabulary for optional Find suggestions |
| Brain | llama.cpp CPU runtime, its DLLs and Qwen3-0.6B Q8 GGUF for local text answers |

Keep the separate native libraries in their respective directories. See [THIRD-PARTY.txt](THIRD-PARTY.txt) for component versions, public source references and licensing notes. The application, voice worker and matcher are built here. The upstream llama.cpp runtime is a prebuilt external input. Allow roughly 1 GB of space for the additional build output plus working memory. Recognition runs only in a requested session. Qwen uses four CPU threads, a 2,048-token context and at most 112 generated tokens per answer. No local performance numbers have been measured for 0.8.

## Build and start after authorization

Run these commands from the repository root **only after approving the local build and launch**. Adjust the sibling runtime path if needed. These are instructions, not a record of commands already executed.

```powershell
.\Build.ps1 -RuntimeRoot '..\LocalPilot-Studio-0.7'
```

The script refuses an existing `out\LocalPilot` directory. Keep a prior build elsewhere. A failure can leave partial output. Do not run it. Check the first error, move the partial folder aside and retry with a complete trusted runtime. The script rebuilds Voice.exe and Match.exe with the separate helper scripts. It builds the unsigned WPF app last.

```powershell
Start-Process -FilePath '.\out\LocalPilot\LocalPilot.exe'
```

Keep the output tree together. Multiple running copies can compete for hotkeys. Use the shortcuts actually shown in the footer. No installation, autostart or elevation is required. Creating a desktop shortcut is a separate optional action in Setup.

## First session

1. Choose **Use typing only**, or choose a microphone and language and explicitly allow voice. The Setup microphone test listens for up to eight seconds. It never submits commands. The 0.8 preference file is separate from 0.7. Reopen Setup to change or revoke voice access.
2. Choose **Practice**. Review the prefilled checkbox and counter steps. Cancel should leave both untouched. On a fresh run, approving once should produce Focus mode On and Count 1. Use **Voice test** in Direct to try “click increase” in an isolated practice window. That exercise explicitly allows practice actions even if Auto actions is off.
3. For an ordinary app, choose a visible restored window in Direct or Window explorer. Type a task and press Enter in Direct. Use Ctrl+Enter in other modes. Try `where is Zoom in`, `ask window which options are checked?`, or `click Zoom in` if that exact button exists. Select a new target to work in a different app. `switch to Notepad` changes focus but does not transfer screen consent.
4. For combined vision and controls, click **Screen off** and confirm the named window for up to 60 seconds. The screen indicator shows the app and remaining time. Snapshots are taken on demand, including step checks. Try `where is the button below Display` with a suitable layout. In Ask AI, ask a question about visible words. **Read text** is a separate one-time OCR request. Double-clicking an OCR line requires a fresh authorized read. **Live text** is a separate periodic OCR mode lasting up to a minute. **Follow controls** polls accessibility data without pixels.
5. In Direct, enable **Auto actions** if desired. It starts off. Use **Speak** or F4 for one phrase, or **Hands-free** for 60 seconds. Ctrl+Alt+Space starts hands-free in Direct when available. Ctrl+Alt+K normally brings back Direct. Try “open calculator, no actually open notepad” before pausing. In the same hands-free session try “where is Quiet hours” and then “turn it on” within 40 seconds. An ordinary control change still requires review. Reviews end voice capture.
6. Use **Stop** or the displayed global stop chord, normally Ctrl+Alt+F8, F9 or F10. Escape stops locally in the main app. In command modes say “stop”, “रुको” or “રોકો”. **Pause keeps the microphone on** for resume or stop. In Dictate, speech is literal, including the word stop. Use the button or key there. Stop cannot undo a request Windows already received. Mouse or keyboard input can interrupt recognition or pending actions, including a manual Finish during speech. Inspect the app before retrying.

Select one speech language per utterance. Hindi examples include “फोकस मोड चालू करो” and “बढ़ाओ पर क्लिक करो”. Gujarati examples include “ફોકસ મોડ ચાલુ કરો” and “વધારો પર ક્લિક કરો”. The interface is in English. Spoken labels, grammar, OCR coverage and accuracy differ across languages. Dictate inserts one reviewed line into a selected empty, accessible edit field and does not press Enter.

## Data and cost boundaries

- The app has no paid AI backend, telemetry endpoint or model download path. Speech, OCR, matching and inference are local. Audio, screenshots, text and model prompts are processed in memory and local process pipes. Normal app use does not intentionally write a transcript or image history. Text can remain in the editor and on screen. Windows memory, crash reporting and the behavior of other applications are outside this guarantee.
- Preferences under `%LOCALAPPDATA%\LocalPilot\preferences-08.txt` store the language, consent and approved device name. Use typing only to revoke consent. Removing this file after closing the app resets setup. Stop disconnects the window and cancels pending operations. The interface does not authenticate speakers.
- Choosing a window can expose names and states. Pixel access covers the entire selected window, even if partly covered. Password-control detection is best effort. Avoid sensitive content. A 60-second grant is bound to the window, title and process. A page change within the same window and title can still change the visible data. Stop before navigating to sensitive material.
- Explicit reviewed searches open Google or YouTube in a browser. Other supported sites include Gmail, Maps, Google Drive, GitHub, WhatsApp Web, ChatGPT and Claude. The browser sends the destination URL including any query, normal headers, IP address and applicable cookies. Browser history and account activity may sync. No audio or screen image is attached. LocalPilot does not read search results back from the provider. Browser usage, site plans, network charges and other applications’ background activity remain subject to their own settings and terms.
- File search scans names under Desktop, Documents, Downloads and Pictures. A file choice reveals it in Explorer. Approved notes create new UTF-8 files under Documents in LocalPilot Notes. Redirected or cloud-synced folders, browsers and other launched apps can transfer data independently. Do not use private material in test scenarios.

## Status, tests and limitations

Only source and dependency inspection was performed for this candidate. **No 0.8 build, script, executable, unit test, live speech, OCR, UI automation, runtime hash verification or ordinary-app trial has been run.** Earlier 0.7 results do not certify this version. [TEST-PLAN.md](TEST-PLAN.md) lists the approval sequence, isolated fixtures, manual trials, expected outcomes and release gates. Test modes can write reports adjacent to the executable. The layout preview can show the selected device name. Keep all generated output private. The policy checks use synthetic data and the integration checks can open and operate disposable windows.

This is a Windows helper with bounded commands. It cannot interpret arbitrary video, icons, canvas controls or every layout, reason reliably across apps without a selected target, complete arbitrary multi-app goals, or guarantee desktop effects. It declines ambiguous matches, unsupported patterns and changed controls. OCR conflicts can block a correct action. The local text model is small and can hallucinate. The reviewed workflow uses up to six different, initially visible controls with only a final button click. Actions already invoked are never automatically retried. Check results manually if readback fails.

## Rights and distribution

No application-wide license was provided. Keep this private until the owner establishes the rights and selects any license. [NAudio-license.txt](NAudio-license.txt) preserves the upstream notice. Runtime licenses and model cards are external inputs. The supplied provenance list is inherited, not a legal review. Verify all upstream terms, attribution and redistribution rights before sharing binaries, weights or test audio. No model weights, captured samples, third-party executables or credentials belong in this repository.

