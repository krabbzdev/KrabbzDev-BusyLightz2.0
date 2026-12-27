using System;
using System.Collections.Generic;
using Krabbz.Blynclight;

// Plain console tests for DeckImport. Compile with:
//   csc /r:System.Drawing.dll /r:System.Web.Extensions.dll tests\DeckImportTests.cs src\DeckImport.cs src\DeckModel.cs
static class DeckImportTests
{
    static int failures;

    static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (!ok) failures++;
    }

    // Made-up settings in the shape the old deck saved.
    const string Sample = @"{
      ""theme"": ""Midnight"", ""size_pct"": 150, ""opacity"": 90, ""show_state"": false, ""collapsed"": true,
      ""show_plus_tile"": true, ""show_clock"": false, ""show_weather"": true, ""weather_unit"": ""C"",
      ""weather_place"": {""name"": ""Springfield"", ""label"": ""Springfield, Illinois, US"", ""lat"": 39.8, ""lon"": -89.6},
      ""calendar"": true, ""later_count"": 9, ""x"": 120, ""y"": 80,
      ""layout"": [""hand"", ""mute"", ""c:abc12345"", ""cam""],
      ""button_overrides"": {
        ""mute"": {""label"": ""Mic"", ""icon"": ""M"", ""color"": ""#0048fe"", ""on_color"": ""#15803D"", ""off_color"": ""#B91C1C""},
        ""chat"": {""hidden"": true},
        ""c:abc12345"": {""color"": ""#0F766E"", ""hidden"": true},
        ""bogus"": {""color"": ""#000000""}
      },
      ""custom_tiles"": [
        {""id"": ""abc12345"", ""icon"": ""N"", ""label"": ""Notes"", ""kind"": ""url"", ""target"": ""https://example.com"", ""hotkeys"": [""ctrl+alt+n""]},
        {""id"": ""bad00001"", ""icon"": ""X"", ""label"": ""Broken"", ""kind"": ""url"", ""target"": ""not a url"", ""hotkeys"": []}
      ],
      ""hotkeys"": {""mute"": [""ctrl+alt+x"", ""f13""], ""deck"": [""f21""], ""custom:abc12345"": [""ctrl+alt+n""], ""leave"": [""banana""]}
    }";

    static int Main()
    {
        var r = DeckImport.Read(Sample);
        Check("Theme is kept", r.Theme == "Midnight");
        Check("Size and opacity", r.Size == 150 && r.Opacity == 90);
        Check("Switches are read", r.StateColors == false && r.Collapsed == true && r.PlusTile == true && r.Clock == false && r.Weather == true && r.Calendar == true);
        Check("Later rows are clamped to 6", r.LaterCount == 6);
        Check("Weather unit and place", r.WeatherUnit == "C" && r.WeatherPlace != null && DeckHeader.LoadPlace(r.WeatherPlace).Lat == 39.8);
        Check("Position", r.Position.HasValue && r.Position.Value.X == 120 && r.Position.Value.Y == 80);
        Check("Order is kept", string.Join(",", r.Order.ToArray()) == "hand,mute,c:abc12345,cam");
        Check("Mute style", r.Styles["mute"].Label == "Mic" && r.Styles["mute"].Icon == "M" && r.Styles["mute"].Color == "#0048FE" && r.Styles["mute"].OnColor == "#15803D" && r.Styles["mute"].OffColor == "#B91C1C");
        Check("Hidden built-in", r.Hidden.Count == 1 && r.Hidden[0] == "chat");
        Check("Custom button style kept", r.Styles.ContainsKey("c:abc12345") && r.Styles["c:abc12345"].Color == "#0F766E");
        Check("Unknown button styles are ignored", !r.Styles.ContainsKey("bogus"));
        Check("The good custom button comes over with its id and hotkey", r.Customs.Count == 1 && r.Customs[0].Id == "abc12345" && r.Customs[0].HotkeyList()[0] == "ctrl+alt+n");
        Check("The broken custom button is skipped and said so", r.Notes.Exists(n => n.Contains("Broken")));
        Check("Hidden custom button is said so", r.Notes.Exists(n => n.Contains("hidden button of your own")));
        Check("Built-in hotkeys come over", r.Hotkeys["mute"].Length == 2 && r.Hotkeys["mute"][1] == "f13" && r.Hotkeys["deck"][0] == "f21");
        Check("An unusable hotkey is left at its default and said so", !r.Hotkeys.ContainsKey("leave") && r.Notes.Exists(n => n.Contains("Leave")));

        var empty = DeckImport.Read("{}");
        Check("An empty file gives the old default theme", empty.Theme == "ShowTech Blue" && empty.Customs.Count == 0 && empty.Notes.Count == 0);
        Check("Not JSON is refused", DeckImport.Read("garbage").Notes.Count == 1 && DeckImport.Read("[1,2]").Notes.Count == 1 && DeckImport.Read("").Notes.Count == 1);
        Check("Unknown theme is said so", DeckImport.Read("{\"theme\": \"Neon\"}").Theme == null);
        Check("Wrong types don't crash", DeckImport.Read("{\"size_pct\": \"big\", \"layout\": 5, \"custom_tiles\": \"x\", \"hotkeys\": []}").Size == null);
        Check("Bad weather place is said so", DeckImport.Read("{\"weather_place\": {\"lat\": \"x\"}}").Notes.Count == 1);

        var clash = DeckImport.Read("{\"hotkeys\": {\"mute\": [\"f21\"], \"deck\": [\"f21\"]}}");
        Check("A clash drops the hotkeys and says so", clash.Hotkeys.Count == 0 && clash.Notes.Exists(n => n.Contains("not imported")));

        Console.WriteLine(failures == 0 ? "All passed." : failures + " failed.");
        return failures == 0 ? 0 : 1;
    }
}
