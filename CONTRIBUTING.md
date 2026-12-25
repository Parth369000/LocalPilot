# Contributing

Thank you for helping. Bug reports, tests on other PCs, and Hindi and Gujarati corrections are all useful.

**Report a bug.** Use the [bug form](https://github.com/Parth369000/LocalPilot/issues/new/choose). Leave out private messages, names and screenshots of personal windows.

**Change the code**

1. Build it as shown in the [README](README.md#build-from-source).
2. Keep each pull request to one change, and add a check that fails without it.
3. Run these from the build folder. Each one writes a report beside `LocalPilot.exe`, and none uses the microphone or your apps.

```powershell
foreach ($t in 'policy','direct','setup','planner') { (Start-Process .\LocalPilot.exe "--$t-test" -Wait -PassThru).ExitCode }
```

Four zeros mean every check passed. Then run `.\Guard.ps1` in the source folder.

**Please keep the safety rules.** Changes must not weaken Stop, the review step, sensitive-field blocking or the check that a window has not changed. LocalPilot itself must not download anything or send data anywhere.
