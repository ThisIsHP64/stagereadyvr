# StageReadyVR

A VR public speaking trainer for the PICO 4. The speaker picks a conference room (up to 10 listeners), a university classroom (up to 25) or an auditorium (up to 40), chooses an audience of 5 or more, and presents. Speech, head movement and delivery are tracked during the session, and a coaching report is shown at the end.

## Requirements

| Tool | Version |
| --- | --- |
| Unity Editor | 2022.3.62f3 (LTS) with the Android Build Support module (OpenJDK and Android SDK and NDK Tools) |
| Git LFS | any recent version, required before cloning |
| PICO SDK | 3.4.0, downloaded manually (see below) |
| Headset | PICO 4 with developer mode enabled |

## Getting started

1. Install Git LFS and run `git lfs install` once. Large assets (models, animations, light maps, textures) are stored in LFS, and without it you will get tiny pointer files and broken assets.
2. Clone the repository and let LFS finish pulling. The first clone is several GB.
3. Install the PICO SDK as described in the next section. Do this before opening the project.
4. Open the folder in Unity Hub with editor version 2022.3.62f3.
5. Build the scenes once: `StageReadyVR > Build Main Menu`, then `StageReadyVR > Build Session Scenes`.
6. Switch the build target to Android (File > Build Settings).
7. Enter the API keys once (see "API keys").

## PICO SDK setup

The PICO Unity Integration SDK is proprietary. Its license forbids redistribution without written permission from PICO, so it is deliberately **not** in this repository. Every developer installs it locally, and the project references it by a relative path so the setup is identical on every machine.

1. Download the **PICO Unity Integration SDK 3.4.0** from the PICO developer site: https://developer.picoxr.com/resources/
2. Unzip it so that `package.json` sits directly inside this exact folder, at the project root:

   ```
   ThirdParty/PICO-3.4.0/package.json
   ```

3. Open the project. `Packages/manifest.json` points at it with `"com.unity.xr.picoxr": "file:../ThirdParty/PICO-3.4.0"`.

`ThirdParty/` is gitignored. If Unity reports that it cannot resolve `com.unity.xr.picoxr`, the folder is missing or misnamed. If the SDK is ever upgraded, change the folder name and the path in `Packages/manifest.json` together and commit that change.

## Session flow

1. **Home:** Start Session, or Files and Speaker Aids. The home screen also shows whether the API keys are set.
2. **Venue:** Conference Room, University Classroom or Auditorium. Each button shows its capacity.
3. **Setup:**
   - Length: 2, 5 or 10 minutes, or anything from 1 to 10 on the slider. Sessions are capped at 10 minutes.
   - Audience size: 5 up to the venue's maximum. The choice is kept when you switch venues if it fits.
   - Audience behaviour: Supportive, Mixed or Distracting.
4. **Review:** a summary of everything above plus the three speaker aids. Change files opens the import screen; Begin loads the venue.
5. **Session:** the speaker is placed at the front of the room facing the audience, whatever their physical position in the playspace, after a short countdown.
6. **Results:** the dashboard shows a 1 to 5 star level and the seven scores. A retries the session and B returns to the menu.

All choices are kept between launches. The menu is built by `StageReadyVR > Build Main Menu` (`Assets/Editor/MainMenuBuilder.cs`), and the venues are prepared by `StageReadyVR > Build Session Scenes` (`Assets/Editor/SessionSceneBuilder.cs`), which also sets the build scene list. Both can be re-run safely.

## Scoring

Every score is 0 to 100. A score that could not be measured shows N/A and is left out of the overall level instead of counting as zero.

| Score | Rule | Weight |
| --- | --- | --- |
| Pace | 100 at 120 to 160 words per minute, falling linearly to 0 at 80 and at 200. Uneven pacing (spread of the 10 second pace) costs up to 20 points. | 15% |
| Filler control | 100 minus 10 per filler per 100 words, never below 0. Fillers are true disfluencies only: um, uh, er, ah, hmm, "you know", "I mean". | 15% |
| Audience facing | Percent of speaking time the head points within 30 degrees of a listener. Head direction stands in for gaze. | 15% |
| Volume | Up to 70 points for the average speaking level being in the target band, plus up to 30 for keeping it steady. | 10% |
| Composure | 100 while head motion stays under a calm baseline of 20 degrees per second, falling to 0 at four times that. | 15% |
| Conceptual continuity (CCS) | Rated by GPT from the transcript: are ideas linked by clear bridges? | 15% |
| Curiosity closure (CCI) | Rated by GPT from the transcript: are the questions and promises the speaker raises answered? | 15% |

The level is `floor(overall / 20) + 1` stars, from 1 to 5. The rules live in `Assets/Scripts/Scoring/PosterScoring.cs` and are covered by unit tests.

## API keys

Speech transcription uses AssemblyAI and coaching uses OpenAI. Each key is entered once and kept on the device in app-private storage, `Application.persistentDataPath/config/api_keys.json`. It is never in the project, in git or in the APK. There are three ways to enter the keys:

1. **Upload page (the headset):** open Files and Speaker Aids in VR, browse to the address shown from a laptop on the same Wi-Fi, type the PIN, open "Api keys (one time setup)", paste the keys and save. A blank field keeps the saved key. The page reports only whether each key is set, never the key itself.
2. **Editor:** `StageReadyVR > API Keys` saves the keys for Play mode on this computer. Exported `ASSEMBLYAI_API_KEY` and `OPENAI_API_KEY` environment variables are used as a fallback.
3. **USB:** write the file yourself and push it:

   ```
   {"assemblyai":"<key>","openai":"<key>"}
   ```

   ```
   adb push api_keys.json /sdcard/Android/data/dev.gearturner.stagereadyvr.mictest/files/config/api_keys.json
   ```

Without keys a session still runs, and the scores that need no transcript (audience facing, volume, composure) are still given. The review screen warns when keys are missing.

Security notes: this app runs on a single managed headset and is not distributed, so the keys are stored on that device. Anyone with that device or with `adb` access to it can read them, so use keys with a spending limit and revoke them if the headset leaves your control. Keys sent from the upload page cross the local network once, in plain HTTP, protected by the PIN; do it on a network you trust. A build fails on purpose if a key file or a relay config sits in a `Resources` folder (`Assets/Editor/SecretsBuildGuard.cs`).

The relay in `RelayServer/` is optional. It keeps the keys on a laptop instead of the headset (`node --env-file=.env stageready-live.mjs`, with `.env` gitignored). Run its tests with `cd RelayServer && node --test`.

## AssemblyAI speech transcription

Speech transcription uses AssemblyAI's realtime WebSocket service. The project sends microphone audio as mono 16 kHz PCM and passes interim and finalized turns into `SpeechAnalyzer`, which calculates word count, pace, filler words and pauses for the feedback dashboard. The headset needs an internet connection while a presentation is running. If the key is missing, the microphone is unavailable or the connection fails, the session continues without transcription and logs a warning.

## Importing files

A speaker can send three kinds of file to the headset over Wi-Fi. The upload page asks which kind each file is; nothing is guessed from the name.

| Kind | Formats | Used for |
| --- | --- | --- |
| Presentation slides | `.pdf` | Projected on the screen behind the speaker. The right trigger or Page Down advances. |
| Index cards | `.txt` or `.pdf` | Held at chest height, one card at a time. In a `.txt`, a line of `---` (or `===`) starts a new card; without such lines, each blank line does. `- ` and `* ` lines become bullets. |
| Script | `.txt` or `.pdf` | Held at chest height as pages. Text is paginated to fit the page. |

Files and Speaker Aids (from the home screen, or Change files on the review screen) opens the import screen. It shows the address and PIN, the API key status, and a list of imports where Up and Down move the highlight and Delete file removes the highlighted file (press twice to confirm). The screen is built together with the menu by `StageReadyVR > Build Main Menu`.

### Speaker aids: slides, teleprompter and held notes

A session can use three aids at once, each chosen on the import screen with its own `<` and `>` buttons, which step through none and every file that fits:

| Slot | Takes | Shown as |
| --- | --- | --- |
| Slides | Presentation `.pdf` | Projected on the screen behind the speaker |
| Teleprompter | Script `.txt` | Scrolling text at eye level ahead of the speaker. Change pace sets its starting speed. |
| Held | Index cards or a script (`.txt` or `.pdf`) | Held cards or pages at chest height |

A PDF script can only be held, because a PDF page is an image and cannot reflow to scroll. The same script can be in both the teleprompter and held slots.

**Held notes** (`Assets/Scripts/Notes/HeldNotes.cs`) float about 40 cm in front of the speaker and 35 cm below eye level, tilted toward the eyes. They follow the body, not the gaze: looking up at the audience or down at the notes never moves them, and they only swing around once the speaker turns more than about 35 degrees. PDF notes render with the same page renderer as the projector; in the editor they show as placeholder pages.

**The teleprompter** (`Assets/Scripts/Notes/Teleprompter.cs`, based on Lucas Deutsch's prototype) is placed once when the session starts, at eye level 1.8 m ahead, facing the speaker. It stays there, so reading it means looking out at the room. The script scrolls past a reading band at a set pace in words per minute (140 by default, 60 to 220), and the last speed is remembered.

Controls, all on the left controller, only while the session is running and not paused:

| Input | Held notes | Teleprompter | Desktop keys |
| --- | --- | --- | --- |
| Flick stick right / left | Next / previous page | Jump 3 lines forward / back | `.` / `,` |
| Flick stick up / down | | 10 wpm faster / slower | Up / Down |
| Click stick | | Pause / resume | Space |

The notes hide when the feedback dashboard appears. They are added to the three session scenes by `StageReadyVR > Add Speaker Notes To Session Scenes` (`Assets/Editor/SpeakerNotesBuilder.cs`), which can be re-run safely.

How it works:

1. A screen with an `ImportController` (`Assets/Scripts/Import/`) calls `BeginImport()` and shows `Url` and `Pin` to the user.
2. On a laptop or phone on the same Wi-Fi, the user opens the URL, types the PIN, chooses the kind, picks a file and uploads it.
3. The file is validated and saved under `Application.persistentDataPath/Imports/`. The controller raises `Imported` or `Failed` with a message that is safe to show.
4. `EndImport()` stops the server. It also stops on disable and when the headset sleeps.

Reading the files back goes through `ImportStore` (`List`, `TryReadText`, `GetPresentationPath`, `GetPdfPath`, `GetActive(slot)`, `SetActive(slot, id)`, `Delete`).

Limits: `.txt` must be UTF-8 and non empty, up to 1 MB. `.pdf` must be a real PDF, up to 25 MB. A presentation must be a `.pdf`. Anything else is refused with a clear message.

Security notes: the server only listens while an import screen is open, every upload needs the per-session PIN (5 wrong tries lock it), and requests with an unexpected `Host` or `Origin` are rejected. Files are stored under generated names, never the uploaded name. The transfer is plain HTTP on the local network, so the PIN and file are not encrypted in transit. Use it on a network you trust.

Run the unit tests (scoring, settings, key storage, import, the menu and venue scenes) with:

```
Unity -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testResults Builds/test-results.xml
```

## Project layout

| Path | Contents |
| --- | --- |
| `Assets/Scripts/` | Runtime code: session flow, audience, speech analysis, coaching, feedback dashboard, head tracking, controller input |
| `Assets/Editor/` | Editor tooling, including the command line build (`PicoBuild.cs`) |
| `Assets/MainMenu.unity` | Entry scene |
| `Assets/Lecture hall_Auditorium/`, `Assets/Nimikko_UniversityClassroom/`, `Assets/Conference Room 01_V2/` | Practice environments |
| `Assets/characters/`, `Assets/npc_casual_set_01/`, `Assets/state_animations/`, `Assets/sitting_animations/` | Audience models and animations |
| `Packages/` | Package manifest and lock file |
| `ThirdParty/` | Local only, holds the PICO SDK (gitignored) |

## Building for the PICO 4

From the editor, use File > Build Settings with Android selected, or run the scripted build from a terminal:

```
Unity -batchmode -nographics -quit -projectPath . -buildTarget Android \
      -executeMethod PicoBuild.BuildAndroid -buildOutput Builds/StageReadyVR.apk
```

The build uses the scenes enabled in Build Settings and exits non zero on failure. Without signing variables it signs with the Android debug keystore and logs a warning. For a release build, set all four of these environment variables (setting only some of them fails the build on purpose):

| Variable | Meaning |
| --- | --- |
| `STAGEREADY_KEYSTORE_PATH` | absolute path to the keystore file |
| `STAGEREADY_KEYSTORE_PASS` | keystore password |
| `STAGEREADY_KEY_ALIAS` | key alias |
| `STAGEREADY_KEY_PASS` | key password |

Keystores (`*.keystore`, `*.jks`) and the built `.apk` files are gitignored. Install a build with `adb install -r Builds/StageReadyVR.apk`.

## Contributing notes

- Do not commit `Library/`, `Builds/`, `.apk` files, keystores or anything containing keys. The `.gitignore` covers these, but check `git status` before committing.
- Commit `.meta` files together with their assets, since Unity uses them to keep references intact.
- Keep machine specific paths out of `Packages/manifest.json` and `ProjectSettings/`.
