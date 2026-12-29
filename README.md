# Lightz, Camera, Mute!

*Online meeting lights + control system.* (Formerly Lightz, Camera, Mute! 2.0. The GitHub page, installer file names and install folder keep their old names so existing installs keep updating.)

**One app for your [Embrava Blynclight](https://embrava.com) and [Luxafor Flag](https://luxafor.com) busy lights, together.**

A small Windows tray app that controls USB busy lights directly over USB, so the people around you can see at a glance whether you're free, busy or on a call. Plug in any mix of Blynclights and Luxafor Flags, as many of each as you like, and they all show the same color at the same time. It replaces both Embrava Connect and Luxafor's own app. No vendor accounts needed, and no admin rights to install it just for yourself.

**No busy light? That's fine.** You can still use Lightz, Camera, Mute! without one: it sets your Microsoft Teams status to Do not disturb whenever you're on a call in any app that uses your microphone (Zoom, a phone app, a browser call and so on), then back when you hang up. Teams can't see those calls on its own, so Lightz, Camera, Mute! tells it for you.

<img src="docs/images/busylightz-window.png" alt="The main window in the Orbit style: a glowing green top with a ring reading Available, From Teams Status, inside two orbits; a Show calendar or Hide calendar link under Settings; an Active Devices panel with Blynclight, Luxafor, MuteSync, K2 Key, Teams and Calendar tiles; and a switcher for Busy, Available, On a call and Follow Teams Status" width="440">

<sub><i>Illustration with sample data, not a real screenshot.</i></sub>

📖 **[User guide](docs/README.md)**: every feature and how to use it.

## Why I made this

> My workday runs through a lot of apps. Teams for meetings, Zoom when a client sends the invite, Cytracom for the phones, Loom for quick videos, and a browser call now and then. Every one of them has its own idea of whether I'm "busy", and none of them talk to each other.
>
> What I wanted was simple: **if my mic is hot, my lights are red.** It shouldn't matter which app the call is in.
>
> Once that worked, I wanted the rest to follow. Teams should show me as busy during a Cytracom or Zoom call, not just a Teams one. And the hardware on my desk should work together instead of each needing its own app: my Blynclight and Luxafor show the same color, my Mutesync Button mutes me in every app with its ring showing whether I'm muted, and my K2 key handles the little things I do all day.
>
> No vendor apps, no juggling. One small app that knows when I'm on a call and tells everything else.
>
> — KrabbzDev

## Tested lights

Lightz, Camera, Mute! works with, and has been tested on, these two lights:

- **[Embrava Blynclight Plus](https://store.embrava.com/products/blynclight-plus)**
- **[Luxafor Flag 2](https://luxafor.com/product/flag2/)**

And these buttons:

- **Mutesync Button** (mute button)
- **Motospeed K2 2 Button RGB Keyboard** (the K2 USBC Key)

> I've built and tested it with these because they're the ones I have: I use both lights every day, side by side. Other Blynclight and Luxafor models may work too, but I haven't been able to test them.
>
> — KrabbzDev

## ⬇️ [Download the installer (latest version)](https://github.com/krabbzdev/KrabbzDev-LightzCameraMute/releases/latest/download/KrabbzDev-BusyLightz2.0.msi)

Release notes and older versions: [Releases](https://github.com/krabbzdev/KrabbzDev-LightzCameraMute/releases)

If Lightz, Camera, Mute! saves you a few interruptions, you can [buy me a coffee](https://buymeacoffee.com/krabbzdev).

[![Buy me a coffee](https://img.shields.io/badge/Buy%20me%20a%20coffee-FFDD00?style=for-the-badge&logo=buymeacoffee&logoColor=black)](https://buymeacoffee.com/krabbzdev)

## Features

### Your lights

- **Blynclight and Luxafor Flag together:** every connected light shows the same color, and lights plugged in later are matched within seconds.
- **Four modes, one click each:** **Busy** (red), **Available** (green), **On a call** (flashing red and blue, for calls the app can't detect, like a desk phone) and **Follow Teams Status**. Pick them from the window, the tray menu, or anywhere with the hotkeys `Alt+R` (Busy) and `Alt+G` (Available).
- **Override timer:** your pick goes back to Follow Teams Status on its own after 15 minutes, so you never forget one is on. Choose 5 minutes to 4 hours, or turn it off, in Settings. While an override is on, the window shows a countdown and the tray icon gets a small badge.
- **Three window styles:** **Orbit** (the default, shown above, with orbiting dots, a countdown ring during overrides, and a running *Time since last reboot* clock, with the same time in words under it, like *32 mins ago*, that turns red after 24 hours), **Color block** and **Fluent list**, each in Light or Dark mode.
- **Control my USB lights and Sync with Microsoft Teams:** two switches in Settings, both on by default and both showing ON or OFF, to leave your lights alone or leave Microsoft Teams alone when you turn them off. The other half keeps working: with the lights off, call detection and your Teams status still run, and with Teams off, the lights and call detection still run.
- **Light Control** (a page in Settings): brightness, how fast On a call flashes, and the color for each status, each shown on your lights as you change it.
- **Party Mode:** a rainbow button that cycles quickly through every color on every light, to check they all work and match.

<img src="docs/images/window-styles.png" alt="The three window styles side by side: Orbit on a call in Dark mode, Color block following Teams as Available, and Fluent list set to Busy" width="900">

<sub><i>Illustration with sample data, not a real screenshot.</i></sub>

### Calls

- **Flashes whenever you're on a call:** any app using your microphone (Teams, Zoom, Cytracom, Loom, a browser call and so on) sets the lights flashing red and blue, or steady red if you prefer, then back afterwards. The window and tray icon flash with them.
- **Ignore list:** recorders, noise-cancelling tools and other apps that use the mic without a call can be ignored.
- **Test microphone:** shows live which apps Windows reports using the microphone, for when a call isn't detected.

### Microsoft Teams

Connect once with a browser sign-in to your work account. No client secret is stored, and the sign-in is encrypted to your Windows account.

- **Follow Teams status:** green Available, red Busy or In a call, purple Do not disturb, yellow Away, off when Offline (change the colors in Light Control).
- **Teams matches what you pick:** picking Busy or On a call sets your Teams status to **Do not disturb** (or Busy, if you untick *Use Do Not Disturb instead of Busy* in Settings), Available sets it to Available, and going back to Follow Teams Status returns it to normal.
- **Do not disturb during calls:** during any call, a Zoom, Cytracom or Teams call alike, Teams shows you as *Do not disturb* instead of *In a call* (untick the same setting to show Busy).
- **Status message while your lights are red:** shows *On a video call* (the default), *In a meeting*, *On a phone call*, *Heads down, please message me*, *Back in a few minutes*, or your own message next to your name in Teams. Every message ends with *- responses may be delayed*, so people know not to expect a quick answer. Your earlier message comes back afterwards.

### Meeting alerts

<img src="docs/images/meeting-alert.png" alt="Illustration of the meeting alert pop-up in Dark and Light mode: an icon, a live timer (Meeting starting in 4:32, or Meeting started 0:42 ago), the meeting's title, time, place and organizer, and Join, Snooze 2 min and Dismiss buttons" width="620">

<sub><i>Illustration with sample data, not a real screenshot.</i></sub>

A small pop-up shortly before each meeting in your Microsoft 365 calendar, so you don't miss one while you're heads down.

<img src="docs/images/window-with-schedule.png" alt="Illustration of the Lightz, Camera, Mute! window with My Schedule Today docked against its right side: the date, then each meeting with its time, title and place, the one on now highlighted and at the top (finished ones scroll out of sight), free time between meetings, Join buttons on online meetings, and Open my calendar at the bottom" width="760">

<sub><i>Illustration with sample data, not a real screenshot.</i></sub>

- **The details:** the meeting's title, start and end time, place and organizer, with a video camera icon for online meetings and a calendar for the rest.
- **My Schedule Today, beside the window:** open Lightz, Camera, Mute! and a panel against its right side shows the day as a timeline, with the meeting on now highlighted, the free time between meetings, and Join buttons for online ones (in its own frame, with a × to hide it; it can also be turned off in Settings).
- **Today's meetings:** **Today's meetings** in the tray menu opens a small window with the day's calendar: time, title and place, the meeting on now highlighted, and a **Join** button on online ones.
- **A live timer:** the first line ticks every second like a stopwatch (*Meeting starting in 4:32*), and the alert closes by itself when the meeting starts (if it only appears late, it counts up: *Meeting started 0:42 ago*).
- **Join, Snooze, Dismiss:** **Join** (online meetings) opens the meeting in Teams, **Snooze 2 min** brings the alert back, **Dismiss** closes it. It never takes the keyboard from what you're typing.
- **Yours to change** in Settings > Meeting Alerts: on or off, how early (1 to 15 minutes), a sound (quiet during calls), a picture on the alert (your own, if you like), and what the first line says.
- **Read-only:** you allow calendar access once, in your browser. Lightz, Camera, Mute! only reads the times, titles and links of your meetings, keeps none of it and can't change anything. If you haven't allowed it yet, a notice points you to it after an update, then reminds you at most once a week.

[More about Meeting Alerts](docs/Meeting-Alerts.md).

**Meeting controls:** a small always-on-top deck with Mute, Camera, Hand, Share and Leave for Zoom and Teams, so you don't hunt for the meeting window. Set it to Auto (opens when your mic turns on and closes when the call ends, the default), Manual (a *Pop out* button while your mic is on) or Off with the switch on the main window or on the Meeting Controls page in Settings. *Show Now* opens it any time. [More about Meeting Controls](docs/Meeting-Controls.md).

**Teams meeting transcripts (opt-in):** Lightz, Camera, Mute! can also save a copy of the transcript Teams makes of your Teams meetings as a text file, and tell you when it's ready. It records nothing itself, deletes its saved copies after 7 days by default, and an administrator of your Microsoft 365 has to approve the permission. [More about transcripts](docs/Meeting-Transcripts.md).

### Setup and updates

- **Setup checklist** on first run, including setting up the Teams app for your organization.
- **Light or Dark mode**, picked in Settings (Light is the default).
- **Settings** (⚙ in the app or tray menu), in colorful pages: General, Calls, Microsoft Teams, Meeting Alerts, Transcripts, Mutesync Button, K2 USBC Key and Light Control. Every setting has an ⓘ explaining it, colors are picked from dots, and the device pages show live pictures of your Mutesync Button, K2 and lights.
- **Notifications** when the lights change.
- **Automatic, silent updates** from this repo's Releases, checked against GitHub's SHA-256 digest before installing, with a card afterwards listing what changed.
- **Install just for you, or for everyone on the PC** in `C:\Program Files\BusyLightz`, with a background updater; IT can deploy it with an RMM script. See [Installing and Updating](docs/Installing-and-Updating.md).
- Starts at sign-in and lives in the system tray, with an icon that matches the lights.
- **Email crash log:** sends the app's log, Windows' crash records and microphone details in one click.

<p>
<img src="docs/images/settings.png" alt="Settings on its General page: a page list on the left, switches with an i for help, and a Learn more about this project here button" width="330">
<img src="docs/images/light-control.png" alt="Settings on its Light Control page: a picture of the lights glowing, a Control my USB lights switch, Brightness and On a call speed sliders, and a row of color dots for each status" width="330">
<img src="docs/images/tray-menu.png" alt="The tray menu: a colored dot for each mode, Re-authenticate Microsoft 365, Settings, Check and install updates and Exit" width="230">
</p>

<sub><i>Illustration with sample data, not a real screenshot.</i></sub>

[Privacy](PRIVACY.md): what it reads, keeps and connects to. [Security](SECURITY.md): how to report a problem and how updates are checked.

## Install

Run the downloaded `KrabbzDev-BusyLightz2.0.msi`. It installs just for you, with no admin prompt, and starts with Windows. The **Setup checklist** walks you through the rest. The installer isn't code-signed yet, so Windows may show an "unknown publisher" warning: click **More info > Run anyway**.

Updates install themselves silently. Details, IT deployment and uninstalling: [Installing and Updating](docs/Installing-and-Updating.md).

Windows doesn't let installers pin apps to the Start menu. Pin it yourself (right-click the Start menu entry → **Pin to Start**), or push a Start pins policy through Intune/Group Policy on managed machines.

## Guide

| Page | What's in it |
| --- | --- |
| [Installing and Updating](docs/Installing-and-Updating.md) | Download, install, automatic updates, uninstall, deploying to many PCs |
| [Using the Light](docs/Using-the-Light.md) | Supported lights, the window, override timer, tray menu, hotkeys, notifications, Settings, Send feedback |
| [Teams Status](docs/Teams-Status.md) | Connecting to Teams, what each color means, Busy in Teams, status messages |
| [Meeting Alerts](docs/Meeting-Alerts.md) | A pop-up before each meeting, with the details and a Join button, and its settings |
| [Meeting Controls](docs/Meeting-Controls.md) | A pop-out deck of Mute, Camera, Hand, Share and Leave buttons for Zoom and Teams meetings |
| [Teams Meeting Transcripts](docs/Meeting-Transcripts.md) | Saving the transcripts Teams makes of your meetings, and what an admin has to approve |
| [Call Detection](docs/Call-Detection.md) | How the lights know you're on a call, ignoring apps |
| [Setup Checklist](docs/Setup-Checklist.md) | Every step of the checklist explained |
| [Setting Up Teams for Your Organization](docs/Setting-Up-Teams-for-Your-Organization.md) | One-time steps for an IT admin |
| [Troubleshooting and FAQ](docs/Troubleshooting-and-FAQ.md) | Common problems and questions |
| [For Developers](docs/For-Developers.md) | Building, publishing releases, project layout, light protocols |

## License

Lightz, Camera, Mute! uses the [BusyLightz Beer-Ware License](LICENSE). Use it, change it and share it however you like, as long as you keep the license notice and credit KrabbzDev. If you think it's worth it, you can buy me a beer.
