# Meeting Controls

A small always-on-top deck of buttons for your Zoom or Teams meeting: **Mute**, **Camera**, **Hand**, **Share**, **Chat**, **People**, **Thumbs Up** and **Leave**. It replaces the separate Meeting Deck app.

Clicking a button finds your meeting (even when it's behind other windows), sends that app's own keyboard shortcut, and puts you back in the window you were using. The deck never takes the keyboard from what you're typing. **Leave** needs a second click within 3 seconds, so you can't hang up by accident. The top shows **Zoom**, **Teams** or **No meeting**. Drag it by its title bar; the ✕ closes it.

## Turning it on

The **Meeting controls** switch is on the main window, in the row above the status buttons, so one click changes it. The **Meeting Controls** page in Settings (right after Calls) has the same choice, and the two stay in step.

- **Auto (the default):** the deck opens when your microphone turns on and closes when the call ends. **Pop out** is there too if you've closed it.
- **Manual:** while your microphone is in use, a **Pop out** button shows in the lower left of the status area (hover it for "Pop out meeting controls"). Click it to open the deck.
- **Off:** no button and no deck.

**Show Now**, to the right of the switch, opens the deck right away in any of the three settings, with your mic on or off. If the deck is already open it comes to the front, even if it was left off screen. A deck you opened with Show Now stays open when your mic is off; Auto only closes it when a call ends.

"Microphone in use" is the same call detection the lights use, so it follows your *Count it as a call after the mic is in use for* setting. While a manual Busy, Available or On a call pick is overriding Teams, the same row shows the countdown and **Back to Teams**, next to the switch.

From the keyboard, click into the switch and use the Left and Right arrow keys.

## Zoom and Teams shortcuts it sends

| Button | Zoom | Teams |
| --- | --- | --- |
| Mute | Alt+A | Ctrl+Shift+M |
| Camera | Alt+V | Ctrl+Shift+O |
| Hand | Alt+Y | Ctrl+Shift+K |
| Share | Alt+S | Ctrl+Shift+E |
| Chat | Alt+H | presses Teams' Chat button |
| People | Alt+U | presses Teams' People button |
| Thumbs Up | Alt+Shift+5 | presses React, then Like |
| Leave | Alt+Q | Ctrl+Shift+H |

Zoom's shortcuts have to be on in Zoom (Settings > Keyboard shortcuts). If no meeting is found, or its window can't be brought forward, nothing is sent and the deck says so.

## Colors that show your state

Mute turns red when you're muted and green when your mic is live. Camera and Share turn green when on, and Hand turns yellow when your hand is up. The app reads this from the meeting window's own buttons every couple of seconds. If it can't tell, the tile keeps its normal color and still sends the shortcut.

## Customizing

The **Meeting Controls** page in Settings has everything for the deck in one place. Changes apply straight away, and **Show Now** on that page lets you see them:

- **Open the deck:** the Off / Manual / Auto choice.
- **Pick the colors:** Match the app (follows Light or Dark, the default), ShowTech Blue, Midnight, Teams Purple, Graphite, Light or High Contrast.
- **Hide buttons** you don't use.
- **Add your own buttons** (up to 12): open an app, file or folder, open a website, send keys to the window you're in, or send keys to the meeting.

The deck remembers where you drag it.

Not in this version: a system-wide hotkey for each button (the app's own Alt+R and Alt+G still work), reordering buttons, per-button colors and size presets.
