# LocalPilot

**A private voice and typing helper for Windows. It runs on your own PC, with no account, API key or subscription.**

Type or speak in English, Hindi or Gujarati. LocalPilot can open apps, find and use controls in a window you choose, set a timer and answer simple questions. Speech recognition and answers work without the internet.

### [⬇ Download LocalPilot for Windows](https://github.com/Parth369000/LocalPilot/releases/latest)

![LocalPilot shows the exact step and waits for you to approve it](docs/images/review.png)

## Install

1. **Download** `LocalPilot-0.9.0-windows-x64.zip` from the [latest release](https://github.com/Parth369000/LocalPilot/releases/latest). It is about 950 MB because the speech and answer models are inside.
2. **Extract it.** Right-click the ZIP and choose **Extract All**. Do not open the app from inside the ZIP.
3. **Open `LocalPilot.exe`** in the new folder. Choose **Use typing only**, or pick a microphone and allow voice.

There is no installer. To remove LocalPilot, delete the folder. Your settings are in `%LOCALAPPDATA%\LocalPilot`.

**You need** 64-bit Windows 11, about 2 GB of free space and the free [Microsoft Visual C++ runtime](https://aka.ms/vs/17/release/vc_redist.x64.exe). Many PCs already have it, and LocalPilot tells you if yours does not.

**Windows may warn you** that the publisher is unknown, because LocalPilot is not code-signed. First check that your download is genuine. This command must show the same code as the release page:

```powershell
Get-FileHash .\LocalPilot-0.9.0-windows-x64.zip
```

## Try these first

LocalPilot opens as a small bar. To learn safely, click **⋯**, open the full window and choose **Practice**. It only changes its own test controls.

| Type or say | What happens |
| --- | --- |
| `open Calculator` | Opens the app |
| `open Notepad then maximize it` | Shows both steps, then does them after you approve |
| `set a timer for five minutes` | Starts a timer inside LocalPilot |
| `calculate (12 - 2) * 3` | Answers on your PC |
| `think through how to organize a small project` | Uses the local model for a longer answer |
| `where is Focus mode` | Points to that control in the window you chose |
| `बढ़ाओ पर क्लिक करो` or `વધારો પર ક્લિક કરો` | Clicks **Increase** in the practice window |

## Stay in control

- **The microphone is off** until you allow it.
- **Changes in your apps are shown first** and wait for your approval. Password and other sensitive fields are blocked where Windows identifies them.
- **WhatsApp is the exception.** If you name WhatsApp, a person and the words to send, LocalPilot sends the message after a three-second notice, without asking again. Press Esc during the notice to cancel.
- **Stop** appears whenever LocalPilot is working. You can also press Esc twice quickly from any app.
- **No telemetry.** LocalPilot has no server. The download version does not open websites, but apps you open can still use the internet.

## Known limits

- This is an early version, tested on one Windows 11 PC. Speech has been tested mostly with recorded audio.
- English speech can miss a word in a long sentence. Short commands work best.
- The local model is small and can be wrong. Check important answers.
- Some apps do not describe their buttons to Windows, so LocalPilot cannot use them.

## Get help or take part

- [Report a problem or ask for a feature](https://github.com/Parth369000/LocalPilot/issues/new/choose)
- [Contribute](CONTRIBUTING.md)
- [Technical details, privacy and full limits](docs/DETAILS.md)

## Build from source

You need Windows 11 and PowerShell. No Visual Studio is needed. The release folder supplies the models and libraries, and the build checks all 69 files.

```powershell
.\Build.ps1 -RuntimeRoot 'C:\path\to\LocalPilot-0.9.0-windows-x64' -Flavor Offline
```

## License

LocalPilot's own code is under the [MIT License](LICENSE). The models and libraries keep their own licenses, listed in [THIRD-PARTY.txt](THIRD-PARTY.txt).
