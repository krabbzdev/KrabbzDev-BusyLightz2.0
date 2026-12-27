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

    static void Looks()
    {
        Color fill; string label;
        Check("Muted is red", DeckLook.TryGet("mute", new MeetingState { Muted = true }, out fill, out label) && fill == DeckLook.Red && label == "Muted");
        Check("Mic live is green", DeckLook.TryGet("mute", new MeetingState { Muted = false }, out fill, out label) && fill == DeckLook.Green);
        Check("Camera on is green", DeckLook.TryGet("cam", new MeetingState { CameraOn = true }, out fill, out label) && fill == DeckLook.Green);
        Check("Camera off keeps the normal look", !DeckLook.TryGet("cam", new MeetingState { CameraOn = false }, out fill, out label));
        Check("Camera off has a label", DeckLook.OffLabel("cam", new MeetingState { CameraOn = false }) == "Cam Off");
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

    static int Main()
    {
        Keys();
        State();
        Names();
        Custom();
        Themes();
        Looks();
        Hotkeys();
        Console.WriteLine(failures == 0 ? "All passed." : failures + " failed.");
        return failures == 0 ? 0 : 1;
    }
}
