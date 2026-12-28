# Privacy

Lightz, Camera, Mute! runs on your PC and talks to your lights, your Microsoft 365 account (only when you connect it) and GitHub (for updates). It has no accounts of its own, no analytics and no tracking. This page says what it reads, what it keeps and where, and where it connects.

This is a plain description of how the app behaves, not legal advice. If you use it at work, check with your own legal or compliance contact before turning on features that involve other people's meetings (see Transcripts below).

## What it reads

| What | Why | Needs |
| --- | --- | --- |
| **Which apps are using your microphone** (not any audio) | To turn the light red during a call | Nothing; it asks Windows which apps hold the microphone |
| **Your own Teams status** (presence), and setting it | To show it on the light, and to show Busy during calls | Connecting to Microsoft Teams (**Settings > Microsoft Teams**) |
| **Your own calendar**: times, titles, places, organizers and join links of your meetings | Meeting Alerts and the My Schedule Today panel | **Allow access** on the Meeting Alerts page |
| **The buttons of your Zoom or Teams meeting window** (their names and whether they're on), and which windows are Zoom or Teams meetings | To color the Meeting Controls deck (muted, camera on, hand up, sharing) and press its buttons | Meeting controls turned on (it is by default). Read on your PC with Windows UI Automation; nothing is sent or saved |
| **Transcripts Teams made of Teams meetings you were in** | To save a copy for you | Off by default. **Allow access** on the Transcripts page, plus approval from an administrator of your Microsoft 365 |

It can't read your mail, chats or files.

## What it keeps, and where

- **Settings:** in your Windows user's registry, under `HKEY_CURRENT_USER\Software\Krabbz9999\Blynclight App Control`. That includes the Meeting Controls deck's settings: where you left it, colors, hotkeys, your own buttons (including any app, file or website you point them at) and, the weather place you picked.
- **Your Microsoft sign-in:** a token file in `%LOCALAPPDATA%\Krabbz9999 Blynclight`, encrypted so only your Windows account can open it. **Disconnect** in **Settings > Microsoft Teams** deletes it.
- **Calendar details:** held in memory while the app runs. They aren't written to disk.
- **Transcripts (if you turn them on):** saved as text files in `Documents\BusyLightz Transcripts`, and deleted by Lightz, Camera, Mute! after the number of days you pick (7 by default). Copy or move one out of the folder to keep it.
- **The log:** `%LOCALAPPDATA%\Krabbz9999 Blynclight\app.log` records errors, when the app started and stopped, and sometimes the text of a Teams status message you set yourself. It never holds passwords or sign-in tokens.

## Where it connects

- **Microsoft** (`login.microsoftonline.com` and `graph.microsoft.com`), to sign you in and to read and set what's listed above, only after you connect.
- **GitHub** (`github.com` and `api.github.com`, and the download servers GitHub sends file downloads to), to check for and download new versions of the app.
- **Open-Meteo** (`geocoding-api.open-meteo.com` and `api.open-meteo.com`), a free weather service, **while the weather is on**, which it is by default (for Tampa, Florida). While the Meeting Controls window is open, the place's coordinates are sent about every 15 minutes. If you type another place, its name (the city part, like "Tampa") is sent once to find it. Nothing else is sent, and Open-Meteo can see your PC's internet address, as any website can. Turn it off in Settings > Meeting Controls > Title bar > **Show the weather** and nothing is sent.

Apart from the weather above, nothing is sent anywhere else. Links you click, like a meeting's Join button or Buy me a coffee, open in your browser, Teams or Zoom, not in this app. **Send feedback** and **Email crash log** open a message or an issue on your screen for you to read and send yourself; Lightz, Camera, Mute! sends nothing on its own.

## Teams meeting transcripts

Transcripts are optional and off by default. Lightz, Camera, Mute! doesn't record anything and never listens to your calls. It only saves a copy of the transcript Teams already made of a Teams meeting you were invited to. Whether a meeting is transcribed, and whether the people in it have been told, is decided in Teams by your organization, not by BusyLightz. Your organization is responsible for any notices or consent that its rules or local law require; ask your legal or compliance contact.

## Removing it

Uninstall from **Settings > Apps**. Your settings and the files above stay until you delete them; the exact places are listed in [Installing and Updating](docs/Installing-and-Updating.md#where-the-app-keeps-things).
