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

## Quick Click Buttons

A slim row of small buttons sits under the big keys, centred. Google and ShowHud come with it. Point at a button to see its name.

- **Add your own:** press the **+** at the end. Pick a website, an app or file, or keys to send. You can use an emoji or your own picture. The row holds up to 8.
- **Edit, move or remove:** right-click a button. You can also drag one onto another to reorder.
- **Hide the row:** right-click the deck and choose **Hide Quick Click Buttons**, or switch it off in Settings > Meeting Controls.
- **Size:** 32 pixels by default. Turn off **Larger Quick Click Buttons** in Settings for 24.
- **Restore:** Settings > Meeting Controls > **Restore Google and ShowHud** puts back any you removed.

## Hotkeys

Every button has a system-wide hotkey. They work from any program, even when the deck is hidden, as long as Meeting controls isn't Off.

| Button | Hotkey | Macro key |
|---|---|---|
| Mute | Ctrl+Alt+M | F13 |
| Camera | Ctrl+Alt+V | F14 |
| Hand | Ctrl+Alt+H | F15 |
| Share | Ctrl+Alt+S | F16 |
| Chat | Ctrl+Alt+C | F17 |
| People | Ctrl+Alt+P | F18 |
| Thumbs Up | Ctrl+Alt+T | F19 |
| Leave (press twice within 3 seconds) | Ctrl+Alt+L | F20 |
| Show or hide the deck | Ctrl+Alt+D | none |

Change them on **Settings > Meeting Controls > Hotkeys**. Separate several with commas. Letters, digits, F1 to F24, Num0 to Num9, Pause, Scroll Lock, Insert, Home, End, Page Up, Page Down and the arrow keys work, with Ctrl, Alt, Shift or Win. A key on its own must be F13 to F24, Pause or Scroll Lock, so a normal key is never taken away. Alt+R and Alt+G stay with the Red and Green lights.

If another program already owns a hotkey, the app tells you and the page shows which one. If a K2 key is connected and on, it keeps F13 and F14, so those two are skipped.

## Look

On **Settings > Meeting Controls**:
- **Size**: Normal, Large (the default) or Extra large. **Opacity**: 100% down to 40%.
- **Colorful buttons**: each button has its own color. Turn it off to use the Colors theme for every button.
- **Color buttons by meeting state**: Mute is red when muted and green when live, Camera and Share go green, Hand goes yellow.
- **Buttons**: pick one to move it up or down, hide it, rename it, change its icon, pick its color, pick the colors for its on and off (muted) states, or turn state colors off for just that button. Reset look puts it back.


## Title bar and weather

The title bar shows the date and time and, by default, the weather for Tampa, Florida in °F. Change the place (type a city or ZIP code and press **Find**), switch °F/°C, or turn the clock or weather off in **Settings > Meeting Controls > Title bar**. While the weather is on and the window is open, the place's coordinates are sent to Open-Meteo (a free weather service) about every 15 minutes, and nothing else; turn **Show the weather** off to send nothing. See [PRIVACY.md](../PRIVACY.md).

## Coming from the Meeting Deck app

If you used the separate Meeting Deck app, **Settings > Meeting Controls > Import my Meeting Deck settings** (it only shows when that app's settings file is on this PC) brings over your buttons, button colors and names, your own buttons and their hotkeys, changed hotkeys, theme, size, opacity, weather place, and where you left the deck. It says what it couldn't bring over. The imported deck keeps the old look: only buttons you gave a color are colored (turn **Colorful buttons** back on for the new look). You can then uninstall Meeting Deck.

## Troubleshooting

| Problem | Fix |
|---|---|
| The badge says "No meeting" | Join the meeting in the desktop app (not a browser). Click into the meeting window once so the deck learns it. |
| A button does nothing in Zoom | In Zoom, Settings > Keyboard Shortcuts, check the shortcut in the table above is still set. |
| Zoom or Teams runs as administrator | The deck can't send keys to an administrator window. Run both the same way. |
| A hotkey doesn't work | Another program owns it. Settings > Meeting Controls > Hotkeys names which one; pick another, for example an F13 to F24 key. F13 and F14 are skipped while a K2 key is connected and on. |
| Buttons don't change color | The colors are read from the meeting window's own buttons. Right-click the deck > **Copy meeting info** and send it along if one never changes. |
| Up Next says "Connect your calendar" or "Allow calendar access" | Sign in to Microsoft Teams in Settings, then allow calendar access (Settings > Meeting Alerts, or the card's button). |
| The deck is not where you expect | **Show Now** (main window or Settings) brings it back, flashes its border and puts it on screen. The log (right-click > Open log folder) says where it opened. |
