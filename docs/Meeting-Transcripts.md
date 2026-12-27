# Teams Meeting Transcripts

Lightz, Camera, Mute! can save a copy of the transcript Microsoft Teams makes of your Teams meetings, as a text file on your PC, and tell you when it's ready. It's **off by default**, and **for Teams meetings only**.

**Lightz, Camera, Mute! doesn't record anything and doesn't start transcription.** Teams makes the transcript, and only when someone turns transcription on in that meeting (Teams tells everyone in the meeting when it does). Lightz, Camera, Mute! saves a copy of what Teams already made, for meetings you were invited to, which Microsoft lets you read anyway. It never listens to your microphone or your calls.

## Turn it on (once)

<img src="images/settings-transcripts.png" alt="Illustration of Settings on its Transcripts page: a Save a transcript of my Teams meetings switch, how long to keep saved transcripts, the connected account and whether access is allowed, and Allow, Open transcripts folder and Admin approval buttons" width="440">

<sub><i>Illustration with sample data, not a real screenshot.</i></sub>

1. **Connect to Microsoft Teams** and allow **calendar access** first (see [Meeting Alerts](Meeting-Alerts.md)).
2. Open **Settings > Transcripts** and click **Allow access...**. Microsoft asks in your browser.
3. Turn on **Save a transcript of my Teams meetings**.

> **Your IT admin has to approve it.** Reading meeting transcripts is a permission Microsoft only lets an administrator of your Microsoft 365 approve (`OnlineMeetingTranscript.Read.All`). If you get *You need admin approval*, ask them: see [Setting Up Teams for Your Organization](Setting-Up-Teams-for-Your-Organization.md#transcripts-optional). An admin can also turn off access to transcripts for apps altogether; the page says so if they have.

## What you get

- A few minutes after a Teams meeting ends, if Teams made a transcript of it, a notice says **Transcript ready** with the meeting's name. Click it to open the file.
- Files are saved in **Documents\BusyLightz Transcripts** (the **Open transcripts folder** button opens it), named like `2026-11-20 0930 - Weekly planning.txt`.
- Each file starts with the meeting's title, time and organizer, then lines like `[00:01:23] Sam Rivera: Let's start with the budget.`
- Each transcript is saved once, and not saved again after it's been deleted. A meeting transcribed in two parts gives two files.

## Good to know

- **Only meetings with a transcript.** If nobody turned transcription on, there's nothing to save.
- **Only Teams meetings.** Zoom, phone and other calls aren't included. This feature never records them.
- **Files are plain text on your PC,** not encrypted, in your own Documents folder. They're yours to share like any other file.
- **They're deleted after 7 days.** Lightz, Camera, Mute! deletes the transcripts it saved once they're older than that, so they don't pile up. Change it under **Settings > Transcripts > Delete saved transcripts after** (*1 day*, *7 days*, *30 days* or *Never*). Copy or move a transcript out of the folder to keep it. Only files Lightz, Camera, Mute! saved (named like `2026-11-20 0930 - Weekly planning.txt`) are ever deleted. How long transcripts may be kept, and who they're shared with, may be covered by your organization's or your clients' rules: ask whoever looks after that if you're not sure.
- **Microsoft decides what you can read.** You can only get transcripts of meetings you were invited to, and only while Microsoft still keeps them.
- It checks every few minutes, for meetings that ended in the last 6 hours.

## If it doesn't work

- **An administrator approves with a different account than yours:** the administrator opens **Settings > Transcripts** in Lightz, Camera, Mute! and clicks **Admin approval...**, then signs in with their *administrator* account in the browser and approves. Nothing is signed in or stored for that account, and Lightz, Camera, Mute! stays connected as you. Afterwards, you click **Allow access...** and sign in with *your own* account. If you pick a different account there, Lightz, Camera, Mute! refuses and keeps yours.
- **The page says *Transcript access isn't allowed yet*:** click **Allow access...** and accept in the browser. If Microsoft says it needs admin approval, ask your admin.
- **It says your organization turned off access to transcripts:** that's a Teams admin setting (*Graph API access to transcripts*). Only they can change it.
- **No notice after a meeting:** was transcription on in the meeting? Is **Save a transcript of my Teams meetings** on? Did you decline the meeting? Give it 5 to 10 minutes after the meeting ends.

---
[Guide home](README.md) · [Meeting Alerts](Meeting-Alerts.md) · [Teams Meeting Transcripts](Meeting-Transcripts.md) · [Teams Status](Teams-Status.md) · [Setting Up Teams for Your Organization](Setting-Up-Teams-for-Your-Organization.md) · [Troubleshooting and FAQ](Troubleshooting-and-FAQ.md)
