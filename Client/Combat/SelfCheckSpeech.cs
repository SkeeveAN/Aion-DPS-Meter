using AionDPS.Aion2;
using AionDPS.Ui;

namespace AionDPS.Combat;

/// <summary>The voice of the boss casts: a sentence is in one language, the one of the voice that speaks it, and a name the Windows voices read wrongly reaches them in a spelling they read right.</summary>
public static class SelfCheckSpeech
{
    public static bool Run()
    {
        Console.WriteLine("[selftest] Voice of the boss casts (one language per sentence, the voice that speaks it, spellings):");
        bool ok = true;
        var loc = LocalizationManager.Instance;
        string before = loc.Language;
        DateTime at = new(2026, 12, 28, 21, 40, 0);
        var settings = new MeterSettings { CombatCastsOfAllMonsters = true, CombatLudraGuide = true };

        // what the voice says about a cast on the player, when the voice speaks another language than the program
        string? Said(int skill, string voice)
        {
            var dir = new Aion2EntityDirectory();
            dir.Combat.NoteWindup(new CastNotice(100, skill, 100, at, 1500, 0, 0, 0, 0, false));
            CastRowData row = CombatOverlayData.Casts(dir, settings, at.AddMilliseconds(400), voice, all: true).Single();
            return CastSpeech.Sentence(settings, row.Name, true, false, false, voice);
        }

        // skill 1601520 is the butterfly of the prison guard Santra; 1000090 has no name but a shape, 1801830 a mechanic's name of ours, 1803080 the title of the Ludra guide
        const int butterfly = 1601520, circle = 1000090, scythes = 1801830, tail = 1803080;
        try
        {
            loc.Language = "de";
            string?[] english = { Said(butterfly, "en"), Said(circle, "en"), Said(scythes, "en"), Said(tail, "en") };
            loc.Language = "en";
            string?[] german = { Said(butterfly, "de"), Said(circle, "de"), Said(scythes, "de"), Said(tail, "de") };
            bool one = english.SequenceEqual(new[] { "Illusory Butterfly on you", "Attack in a circle on you", "Scythe summon on you", "Tail on you" })
                && german.SequenceEqual(new[] { "Illusionsschmetterling auf dich", "Angriff im Kreis auf dich", "Sensen-Beschwörung auf dich", "Schwanz auf dich" });
            Console.WriteLine($"  -> an English voice in the German program says \"{string.Join("\", \"", english)}\", a German one in the English program \"{string.Join("\", \"", german)}\": {one}");
            ok &= one;
        }
        finally
        {
            loc.Language = before;
        }

        // every name the game has in the language is used, also one a skill borrows from another (Rahu's 1802680, and 1502590 with a shape); a monster's skill the game has no text for
        // (1810130) or nobody knows (1000030) is an "Attack", as in the game, not an English name or a number between German words
        string?[] names = { Said(1802680, "de"), Said(1502590, "de"), Said(1810130, "de"), Said(1000030, "de"), Said(1802680, "en"), Said(1810130, "en"), Said(1000030, "en") };
        bool native = names.SequenceEqual(new[] { "Lanze der Brechung auf dich", "Bodenwucht auf dich", "Angriff auf dich", "Angriff auf dich", "Refracting Spear on you", "Frostbind on you", "Attack on you" });
        Console.WriteLine($"  -> a German voice says no English name and no number: \"{string.Join("\", \"", names.Take(4))}\"; an English one \"{string.Join("\", \"", names.Skip(4).Take(3))}\": {native}");
        ok &= native;

        // the voice that speaks: the chosen one, else one of the chosen language, else one of the program's; Windows' own choice comes last
        SpeechVoice czech = new("cz", "cs-CZ", "Jakub", false), katja = new("k", "de-DE", "Katja", true), hedda = new("h", "de-DE", "Hedda", true), zira = new("z", "en-US", "Zira", true);
        SpeechVoice[] voices = { czech, katja, hedda, zira };
        bool speaks = CastSpeech.VoiceOf("h", "de-DE", "en", voices, "z") == hedda
            && CastSpeech.VoiceOf("", "en-US", "de", voices, "k") == zira // only the language was changed in the settings
            && CastSpeech.VoiceOf("", "en-GB", "de", voices, "k") == zira // the same language from another country
            && CastSpeech.VoiceOf("gone", "de-DE", "en", voices, "z") == katja // the voice was removed from Windows
            && CastSpeech.VoiceOf("", "", "de", voices, "z") == katja // nothing chosen yet, German program on an English Windows
            && CastSpeech.VoiceOf("", "", "en", voices, "k") == zira // not the Czech one, although the program has no Czech texts
            && CastSpeech.VoiceOf("", "", "fr", voices, "k") == katja // no French voice
            && CastSpeech.VoiceOf("", "", "fr", voices, "gone") == czech
            && CastSpeech.VoiceOf("", "", "de", Array.Empty<SpeechVoice>(), "") is null;
        Console.WriteLine($"  -> a sentence is spoken by a voice of its language, also when none was chosen or the chosen one is gone: {speaks}");
        ok &= speaks;

        // what the voices are given: the names they read as English or split in the wrong place are written as they sound, everything else stays as it is
        bool spelled = SpokenForms.For("Illusionsschmetterling auf dich", "de") == "Illuhsionsschmetterling auf dich"
            && SpokenForms.For("Od-Sturm auf alle, tödlich", "de") == "Oht-Sturm auf alle, tödlich"
            && SpokenForms.For("Klinge des Grolls auf dich", "de") == "Klinge des Grols auf dich"
            && SpokenForms.For("Groll auf dich. Oder Odyssee", "de") == "Groll auf dich. Oder Odyssee" // only the whole word
            && SpokenForms.For("Illusion on you", "en") == "Illusion on you"
            && SpokenForms.For("Illusion sur vous", "fr") == "Illusion sur vous";
        Console.WriteLine($"  -> German names the voices read wrongly are given to them as they sound, only there: {spelled}");
        ok &= spelled;
        return ok;
    }
}
