using System;
using System.Globalization;
using System.Linq;
using CarrierDeckTrainer;

internal static class PreferencesTests
{
    static int checks;
    static void Require(bool pass, string check)
    {
        if (!pass) throw new Exception(check);
        ++checks;
    }

    static void Main()
    {
        var defaults = new Preferences();
        Require(defaults.Keys.SequenceEqual(new[] { "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9" }), "Default hotkeys");
        Require(defaults.Rates.SequenceEqual(new[] { 10, 10, 10, 10, 10 }), "Default rates");
        int[] chords;
        Require(HotKeys.Parse(defaults.Keys, out chords) == null && chords[0] == (0x70 << 16), "F1");
        Require(chords[4] == (0x74 << 16) && chords[5] == (0x75 << 16) && chords[6] == (0x76 << 16) && chords[7] == (0x77 << 16) && chords[8] == (0x78 << 16), "F5, F8, F9");
        foreach (string name in new[] { "", "Alt+", "Shift+Shift+A", "F01", "F0", "F25", "A+B", "F+1", "Ctrl+F-1", "F1", "Win+F3", "F 6", "!" })
        {
            var keys = new Preferences().Keys;
            keys[5] = name;
            Require(HotKeys.Parse(keys, out chords) != null, "Reject " + name);
        }
        Require(HotKeys.Parse(new[] { "F1" }, out chords) != null, "Reject wrong length");
        var configured = new Preferences { Sound = false, Pin = true, Tray = false };
        configured.Keys = new[] { "Ctrl+Shift+F24", "Alt+q", "9", "F3", "Ctrl+F5", "F6", "F7", "Shift+Ctrl+6", "Alt+Ctrl+Shift+F2" };
        Require(HotKeys.Parse(configured.Keys, out chords) == null, "Combo accepted");
        Require(chords.SequenceEqual(new[] { 0x870006, 0x510001, 0x390000, 0x720000, 0x740002, 0x750000, 0x760000, 0x360006, 0x710007 }), "VK encoding");
        foreach (int value in new[] { 2, 5, 10, 20, 50, 100 })
        {
            configured.Rates[0] = 20;
            configured.Rates[1] = 5;
            configured.Rates[2] = value;
            configured.Rates[3] = 100;
            configured.Rates[4] = 2;
            configured.Language = "en-US";
            var saved = configured.Encode();
            Require(saved.Length == 6 && saved.All(s => " Keys Rates Pin Sound Tray Language ".Contains(" " + s.Split('=')[0] + " ")), "No game state");
            var loaded = Preferences.Decode(saved);
            Require(loaded.Language=="en-US", "Language round trip");
            Require(loaded.Rates.SequenceEqual(configured.Rates), "Rate round trip " + value.ToString(CultureInfo.InvariantCulture));
            Require(loaded.Keys.SequenceEqual(configured.Keys), "Keys round trip");
            Require(!loaded.Sound && loaded.Pin && !loaded.Tray, "Toggles round trip");
        }
        configured.Keys[1] = "shift+ctrl+f24";
        Require(HotKeys.Parse(configured.Keys, out chords) != null, "Duplicate modifier order");
        var bad = Preferences.Decode(new[] { "Rates=0,50", "Pin=maybe", "Sound=garbage", "Enabled=True", "Keys=F1,F2,F3,F4,F8,F8" });
        Require(!bad.Pin && bad.Sound && bad.Tray && bad.Keys.SequenceEqual(defaults.Keys), "Fallback");
        Require(bad.Rates.SequenceEqual(new[] { 10, 50, 10, 10, 10 }), "Independent validation");
        var stock = Preferences.Decode(new[] { "Keys=F1,F2,F3,F4,F8,F9", "Rates=10,10" });
        Require(stock.Keys.SequenceEqual(defaults.Keys) && stock.Rates.SequenceEqual(defaults.Rates), "v0.9.0 defaults");
        string[] old = { "Alt+F5", "Ctrl+Y", "Shift+F1", "F10", "Ctrl+F8", "9" };
        var legacy = Preferences.Decode(new[] { "Keys=" + String.Join(",", old), "Rates=2,100", "Pin=True", "Sound=False", "Tray=False" });
        Require(legacy.Keys.Where((x, i) => i < 4 || i >= 7).SequenceEqual(old), "Custom legacy shortcuts preserved");
        Require(legacy.Keys[4] == "F5" && legacy.MigrationNotice == null, "Modified F5 is a separate chord");
        Require(legacy.Rates.SequenceEqual(new[] { 2, 100, 10, 10, 10 }), "Legacy rates");
        Require(legacy.Pin && !legacy.Sound && !legacy.Tray, "Legacy UI preferences");
        for (int i = 0; i < old.Length; i++)
        {
            string[] keys = (string[])old.Clone();
            keys[i] = "f5";
            var upgraded = Preferences.Decode(new[] { "Keys=" + String.Join(",", keys) });
            Require(upgraded.Keys.Where((x, j) => j < 4 || j >= 7).SequenceEqual(keys), "Legacy F5 binding preserved");
            Require(upgraded.Keys[4] == "F8" && upgraded.MigrationNotice.Contains("F8"), "Free alternate key");
            Require(HotKeys.Parse(upgraded.Keys, out chords) == null, "Valid after migration");
            var reloaded = Preferences.Decode(upgraded.Encode());
            Require(reloaded.Keys.SequenceEqual(upgraded.Keys) && reloaded.MigrationNotice == null, "Stable reloading");
        }
        var crowded = Preferences.Decode(new[] { "Keys=F8,F10,F9,F7,F6,F5", "Rates=20,50,0" });
        Require(crowded.Keys.SequenceEqual(new[] { "F8", "F10", "F9", "F7", "F11", "F13", "F14", "F6", "F5" }), "Last free candidate");
        Require(crowded.Rates.SequenceEqual(new[] { 20, 50, 10, 10, 10 }), "Invalid ground crew rate defaults independently");
        Require(HotKeys.Parse(old, out chords) != null, "Reject six keys outside config migration");
        var v091=Preferences.Decode(new[]{"Keys=F1,F6,F7,F4,F5,F8,F9","Rates=20,50,100","Sound=False","Pin=True","Tray=False"});
        Require(v091.Keys.SequenceEqual(new[]{"F1","F6","F7","F4","F5","F10","F11","F8","F9"}),"Preserve v0.9.1 conflicts");
        Require(v091.Rates.SequenceEqual(new[]{20,50,100,10,10}) && !v091.Sound && v091.Pin && !v091.Tray,"v0.9.1 options");
        Require(v091.Language=="zh-CN" && Preferences.Decode(new[]{"Language=fr-FR"}).Language=="zh-CN","Missing/invalid language");
        foreach (string language in new[]{"zh-CN","en-US"}) {
            Texts.Language=language;
            foreach (string key in Texts.Keys) {
                string message=Texts.Get(key,5,6,7,8);
                Require(!String.IsNullOrWhiteSpace(message) && message!="—","Missing "+key);
                if(language=="en-US")Require(!message.Any(ch=>ch>=0x4e00 && ch<=0x9fff),"Untranslated "+key);
            }
        }
        Require(Texts.Get("Unknown.Key")=="—","Missing key fallback");
        Require(Texts.Resolve(Texts.Msg("Fleet.Check",5,6)).Contains("5/6"),"Dynamic message");
        Texts.Language="zh-CN";
        Require(Texts.Resolve(Texts.Msg("Key.Busy","F7")+"\u001eKey.Retain").Contains("已保留"),"Hotkey message");
        Console.WriteLine("Preferences: {0} checks passed (in-memory only, no global hooks or user settings).", checks);
    }
}
