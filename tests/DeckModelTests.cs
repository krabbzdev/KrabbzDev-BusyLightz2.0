using System;
using System.Collections.Generic;
using System.Drawing;
using Krabbz.Blynclight;

// Plain console tests for the deck's data and rules (src\DeckModel.cs). Build and run:
//   csc /r:System.Drawing.dll tests\DeckModelTests.cs src\DeckModel.cs
static class DeckModelTests
{
    static int failures;

    static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (!ok) failures++;
    }

    static UiaButton B(string name, bool? on = null) { return new UiaButton(name, on); }

    static MeetingState P(params UiaButton[] buttons) { return MeetingState.Parse(buttons); }

    static void Keys()
    {
        string error;
        var k = KeyParser.Parse("Ctrl+Shift+K", out error);
        Check("Ctrl+Shift+K parses", k != null && k.Key == (byte)'K' && k.Modifiers.Length == 2 && k.Modifiers[0] == 0x11 && k.Modifiers[1] == 0x10);
        k = KeyParser.Parse("alt + a", out error);
        Check("Spaces around + are fine", k != null && k.Key == (byte)'A' && k.Modifiers.Length == 1 && k.Modifiers[0] == 0x12);
        k = KeyParser.Parse("F21", out error);
        Check("F21 is a key", k != null && k.Key == 0x70 + 20 && k.Modifiers.Length == 0);
        Check("F25 is refused", KeyParser.Parse("f25", out error) == null && error != null);
        Check("Empty is refused", KeyParser.Parse("  ", out error) == null && error != null);
        Check("Null is refused", KeyParser.Parse(null, out error) == null && error != null);
        Check("Unknown modifier is refused", KeyParser.Parse("hyper+a", out error) == null && error.Contains("hyper"));
        Check("Unknown key is refused", KeyParser.Parse("ctrl+banana", out error) == null && error.Contains("banana"));
        Check("Trailing + is refused", KeyParser.Parse("ctrl+", out error) == null);
        Check("Repeated modifier is refused", KeyParser.Parse("ctrl+ctrl+a", out error) == null);
        Check("Named key works", KeyParser.Parse("ctrl+space", out error) != null);
    }

    static void State()
    {
        Check("No buttons is unknown", !P().Known);
        Check("Zoom 'Unmute' means muted", P(B("Unmute")).Muted == true);
        Check("Zoom 'Mute' means live", P(B("Mute")).Muted == false);
        Check("'Mute all' does not count", P(B("Mute all")).Muted == null);
        Check("Zoom 'Stop Video' means camera on", P(B("Stop Video")).CameraOn == true);
        Check("Zoom 'Start Video' means camera off", P(B("Start Video")).CameraOn == false);
        Check("Zoom 'Lower hand' means hand up", P(B("Lower hand")).HandUp == true);
        Check("Zoom 'Raise hand' means hand down", P(B("Raise hand")).HandUp == false);
        Check("'Stop Share' means sharing", P(B("Stop Share")).Sharing == true);
        Check("A Share button alone means not sharing", P(B("Share")).Sharing == false);
        Check("Teams Mic on means live", P(B("Mic (Ctrl+Shift+M)", true)).Muted == false);
        Check("Teams Mic off means muted", P(B("Mic", false)).Muted == true);
        Check("Teams Camera on", P(B("Camera", true)).CameraOn == true);
        Check("Teams Camera off", P(B("Camera, off", false)).CameraOn == false);
        Check("Teams Raise on means hand up", P(B("Raise", true)).HandUp == true);
        Check("Teams Share on means sharing", P(B("Share", true)).Sharing == true);
        Check("Toggle with no state is unknown", P(B("Mic")).Muted == null);
        var older = new MeetingState { Muted = true, CameraOn = true };
        var newer = new MeetingState { Muted = false };
        var merged = newer.MergedOver(older);
        Check("A new reading wins where it knows", merged.Muted == false);
        Check("An older value is kept where the new one can't tell", merged.CameraOn == true);
        Check("MergedOver null is itself", newer.MergedOver(null) == newer);
        Check("Parse(null) is unknown", !MeetingState.Parse(null).Known);
    }

    static void Names()
    {
        Check("Exact name matches", ButtonName.Matches("Chat", "Chat", false));
        Check("Another name for the same button matches", ButtonName.MatchesAny("Reactions", "React|Reactions", false));
        Check("The first name still matches", ButtonName.MatchesAny("React (Ctrl+Shift+X)", "React|Reactions", false));
        Check("A different button does not match", !ButtonName.MatchesAny("Raise", "React|Reactions", false));
        Check("A loose list finds Thumbs up", ButtonName.MatchesAny("Thumbs up", "Like|Thumbs up", true));
        Check("Case is ignored", ButtonName.Matches("chat", "CHAT", false));
        Check("Name with shortcut matches", ButtonName.Matches("Chat (Ctrl+Shift+2)", "Chat", false));
        Check("Name with unread count matches", ButtonName.Matches("Chat, 3 unread", "Chat", false));
        Check("'Chat with everyone' does not match Chat", !ButtonName.Matches("Chat with everyone", "Chat", false));
        Check("Loose matches a word in a menu item", ButtonName.Matches("Like, 1 of 7", "Like", true));
        Check("Strict does not match a word in the middle", !ButtonName.Matches("I Like it", "Like", false));
        Check("Null name is no match", !ButtonName.Matches(null, "Chat", false));
        Check("Empty wanted name is no match", !ButtonName.Matches("Chat", "", false));
    }

    static CustomButton C(string kind, string target, string label = "Go")
    {
        return new CustomButton { Id = "abcd1234", Icon = "\u2B50", Label = label, Kind = kind, Target = target };
    }

    static void Custom()
    {
        Check("Open with a path is valid", C(CustomButton.Open, @"C:\Windows\notepad.exe").Problem() == null);
        Check("Empty label is refused", C(CustomButton.Open, "x", " ").Problem() != null);
        Check("Unknown kind is refused", C("nope", "x").Problem() != null);
        Check("Empty target is refused", C(CustomButton.Open, "").Problem() != null);
        Check("https address is valid", C(CustomButton.Url, "https://example.com").Problem() == null);
        Check("msteams: address is valid", C(CustomButton.Url, "msteams:/l/chat/0/0").Problem() == null);
        Check("A bare word is not a web address", C(CustomButton.Url, "example.com").Problem() != null);
        Check("javascript: is refused", C(CustomButton.Url, "javascript:alert(1)").Problem() != null);
        Check("file: is refused", C(CustomButton.Url, "file:///c:/x").Problem() != null);
        Check("Good keys are valid", C(CustomButton.Keys, "ctrl+shift+s").Problem() == null);
        Check("Bad keys are refused", C(CustomButton.MeetingKeys, "ctrl+").Problem() != null);

        var list = new List<CustomButton> { C(CustomButton.Open, @"C:\a b\c.exe", "Notes"), C(CustomButton.Url, "https://example.com", "Site") };
        list[0].Id = "11111111"; list[1].Id = "22222222";
        var back = CustomButton.Deserialize(CustomButton.Serialize(list));
        Check("Round trip keeps both buttons", back.Count == 2 && back[0].Label == "Notes" && back[1].Target == "https://example.com" && back[0].Id == "11111111");
        Check("Empty text is no buttons", CustomButton.Deserialize("").Count == 0 && CustomButton.Deserialize(null).Count == 0);
        Check("Damaged lines are skipped", CustomButton.Deserialize("garbage\nid\t*\tLabel\turl\tnot a url\n").Count == 0);
        var tabs = C(CustomButton.Open, "a\tb\nc");
        var cleaned = CustomButton.Deserialize(CustomButton.Serialize(new List<CustomButton> { tabs }));
        Check("Tabs and newlines in text can't break the file", cleaned.Count == 1 && cleaned[0].Target == "a b c");
        var many = new List<CustomButton>();
        for (int i = 0; i < CustomButton.Max + 5; i++) many.Add(C(CustomButton.Open, "x", "B" + i));
        Check("No more than the maximum are read", CustomButton.Deserialize(CustomButton.Serialize(many)).Count == CustomButton.Max);
    }

    static void Themes()
    {
        Check("Every named theme but Match has colours", Array.TrueForAll(DeckThemes.Names, n => n == DeckThemes.Match ? DeckThemes.Fixed(n) == null : DeckThemes.Fixed(n) != null));
        Check("Unknown theme falls back to the default", DeckThemes.Valid("nope") == DeckThemes.Default && DeckThemes.Valid(null) == DeckThemes.Default);
        Check("Known theme is kept", DeckThemes.Valid("Midnight") == "Midnight");
        Check("Light theme text is dark", DeckLook.IsLight(DeckThemes.Fixed("Light").Back) && !DeckLook.IsLight(DeckThemes.Fixed("Light").Text));
    }

    static void ZoomLinks()
    {
        Check("A zoom.us join link is taken", ZoomLink.Find("https://us02web.zoom.us/j/83219041245?pwd=abc") != null);
        Check("zoom.us itself is taken", ZoomLink.Find("https://zoom.us/my/someone") != null);
        Check("zoomgov is taken", ZoomLink.Find("https://us02.zoomgov.com/j/123456789") != null);
        Check("A look-alike host is refused", ZoomLink.Find("https://zoom.us.evil.example/j/123") == null && ZoomLink.Find("https://evilzoom.us/j/123") == null);
        Check("A name with the host inside the path is refused", ZoomLink.Find("https://evil.example/zoom.us/j/123") == null);
        Check("http is refused", ZoomLink.Find("http://us02web.zoom.us/j/123") == null);
        Check("A link with a user part is refused", ZoomLink.Find("https://zoom.us@evil.example/j/123") == null);
        Check("Not a join path is refused", ZoomLink.Find("https://us02web.zoom.us/profile") == null);
        Check("Found in the text after the location", ZoomLink.Find("Room 4", "Join: https://us02web.zoom.us/j/555. Thanks") == "https://us02web.zoom.us/j/555");
        string wrapped = "https://nam02.safelinks.protection.outlook.com/?url=https%3A%2F%2Fus02web.zoom.us%2Fj%2F777%3Fpwd%3Dabc&data=05";
        Check("A Safe Link is unwrapped", ZoomLink.Find(wrapped) == "https://us02web.zoom.us/j/777?pwd=abc");
        Check("A Safe Link to somewhere else is refused", ZoomLink.Find("https://nam02.safelinks.protection.outlook.com/?url=https%3A%2F%2Fevil.example%2Fj%2F1&data=05") == null);
        Check("Nothing in, nothing out", ZoomLink.Find(null, "", "no link here") == null);
    }

    static void Looks()
    {
        var panels = MeetingState.Parse(new List<UiaButton> {
            new UiaButton("Chat", null) { Panel = "chat", Expanded = false }, new UiaButton("People", null) { Panel = "people", Expanded = true }, new UiaButton("Mute mic", null) });
        Check("Chat hidden is read from its button", panels.ChatOpen == false);
        Check("People open is read from its button", panels.PeopleOpen == true);
        Check("Panels don't disturb the mic reading", panels.Muted == false);
        var noPanels = MeetingState.Parse(new List<UiaButton> { new UiaButton("Mute mic", null) });
        Check("No panel buttons: not known", noPanels.ChatOpen == null && noPanels.PeopleOpen == null);
        Check("A merged state keeps the last panel reading", noPanels.MergedOver(panels).ChatOpen == false);
        var t0 = new DateTime(2026, 1, 1, 10, 0, 0);
        Check("Elapsed 0:05", DeckHeader.Elapsed(t0, t0.AddSeconds(5)) == "0:05");
        Check("Elapsed 1:23", DeckHeader.Elapsed(t0, t0.AddSeconds(83)) == "1:23");
        Check("Elapsed 59:59", DeckHeader.Elapsed(t0, t0.AddSeconds(3599)) == "59:59");
        Check("Elapsed 1:02:03", DeckHeader.Elapsed(t0, t0.AddSeconds(3723)) == "1:02:03");
        Check("Elapsed never negative", DeckHeader.Elapsed(t0, t0.AddSeconds(-5)) == "0:00");
        Color fill; string label;
        Check("Muted is red", DeckLook.TryGet("mute", new MeetingState { Muted = true }, out fill, out label) && fill == DeckLook.Red && label == "Muted");
        Check("Mic live is green", DeckLook.TryGet("mute", new MeetingState { Muted = false }, out fill, out label) && fill == DeckLook.Green);
        Check("Camera on is green", DeckLook.TryGet("cam", new MeetingState { CameraOn = true }, out fill, out label) && fill == DeckLook.Green);
        Check("Camera off is red", DeckLook.TryGet("cam", new MeetingState { CameraOn = false }, out fill, out label) && fill == DeckLook.Red && label == "Cam Off");
        Check("Camera unknown keeps the normal look", !DeckLook.TryGet("cam", new MeetingState(), out fill, out label));
        Check("No meeting keeps the normal look", !DeckLook.TryGet("cam", null, out fill, out label));
        Check("Hand up is yellow", DeckLook.TryGet("hand", new MeetingState { HandUp = true }, out fill, out label) && fill == DeckLook.Yellow);
        Check("Sharing is green", DeckLook.TryGet("share", new MeetingState { Sharing = true }, out fill, out label));
        Check("Unknown state keeps the normal look", !DeckLook.TryGet("mute", new MeetingState(), out fill, out label));
        Check("No state keeps the normal look", !DeckLook.TryGet("mute", null, out fill, out label));
        Check("Chat never changes colour", !DeckLook.TryGet("chat", new MeetingState { Muted = true }, out fill, out label));
    }

    static void Hotkeys()
    {
        string error;
        uint flags, vk;
        Check("Ctrl+Alt+M registers as 3, M", DeckHotkeys.ToRegister("ctrl+alt+m", out flags, out vk, out error) && flags == 3 && vk == (uint)'M');
        Check("F13 alone is allowed", DeckHotkeys.ToRegister("f13", out flags, out vk, out error) && flags == 0 && vk == 0x7C);
        Check("F24 alone is allowed", DeckHotkeys.ToRegister("f24", out flags, out vk, out error) && vk == 0x87);
        Check("F5 alone is refused", !DeckHotkeys.ToRegister("f5", out flags, out vk, out error) && error != null);
        Check("A alone is refused", !DeckHotkeys.ToRegister("a", out flags, out vk, out error));
        Check("Pause alone is allowed", DeckHotkeys.ToRegister("pause", out flags, out vk, out error) && vk == 0x13);
        Check("Num5 with Ctrl+Shift", DeckHotkeys.ToRegister("ctrl+shift+num5", out flags, out vk, out error) && flags == 6 && vk == 0x65);
        Check("Win flag is 8", DeckHotkeys.ToRegister("win+m", out flags, out vk, out error) && flags == 8);
        Check("Alt+R is kept for Red", !DeckHotkeys.ToRegister("alt+r", out flags, out vk, out error) && error.Contains("Red"));
        Check("Alt+G is kept for Green", !DeckHotkeys.ToRegister("alt+g", out flags, out vk, out error));
        var list = DeckHotkeys.ParseList(" Ctrl+Alt+M , F13 ,ctrl+alt+m", out error);
        Check("List is trimmed, lower-cased and de-duplicated", list != null && list.Length == 2 && list[0] == "ctrl+alt+m" && list[1] == "f13");
        Check("Empty list means no hotkey", DeckHotkeys.ParseList("", out error).Length == 0 && error == null);
        Check("A bad entry fails the whole list", DeckHotkeys.ParseList("ctrl+alt+m, banana", out error) == null && error != null);
        Check("Pretty", DeckHotkeys.Pretty("ctrl+alt+m") == "Ctrl+Alt+M" && DeckHotkeys.Pretty("f13") == "F13" && DeckHotkeys.Pretty("ctrl+pageup") == "Ctrl+Pageup");
        Check("Pretty list", DeckHotkeys.PrettyList(new[] { "ctrl+alt+m", "f13" }) == "Ctrl+Alt+M, F13");

        var all = DeckHotkeys.Defaults();
        Check("Nine hotkeys by default", all.Count == 9 && DeckHotkeys.Ids.Length == 9);
        Check("Defaults have no clash", DeckHotkeys.Clash(all) == null);
        bool allValid = true;
        foreach (string id in DeckHotkeys.Ids)
            foreach (string c in DeckHotkeys.Default(id))
                if (!DeckHotkeys.ToRegister(c, out flags, out vk, out error)) allValid = false;
        Check("Every default is a usable hotkey", allValid);
        Check("Leave defaults to Ctrl+Alt+L and F20", DeckHotkeys.PrettyList(DeckHotkeys.Default("leave")) == "Ctrl+Alt+L, F20");
        Check("Nothing saved means defaults", DeckHotkeys.Save(all) == "" && DeckHotkeys.Load("").Count == 9);

        all["mute"] = new[] { "ctrl+alt+x" };
        all["cam"] = new string[0];
        string saved = DeckHotkeys.Save(all);
        Check("Only changes are saved", saved == "mute=ctrl+alt+x;cam=");
        var back = DeckHotkeys.Load(saved);
        Check("Saved hotkeys load back", back["mute"].Length == 1 && back["mute"][0] == "ctrl+alt+x" && back["cam"].Length == 0 && back["hand"].Length == 2);
        var junk = DeckHotkeys.Load("mute=banana;nope=f13;;=x;share=ctrl+alt+z");
        Check("Junk falls back to defaults", junk["mute"].Length == 2 && !junk.ContainsKey("nope") && junk["share"][0] == "ctrl+alt+z");
        all["cam"] = new[] { "f13" };
        all["mute"] = new[] { "f13" };
        string clash = DeckHotkeys.Clash(all);
        Check("A shared combo is reported by name", clash != null && clash.Contains("Mute") && clash.Contains("Camera") && clash.Contains("F13"));
        Check("Show deck label", DeckHotkeys.Label("deck") == "Show or hide the deck");
    }

    static void Layouts()
    {
        var order = DeckLayout.Order("share,mute,gone,c:b", new[] { "mute", "cam", "share" }, new[] { "a", "b" });
        Check("Saved order kept, missing ones added", string.Join(",", order.ToArray()) == "share,mute,c:b,cam,c:a");
        Check("Nothing saved is the default order", string.Join(",", DeckLayout.Order("", new[] { "mute", "cam" }, new[] { "a" }).ToArray()) == "mute,cam,c:a");
        Check("Repeated ids are dropped", string.Join(",", DeckLayout.Order("cam,cam,mute", new[] { "mute", "cam" }, new string[0]).ToArray()) == "cam,mute");
        var moved = DeckLayout.Move(new List<string> { "a", "b", "c" }, "a", 1);
        Check("Move later", string.Join(",", moved.ToArray()) == "b,a,c");
        Check("Move stops at the end", string.Join(",", DeckLayout.Move(new List<string> { "a", "b", "c" }, "c", 5).ToArray()) == "a,b,c");
        Check("Move stops at the start", string.Join(",", DeckLayout.Move(new List<string> { "a", "b", "c" }, "b", -5).ToArray()) == "b,a,c");
        Check("Moving an unknown id changes nothing", string.Join(",", DeckLayout.Move(new List<string> { "a", "b" }, "z", 1).ToArray()) == "a,b");
        Check("Size is clamped", DeckLayout.ClampSize(10) == 70 && DeckLayout.ClampSize(999) == 200 && DeckLayout.ClampSize(125) == 125);
        Check("Hex check", DeckLayout.ValidHex("#0048FE") && DeckLayout.ValidHex("#abcdef") && !DeckLayout.ValidHex("0048FE") && !DeckLayout.ValidHex("#12345") && !DeckLayout.ValidHex(null));
        var styles = new Dictionary<string, ButtonStyle>();
        styles["mute"] = new ButtonStyle { Color = "#0048FE", OnColor = "#15803d", Label = "Mic", NoState = false };
        styles["c:x"] = new ButtonStyle { Icon = "\u2605", NoState = true };
        styles["cam"] = new ButtonStyle();
        string saved = DeckLayout.SerializeStyles(styles);
        var back = DeckLayout.ParseStyles(saved);
        Check("Empty styles are not saved", back.Count == 2 && !back.ContainsKey("cam"));
        Check("Style fields round trip", back["mute"].Color == "#0048FE" && back["mute"].OnColor == "#15803D" && back["mute"].OffColor == null && back["mute"].Label == "Mic");
        Check("Icon and no-state round trip", back["c:x"].Icon == "\u2605" && back["c:x"].NoState);
        var evil = new Dictionary<string, ButtonStyle>();
        evil["mute"] = new ButtonStyle { Label = "a|b=c\td\ne" };
        var evilBack = DeckLayout.ParseStyles(DeckLayout.SerializeStyles(evil));
        Check("Separators in a label can't break saving", evilBack.Count == 1 && evilBack["mute"].Label == "a b c d e");
        Check("Junk styles are ignored", DeckLayout.ParseStyles("garbage\t=x\tmute=#12|1").Count == 0);
        Check("Bad colours are dropped", DeckLayout.ParseStyles("mute=red|||||0").Count == 0);
        Check("Shade lightens", DeckLayout.Shade(Color.FromArgb(0, 0, 0), 0.5).R == 127 && DeckLayout.Shade(Color.FromArgb(200, 200, 200), -0.5).R == 100);
        Check("Colorful defaults", DeckLayout.ColorfulDefault("share") == "#0048FE" && DeckLayout.ColorfulDefault("mute") == "#033C74");
        Color fill; string label;
        var green = new ButtonStyle { OnColor = "#112233", OffColor = "#445566" };
        Check("On colour is used when live", DeckLook.Resolve("mute", new MeetingState { Muted = false }, green, true, out fill, out label) && fill == ColorTranslator.FromHtml("#112233"));
        Check("Off colour is used when muted", DeckLook.Resolve("mute", new MeetingState { Muted = true }, green, true, out fill, out label) && fill == ColorTranslator.FromHtml("#445566"));
        Check("Camera on uses the on colour", DeckLook.Resolve("cam", new MeetingState { CameraOn = true }, green, true, out fill, out label) && fill == ColorTranslator.FromHtml("#112233"));
        Check("Global switch turns state colours off", !DeckLook.Resolve("mute", new MeetingState { Muted = true }, null, false, out fill, out label));
        Check("Per-button switch turns them off", !DeckLook.Resolve("mute", new MeetingState { Muted = true }, new ButtonStyle { NoState = true }, true, out fill, out label));
        Check("No custom colour keeps the default", DeckLook.Resolve("hand", new MeetingState { HandUp = true }, new ButtonStyle { Color = "#000000" }, true, out fill, out label) && fill == DeckLook.Yellow);
    }

    static void Agenda()
    {
        var now = new DateTime(2026, 12, 27, 15, 0, 0, DateTimeKind.Utc);
        Check("A meeting still to come counts", DeckAgenda.IsUpcoming(false, false, "accepted", now.AddHours(1), now));
        Check("A meeting that ended does not", !DeckAgenda.IsUpcoming(false, false, "accepted", now.AddMinutes(-1), now));
        Check("All-day does not count", !DeckAgenda.IsUpcoming(true, false, "", now.AddHours(1), now));
        Check("Cancelled does not count", !DeckAgenda.IsUpcoming(false, true, "", now.AddHours(1), now));
        Check("Declined does not count", !DeckAgenda.IsUpcoming(false, false, "Declined", now.AddHours(1), now));
        Check("Tentative counts", DeckAgenda.IsUpcoming(false, false, "tentativelyAccepted", now.AddHours(1), now));
        Check("In progress shows minutes left", DeckAgenda.Countdown(now.AddMinutes(-10), now.AddMinutes(20), now) == "Now \u00B7 20m left");
        Check("Last minute is ending", DeckAgenda.Countdown(now.AddMinutes(-10), now.AddSeconds(30), now) == "Now \u00B7 ending");
        Check("In 5 minutes", DeckAgenda.Countdown(now.AddMinutes(5), now.AddHours(1), now) == "in 5m");
        Check("A part minute rounds up", DeckAgenda.Countdown(now.AddSeconds(90), now.AddHours(1), now) == "in 2m");
        Check("Under a minute is 1m", DeckAgenda.Countdown(now.AddSeconds(20), now.AddHours(1), now) == "in 1m");
        Check("In an hour", DeckAgenda.Countdown(now.AddHours(1), now.AddHours(2), now) == "in 1h");
        Check("In 1h 30m", DeckAgenda.Countdown(now.AddMinutes(90), now.AddHours(3), now) == "in 1h 30m");
        Check("Starting right now", DeckAgenda.Countdown(now, now.AddHours(1), now).StartsWith("Now"));
        Check("Teams link detected", DeckAgenda.AppOf("https://teams.microsoft.com/l/meetup-join/abc", "") == "Teams");
        Check("Zoom link detected", DeckAgenda.AppOf("", "https://us02web.zoom.us/j/123") == "Zoom");
        Check("Meet link detected", DeckAgenda.AppOf("https://meet.google.com/abc-defg-hij", null) == "Meet");
        Check("No link, no app", DeckAgenda.AppOf("", "Room 4") == null);
        Check("Teams opens in the app", DeckAgenda.AppLink("https://teams.microsoft.com/l/meetup-join/19%3a123?x=1", "Teams") == "msteams:/l/meetup-join/19%3a123?x=1");
        Check("Zoom opens in the app", DeckAgenda.AppLink("https://us02web.zoom.us/j/123456789?pwd=abc", "Zoom") == "zoommtg://us02web.zoom.us/join?action=join&confno=123456789&pwd=abc");
        Check("Zoom without a password", DeckAgenda.AppLink("https://zoom.us/j/555", "Zoom") == "zoommtg://zoom.us/join?action=join&confno=555");
        Check("Other links stay as they are", DeckAgenda.AppLink("https://meet.google.com/abc", "Meet") == "https://meet.google.com/abc");
        Check("Non-web links are refused", DeckAgenda.AppLink("file:///c:/windows/system32/calc.exe", null) == null && DeckAgenda.AppLink("javascript:alert(1)", null) == null && DeckAgenda.AppLink("", null) == null);
        Check("Long subjects are cut", DeckAgenda.Shorten(new string('a', 70), 10).Length == 10 && DeckAgenda.Shorten("  ", 10) == "(no subject)" && DeckAgenda.Shorten("Standup", 10) == "Standup");
        Check("Close colours", DeckAgenda.Close(Color.FromArgb(0, 72, 254), Color.FromArgb(10, 80, 250)) && !DeckAgenda.Close(Color.White, Color.Black));
    }

    static void Header()
    {
        var inv = new System.Globalization.CultureInfo("en-US");
        Check("Clock text", DeckHeader.Clock(new DateTime(2026, 12, 27, 14, 4, 0), inv) == "Sun, Dec 27 \u00B7 2:04 PM");
        Check("Clear day icon", DeckHeader.WeatherIcon(0, true) == "\u2600" && DeckHeader.WeatherIcon(0, false) == "\U0001F319");
        Check("Rain and snow and storm icons", DeckHeader.WeatherIcon(63, true) == "\U0001F327" && DeckHeader.WeatherIcon(73, true) == "\u2744" && DeckHeader.WeatherIcon(95, true) == "\u26C8");
        Check("Unknown code gets a thermometer", DeckHeader.WeatherIcon(1234, true) == "\U0001F321");
        Check("Temperature rounds and shows the unit", DeckHeader.WeatherText(0, true, 59.6, "F") == "\u2600 60\u00B0F" && DeckHeader.WeatherText(3, true, 7.4, "C") == "\u2601 7\u00B0C");
        var a = new DeckHeader.Place { Name = "Springfield", Region = "Illinois", Country = "United States", CountryCode = "US", Lat = 39.8, Lon = -89.6 };
        var b = new DeckHeader.Place { Name = "Springfield", Region = "Missouri", Country = "United States", CountryCode = "US", Lat = 37.2, Lon = -93.3 };
        var list = new List<DeckHeader.Place> { a, b };
        Check("First result when no hint", DeckHeader.PickPlace(list, "Springfield") == a);
        Check("State abbreviation picks the right one", DeckHeader.PickPlace(list, "Springfield, MO") == b);
        Check("State name picks the right one", DeckHeader.PickPlace(list, "Springfield, missouri") == b);
        Check("Unmatched hint keeps the first", DeckHeader.PickPlace(list, "Springfield, ZZ") == a);
        Check("No results is null", DeckHeader.PickPlace(new List<DeckHeader.Place>(), "x") == null);
        Check("Label", a.Label == "Springfield, Illinois, US");
        var saved = DeckHeader.SavePlace(a);
        var back = DeckHeader.LoadPlace(saved);
        Check("Place round trips", back != null && back.Name == "Springfield, Illinois, US" && back.Lat == 39.8 && back.Lon == -89.6);
        Check("Bad places are ignored", DeckHeader.LoadPlace("") == null && DeckHeader.LoadPlace("a|b|c") == null && DeckHeader.LoadPlace("a|99|0") == null && DeckHeader.LoadPlace("a|1") == null && DeckHeader.LoadPlace("|1|2") == null);
    }

    static void CustomHotkeys()
    {
        var b = new CustomButton { Id = "x1", Icon = "*", Label = "Notes", Kind = CustomButton.Url, Target = "https://example.com", Hotkeys = "Ctrl+Alt+X, F21" };
        Check("A custom button with hotkeys is fine", b.Problem() == null && b.HotkeyList().Length == 2 && b.HotkeyList()[0] == "ctrl+alt+x");
        var back = CustomButton.Deserialize(CustomButton.Serialize(new List<CustomButton> { b }));
        Check("Hotkeys round trip", back.Count == 1 && back[0].HotkeyList().Length == 2 && back[0].HotkeyList()[1] == "f21");
        var old = CustomButton.Deserialize("id1\t*\tOld\turl\thttps://example.com\n");
        Check("Buttons saved before hotkeys still load", old.Count == 1 && old[0].Hotkeys == "" && old[0].HotkeyList().Length == 0);
        var bad = new CustomButton { Id = "x2", Icon = "*", Label = "Bad", Kind = CustomButton.Url, Target = "https://example.com", Hotkeys = "banana" };
        Check("A bad hotkey is a problem", bad.Problem() != null && bad.Problem().StartsWith("Hotkey"));
        Check("A reserved hotkey is a problem", new CustomButton { Id = "x3", Icon = "*", Label = "R", Kind = CustomButton.Url, Target = "https://example.com", Hotkeys = "alt+r" }.Problem() != null);
        Check("No clash with the defaults", DeckHotkeys.ClashAll(DeckHotkeys.Defaults(), new List<CustomButton> { b }) == null);
        var clash = new CustomButton { Id = "x4", Icon = "*", Label = "Mine", Kind = CustomButton.Url, Target = "https://example.com", Hotkeys = "f13" };
        string msg = DeckHotkeys.ClashAll(DeckHotkeys.Defaults(), new List<CustomButton> { clash });
        Check("A custom hotkey that matches a built-in is reported", msg != null && msg.Contains("Mute") && msg.Contains("Mine"));
        var twin = new CustomButton { Id = "x5", Icon = "*", Label = "Twin", Kind = CustomButton.Url, Target = "https://example.com", Hotkeys = "ctrl+alt+x" };
        Check("Two custom buttons can't share one", DeckHotkeys.ClashAll(DeckHotkeys.Defaults(), new List<CustomButton> { b, twin }) != null);
        Check("Sixteen custom buttons are allowed", CustomButton.Max == 16);
    }

    static void RealNames()
    {
        // Names as Zoom and Teams give them, including the state in the name, other people's buttons and look-alikes.
        Check("'Mute, currently unmuted' is live (not muted)", P(B("Mute, currently unmuted, Alt+A")).Muted == false);
        Check("'Unmute, currently muted' is muted", P(B("Unmute, currently muted, Alt+A")).Muted == true);
        Check("'Mute (Alt+A)' is live", P(B("Mute (Alt+A)")).Muted == false);
        Check("'Unmute (Alt+A)' is muted", P(B("Unmute (Alt+A)")).Muted == true);
        Check("'mute my microphone' is live", P(B("mute my microphone")).Muted == false);
        Check("'unmute my microphone' is muted", P(B("unmute my microphone")).Muted == true);
        Check("A state in the name beats the verb", P(B("Mute, currently muted")).Muted == true);
        Check("Someone else's Unmute button is ignored", P(B("Mute"), B("Unmute Jane Smith")).Muted == false);
        Check("'Ask to unmute' is ignored", P(B("Mute"), B("Ask to Unmute")).Muted == false);
        Check("'Unmute all' is ignored", P(B("Unmute"), B("Unmute all")).Muted == true);
        Check("'Mute all' and 'Mute participants' are ignored", P(B("Mute all"), B("Mute participants on entry")).Muted == null);
        Check("Mute and Unmute both showing is no reading", P(B("Mute"), B("Unmute")).Muted == null && (P(B("Mute"), B("Unmute")).Unclear & 1) != 0);
        Check("A plain 'Audio' button says nothing", P(B("Audio"), B("Video")).Muted == null && P(B("Audio")).CameraOn == null);
        Check("Audio button with the state in its name", P(B("Audio, muted")).Muted == null);
        Check("Camera: 'Stop Video, currently on' style names", P(B("Stop Video (Alt+V)")).CameraOn == true && P(B("Start Video (Alt+V)")).CameraOn == false);
        Check("Someone else's 'Stop video' is ignored", P(B("Start Video"), B("Stop video of Jane")).CameraOn == false);
        Check("Start and Stop video both showing is no reading", P(B("Start Video"), B("Stop Video")).CameraOn == null);
        Check("'Turn camera on' / 'Turn off camera'", P(B("Turn camera on")).CameraOn == false && P(B("Turn off camera")).CameraOn == true);
        Check("'Lower all hands' is ignored", P(B("Raise hand"), B("Lower all hands")).HandUp == false);
        Check("'Lower Hand' for another person is ignored", P(B("Raise hand"), B("Lower hand of Sam")).HandUp == false);
        Check("'Stop Share' only counts exactly", P(B("Stop Share")).Sharing == true && P(B("Share Screen")).Sharing == false);
        Check("'Share' in another word doesn't count", P(B("Share link with others")).Sharing == null);
        Check("Teams Mic off with Zoom-style Mute both: contradiction", P(B("Mic", true), B("Unmute")).Muted == null);
        var own = P(B("Mute, currently unmuted"), B("Stop Video"), B("Unmute Jane Smith"), B("Chat"));
        Check("Only the user's own buttons are listed for the log", own.OwnNames.Count == 2 && own.OwnNames[0].StartsWith("Mute") && own.OwnNames[1] == "Stop Video");

        // Holding an old value over a reading that can't tell.
        var now = new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);
        var old = new MeetingState { Muted = true };
        var fresh = MeetingState.Parse(new[] { B("Mute") });
        var mergedFresh = new MeetingState().MergedOver(fresh);
        Check("A new reading replaces the old one at once", fresh.MergedOver(old).Muted == false);
        var gone = new MeetingState().MergedOver(fresh, DateTime.UtcNow.AddSeconds(5));
        Check("A value is held for a few seconds when the toolbar can't be read", gone.Muted == false);
        var late = new MeetingState().MergedOver(fresh, DateTime.UtcNow.AddSeconds(MeetingState.HoldSeconds + 5));
        Check("It is dropped after that, so a stale mute is never shown for long", late.Muted == null);
        var clash = MeetingState.Parse(new[] { B("Mute"), B("Unmute") });
        Check("A contradiction is not held over from before", clash.MergedOver(fresh).Muted == null);
        Check("Other fields are still held when one is unclear", MeetingState.Parse(new[] { B("Mute"), B("Unmute"), B("Stop Video") }).MergedOver(old).CameraOn == true);
    }

    static void Pictures()
    {
        Check("img: is a picture icon", DeckIcon.IsPicture("img:1a2b3c4d") && !DeckIcon.IsPicture("\u2B50") && !DeckIcon.IsPicture(null));
        Check("Only img: and 8 hex digits is valid", DeckIcon.IsValidPicture("img:1a2b3c4d") && !DeckIcon.IsValidPicture("img:../../x") && !DeckIcon.IsValidPicture("img:1A2B3C4D") && !DeckIcon.IsValidPicture("img:1a2b3c"));
        var big = DeckIcon.FitTo(512, 256, 128);
        Check("Big pictures shrink keeping their shape", big.Width == 128 && big.Height == 64);
        var small = DeckIcon.FitTo(40, 30, 128);
        Check("Small pictures are not enlarged", small.Width == 40 && small.Height == 30);
        Check("Bad sizes give 1x1", DeckIcon.FitTo(0, 10, 128).Width == 1);
        var b = new CustomButton { Id = "a1b2c3d4", Icon = "img:a1b2c3d4", Label = "Hud", Kind = CustomButton.Url, Target = "https://example.com/" };
        Check("A picture button is fine", b.Problem() == null);
        b.Icon = "img:../x";
        Check("A damaged picture name is a problem", b.Problem() != null);
        b.Icon = "img:a1b2c3d4";
        var back = CustomButton.Deserialize(CustomButton.Serialize(new List<CustomButton> { b }));
        Check("A picture icon survives saving", back.Count == 1 && back[0].Icon == "img:a1b2c3d4");
        Check("Dragging wider makes the deck bigger", DeckLayout.SizeForWidth(100, 500, 600) == 120);
        Check("Dragging narrower shrinks it", DeckLayout.SizeForWidth(100, 500, 400) == 80);
        Check("Size stays between the limits", DeckLayout.SizeForWidth(100, 500, 5000) == DeckLayout.MaxSize && DeckLayout.SizeForWidth(100, 500, 10) == DeckLayout.MinSize);
        Check("Bad widths keep the size", DeckLayout.SizeForWidth(125, 0, 300) == 125);
        var today = new DateTime(2026, 12, 28);
        Check("Today has no day word", DeckAgenda.DayWord(today.AddHours(15), today, false) == "" && DeckAgenda.DayWord(today.AddHours(15), today, true) == "");
        Check("Tomorrow is named", DeckAgenda.DayWord(today.AddDays(1).AddHours(9), today, false) == "Tomorrow, " && DeckAgenda.DayWord(today.AddDays(1).AddHours(9), today, true) == "Tmrw ");
        Check("Later days use the weekday", DeckAgenda.DayWord(today.AddDays(2), today, false) == "Wed, " && DeckAgenda.DayWord(today.AddDays(2), today, true) == "Wed ");
        Check("Coming up always shows two rows", DeckAgenda.ComingUpMax(3) == 2 && DeckAgenda.ComingUpMax(0) == 2 && DeckAgenda.ComingUpMax(6) == 2);
        Check("Keypad is the default style", DeckStyle.Valid(null) == DeckStyle.Keypad && DeckStyle.Valid("Standard") == DeckStyle.Standard && DeckStyle.Valid("junk") == DeckStyle.Keypad);
        var quick = QuickButtons.AddDefaults(new List<CustomButton>());
        Check("Defaults are Google, then ShowHud", quick.Count == 2 && quick[0].Label == "Google" && quick[1].Label == "ShowHud");
        Check("Default quick buttons are valid", quick[0].Problem() == null && quick[1].Problem() == null);
        var mine = new List<CustomButton> { new CustomButton { Id = "m1", Icon = "\u2B50", Label = "My Hud", Kind = CustomButton.Url, Target = "https://showhud.showtechsolutions.com" } };
        var merged = QuickButtons.AddDefaults(mine);
        Check("A button with the same address is not added twice", merged.Count == 2 && merged[0].Label == "My Hud" && merged[1].Label == "Google");
        var full = new List<CustomButton>();
        for (int i = 0; i < QuickButtons.Max; i++) full.Add(new CustomButton { Id = "x" + i, Icon = "\u2B50", Label = "L" + i, Kind = CustomButton.Url, Target = "https://example.com/" + i });
        Check("A full row gets no defaults", QuickButtons.AddDefaults(full).Count == QuickButtons.Max);
        var order = QuickButtons.AddDefaults(new List<CustomButton>());
        Check("Move right works", QuickButtons.Move(order, 0, 1) && order[1].Label == "Google" && order[0].Label == "ShowHud");
        Check("Move past the end does nothing", !QuickButtons.Move(order, 1, 1) && !QuickButtons.Move(order, 0, -1));
        Check("Built-in pictures are known", DeckIcon.IsValidResource("res:google") && !DeckIcon.IsValidResource("res:showops") && !DeckIcon.IsValidResource("res:nope") && DeckIcon.HasPicture("res:showhud") && DeckIcon.HasPicture("img:1a2b3c4d") && !DeckIcon.HasPicture("\u2B50"));
        var backQuick = CustomButton.Deserialize(CustomButton.Serialize(quick));
        Check("Default quick buttons survive saving", backQuick.Count == 2 && backQuick[1].Icon == "res:showhud" && backQuick[1].Target == "https://showhud.showtechsolutions.com/");
        Check("The full date is kept when there is room", DeckHeader.PickClock(new[] { 150, 100, 50 }, 45, 14, 300) == 0);
        Check("The date shortens before the weather is dropped", DeckHeader.PickClock(new[] { 150, 100, 50 }, 45, 14, 170) == 1 && DeckHeader.PickClock(new[] { 150, 100, 50 }, 45, 14, 120) == 2);
        Check("No room even for time and weather", DeckHeader.PickClock(new[] { 150, 100, 50 }, 45, 14, 80) == -1);
        Check("Without weather the full date wins sooner", DeckHeader.PickClock(new[] { 150, 100, 50 }, 0, 14, 150) == 0);
        var stamp = new DateTime(2026, 12, 28, 15, 7, 0);
        var us = new System.Globalization.CultureInfo("en-US");
        Check("Short clock forms", DeckHeader.ClockShort(stamp, us) == "Dec 28 \u00B7 3:07 PM" && DeckHeader.ClockTime(stamp, us) == "3:07 PM");
        Check("Default size is 130 and tiles land on whole pixels", DeckLayout.DefaultSize == 130 && DeckLayout.RoundTo4(66 * 1.3) == 84 && DeckLayout.RoundTo4(74 * 1.3) == 96 && DeckLayout.RoundTo4(3) == 4);
        Check("Tile sizes are multiples of 4 at every size", DeckLayout.RoundTo4(66 * 0.7) % 4 == 0 && DeckLayout.RoundTo4(74 * 2.0) % 4 == 0);
        Check("Columns are kept between 3 and 6", DeckLayout.ClampColumns(1) == 3 && DeckLayout.ClampColumns(9) == 6 && DeckLayout.ClampColumns(5) == 5);
    }

    static void Mute()
    {
        // What is shown
        Check("No meeting: the Windows mic is what shows", MuteLogic.Effective(false, true, false) == true && MuteLogic.Effective(false, false, true) == false && MuteLogic.Effective(false, null, false) == null);
        Check("Meeting, both live", MuteLogic.Effective(true, false, false) == false);
        Check("Meeting muted shows muted", MuteLogic.Effective(true, false, true) == true);
        Check("Windows muted in a meeting shows muted", MuteLogic.Effective(true, true, false) == true);
        Check("Windows muted even when the meeting can't be read shows muted", MuteLogic.Effective(true, true, null) == true);
        Check("Meeting muted even when Windows can't be read shows muted", MuteLogic.Effective(true, null, true) == true);
        Check("Live only counts when both are known", MuteLogic.Effective(true, false, null) == null && MuteLogic.Effective(true, null, false) == null && MuteLogic.Effective(true, null, null) == null);

        // What a press does
        var p = MuteLogic.Decide(false, false, null);
        Check("No meeting, live: mute Windows", p.SetWindowsMuted == true && !p.ToggleMeeting);
        p = MuteLogic.Decide(false, true, null);
        Check("No meeting, muted: unmute Windows", p.SetWindowsMuted == false && !p.ToggleMeeting);
        p = MuteLogic.Decide(false, null, null);
        Check("No meeting, unreadable: do nothing", !p.SetWindowsMuted.HasValue && !p.ToggleMeeting);
        p = MuteLogic.Decide(true, false, false);
        Check("Meeting, both live: mute the meeting only", !p.SetWindowsMuted.HasValue && p.ToggleMeeting);
        p = MuteLogic.Decide(true, false, true);
        Check("Meeting muted: unmute the meeting only", !p.SetWindowsMuted.HasValue && p.ToggleMeeting);
        p = MuteLogic.Decide(true, true, false);
        Check("Windows muted, meeting live: unmute Windows and leave the meeting alone", p.SetWindowsMuted == false && !p.ToggleMeeting);
        p = MuteLogic.Decide(true, true, true);
        Check("Both muted: unmute both", p.SetWindowsMuted == false && p.ToggleMeeting);
        p = MuteLogic.Decide(true, true, null);
        Check("Windows muted, meeting unreadable: unmute Windows, don't touch the meeting", p.SetWindowsMuted == false && !p.ToggleMeeting);
        p = MuteLogic.Decide(true, false, null);
        Check("Meeting unreadable, Windows live: one meeting press", !p.SetWindowsMuted.HasValue && p.ToggleMeeting);
        p = MuteLogic.Decide(true, null, true);
        Check("Windows unreadable, meeting muted: unmute the meeting", !p.SetWindowsMuted.HasValue && p.ToggleMeeting);

        // A quick double press: the second sees what the first set.
        var t0 = new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);
        Check("A just-set state is used for 2.5 seconds", MuteLogic.Expected(true, t0, t0.AddSeconds(1)) == true);
        Check("Then the window is read again", MuteLogic.Expected(true, t0, t0.AddSeconds(3)) == null);
        Check("No recent press means no expectation", MuteLogic.Expected(null, t0, t0) == null);
        bool? meetingMuted = false;
        var first = MuteLogic.Decide(true, false, meetingMuted);
        if (first.ToggleMeeting) meetingMuted = !meetingMuted.Value;
        var second = MuteLogic.Decide(true, false, MuteLogic.Expected(meetingMuted, t0, t0.AddMilliseconds(300)));
        if (second.ToggleMeeting) meetingMuted = !meetingMuted.Value;
        Check("Two quick presses mute then unmute", first.ToggleMeeting && second.ToggleMeeting && meetingMuted == false);
    }

    static int Main()
    {
        Keys();
        State();
        Names();
        Custom();
        RealNames();
        Mute();
        Pictures();
        Themes();
        Looks(); ZoomLinks();
        Hotkeys();
        Layouts();
        Agenda();
        Header();
        CustomHotkeys();
        Console.WriteLine(failures == 0 ? "All passed." : failures + " failed.");
        return failures == 0 ? 0 : 1;
    }
}
