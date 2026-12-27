using System;
using System.Collections.Generic;
using System.Drawing;
using System.Web.Script.Serialization;

namespace Krabbz.Blynclight
{
    // What an old Meeting Deck settings file (%APPDATA%\MeetingDeck\settings.json) holds, mapped onto this app's
    // deck settings. No Windows calls, so it is unit tested (tests/DeckImportTests.cs). Anything it can't use is
    // left null and listed in Notes, never guessed.
    class DeckImportResult
    {
        public string Theme;
        public int? Size, Opacity, LaterCount;
        public bool? StateColors, Collapsed, PlusTile, Clock, Weather, Calendar;
        public string WeatherPlace, WeatherUnit;
        public List<string> Order = new List<string>();
        public List<string> Hidden = new List<string>();
        public Dictionary<string, ButtonStyle> Styles = new Dictionary<string, ButtonStyle>();
        public List<CustomButton> Customs = new List<CustomButton>();
        public Dictionary<string, string[]> Hotkeys = new Dictionary<string, string[]>();
        public Point? Position;
        public List<string> Notes = new List<string>();
    }

    static class DeckImport
    {
        static readonly string[] BuiltIn = { "mute", "cam", "hand", "share", "chat", "people", "thumbs", "leave" };

        static Dictionary<string, object> Obj(object value) { return value as Dictionary<string, object>; }

        static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            return d != null && d.TryGetValue(key, out v) && v is string ? (string)v : null;
        }

        static bool? Flag(Dictionary<string, object> d, string key)
        {
            object v;
            return d != null && d.TryGetValue(key, out v) && v is bool ? (bool?)(bool)v : null;
        }

        static int? Whole(Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null || v is bool || v is string) return null;
            try { return (int)Math.Round(Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture)); }
            catch (Exception) { return null; }
        }

        public static DeckImportResult Read(string json)
        {
            var result = new DeckImportResult();
            Dictionary<string, object> root;
            try { root = Obj(new JavaScriptSerializer().DeserializeObject(json)); }
            catch (Exception) { root = null; }
            if (root == null) { result.Notes.Add("The file isn't a Meeting Deck settings file."); return result; }

            // The old default theme was ShowTech Blue; this app's default follows its own Light or Dark.
            string theme = Str(root, "theme") ?? "ShowTech Blue";
            if (Array.IndexOf(DeckThemes.Names, theme) >= 0) result.Theme = theme;
            else result.Notes.Add("The theme \"" + theme + "\" isn't available here.");

            int? size = Whole(root, "size_pct");
            if (size.HasValue) result.Size = DeckLayout.ClampSize(size.Value);
            int? opacity = Whole(root, "opacity");
            if (opacity.HasValue) result.Opacity = Math.Max(40, Math.Min(100, opacity.Value));
            result.StateColors = Flag(root, "show_state");
            result.Collapsed = Flag(root, "collapsed");
            result.PlusTile = Flag(root, "show_plus_tile");
            result.Clock = Flag(root, "show_clock");
            result.Weather = Flag(root, "show_weather");
            result.Calendar = Flag(root, "calendar");
            int? later = Whole(root, "later_count");
            if (later.HasValue) result.LaterCount = Math.Max(0, Math.Min(6, later.Value));
            string unit = Str(root, "weather_unit");
            if (unit == "C" || unit == "F") result.WeatherUnit = unit;

            var place = Obj(root.ContainsKey("weather_place") ? root["weather_place"] : null);
            if (place != null)
            {
                object lat, lon;
                if (place.TryGetValue("lat", out lat) && place.TryGetValue("lon", out lon) && !(lat is string) && !(lon is string))
                {
                    var p = new DeckHeader.Place { Name = Str(place, "label") ?? Str(place, "name") ?? "", Lat = Convert.ToDouble(lat, System.Globalization.CultureInfo.InvariantCulture), Lon = Convert.ToDouble(lon, System.Globalization.CultureInfo.InvariantCulture) };
                    string saved = p.Name.Length == 0 ? null : DeckHeader.SavePlace(p);
                    if (saved != null && DeckHeader.LoadPlace(saved) != null) result.WeatherPlace = saved;
                }
                if (result.WeatherPlace == null) result.Notes.Add("The weather place couldn't be read; set it again in Title bar.");
            }

            int? x = Whole(root, "x"), y = Whole(root, "y");
            if (x.HasValue && y.HasValue) result.Position = new Point(x.Value, y.Value);

            // Your own buttons, with the same ids so the saved order still matches.
            var customIds = new List<string>();
            var tiles = root.ContainsKey("custom_tiles") ? root["custom_tiles"] as System.Collections.IEnumerable : null;
            if (tiles != null && !(root["custom_tiles"] is string))
            {
                foreach (object o in tiles)
                {
                    var d = Obj(o);
                    if (d == null) continue;
                    var b = new CustomButton { Id = Str(d, "id") ?? CustomButton.NewId(), Icon = Str(d, "icon") ?? "\u2B50", Label = Str(d, "label") ?? "", Kind = Str(d, "kind") ?? "", Target = Str(d, "target") ?? "" };
                    object hk;
                    var hotkeys = new List<string>();
                    if (d.TryGetValue("hotkeys", out hk) && hk is System.Collections.IEnumerable && !(hk is string))
                        foreach (object h in (System.Collections.IEnumerable)hk) if (h is string) hotkeys.Add((string)h);
                    b.Hotkeys = string.Join(", ", hotkeys.ToArray());
                    string problem = b.Problem();
                    if (problem != null && b.Hotkeys.Length > 0)
                    {
                        b.Hotkeys = "";   // keep the button, drop a hotkey this app can't register
                        problem = b.Problem();
                        if (problem == null) result.Notes.Add("The button \"" + b.Label + "\" lost its hotkey, which isn't usable here.");
                    }
                    if (problem != null) { result.Notes.Add("Skipped the button \"" + b.Label + "\": " + problem); continue; }
                    if (result.Customs.Count >= CustomButton.Max) { result.Notes.Add("Skipped the button \"" + b.Label + "\": too many buttons."); continue; }
                    result.Customs.Add(b);
                    customIds.Add(b.Id);
                }
            }

            var layout = root.ContainsKey("layout") ? root["layout"] as System.Collections.IEnumerable : null;
            if (layout != null && !(root["layout"] is string))
                foreach (object o in layout) if (o is string) result.Order.Add((string)o);

            var overrides = Obj(root.ContainsKey("button_overrides") ? root["button_overrides"] : null);
            if (overrides != null)
            {
                foreach (var pair in overrides)
                {
                    var d = Obj(pair.Value);
                    if (d == null) continue;
                    bool builtIn = Array.IndexOf(BuiltIn, pair.Key) >= 0;
                    if (!builtIn && !(pair.Key.StartsWith("c:") && customIds.Contains(pair.Key.Substring(2)))) continue;
                    var style = new ButtonStyle();
                    string color = Str(d, "color"), on = Str(d, "on_color"), off = Str(d, "off_color"), label = Str(d, "label"), icon = Str(d, "icon");
                    if (DeckLayout.ValidHex(color)) style.Color = color.ToUpperInvariant();
                    if (DeckLayout.ValidHex(on)) style.OnColor = on.ToUpperInvariant();
                    if (DeckLayout.ValidHex(off)) style.OffColor = off.ToUpperInvariant();
                    if (!string.IsNullOrWhiteSpace(label)) style.Label = label.Trim();
                    if (!string.IsNullOrWhiteSpace(icon)) style.Icon = icon.Trim();
                    if (!style.IsEmpty) result.Styles[pair.Key] = style;
                    if (Flag(d, "hidden") == true)
                    {
                        if (builtIn) result.Hidden.Add(pair.Key);
                        else result.Notes.Add("A hidden button of your own (\"" + (Str(d, "label") ?? pair.Key) + "\") is shown here: remove it in Settings if you don't want it.");
                    }
                }
            }

            // Hotkeys: only the ones that changed are saved in the old file, same names as here ("custom:ID" for your own).
            var hk2 = Obj(root.ContainsKey("hotkeys") ? root["hotkeys"] : null);
            if (hk2 != null)
            {
                foreach (var pair in hk2)
                {
                    var list = pair.Value as System.Collections.IEnumerable;
                    if (list == null || pair.Value is string) continue;
                    var combos = new List<string>();
                    foreach (object o in list) if (o is string) combos.Add((string)o);
                    string error;
                    var parsed = DeckHotkeys.ParseList(string.Join(", ", combos.ToArray()), out error);
                    if (pair.Key.StartsWith("custom:"))
                    {
                        string id = pair.Key.Substring(7);
                        foreach (var b in result.Customs)
                            if (b.Id == id && parsed != null) b.Hotkeys = string.Join(", ", parsed);
                        if (parsed == null) result.Notes.Add("A hotkey for one of your buttons can't be used here: " + error);
                    }
                    else if (Array.IndexOf(DeckHotkeys.Ids, pair.Key) >= 0)
                    {
                        if (parsed != null) result.Hotkeys[pair.Key] = parsed;
                        else result.Notes.Add("The hotkey for " + DeckHotkeys.Label(pair.Key) + " can't be used here: " + error);
                    }
                }
                var all = DeckHotkeys.Defaults();
                foreach (var pair in result.Hotkeys) all[pair.Key] = pair.Value;
                string clash = DeckHotkeys.ClashAll(all, result.Customs);
                if (clash != null)
                {
                    result.Hotkeys.Clear();
                    foreach (var b in result.Customs) b.Hotkeys = "";
                    result.Notes.Add("Hotkeys were not imported: " + clash);
                }
            }
            return result;
        }
    }
}
