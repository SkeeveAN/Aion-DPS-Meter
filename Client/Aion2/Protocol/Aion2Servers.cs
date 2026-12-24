namespace AionDPS.Aion2.Protocol;

/// <summary>
/// Aion 2 server ids as the game sends them (the two bytes after the own character's name) and the
/// server each one is. The names are the game's own text (ServerName_&lt;id&gt;_desc in the client's
/// L10NString, checked 2026-10-07; the English spelling is used, the game spells a few names differently
/// per language): ids 1001-1560 are Elyos, 2001-2560 Asmodians, six blocks each, with the same name at the
/// same place in every block (the first block of each faction differs slightly). Only block 13/23 is
/// confirmed to be Europe (real characters and party-window server tags: 1303/1304 Aahz and Boulenbouche,
/// Xooby [Tri] = 2303, zyxx [Ber] = 2308); the live servers per region are those of NCSOFT's launch notice "Server Matchmaking" (see the Regions table). The matching of Elyos and Asmodian servers into one world (Kaisinel with Lumiel at launch) changes from time to time, so nothing here depends on it: a player's faction is the faction of his own server.
/// </summary>
public static class Aion2Servers
{
    private static readonly string[] Elyos13 = { "Siel", "Nezekan", "Vaizel", "Kaisinel", "Yustiel", "Ariel", "Fregion", "Meslamtaeda", "Hithanya", "Nania", "Tahavatha", "Luteros", "Phernos", "Daminu", "Kasaka", "Bakarma", "Tsenka", "Kochi", "Ishtar", "Tiamat", "Gauss", "Lamuatan", "Nathara", "Talisra", "Zumion", "Nahid", "Asahr", "Caelid", "Laveis", "Perion", "Dramata", "Reda", "Auldor", "Vakron", "Narun", "Gartua", "Chloris", "Ione", "Teina", "Dymones", "Bargott", "Atheron", "Ruthilis", "Siliator", "Idris", "Satia", "Estian", "Rahu", "Rhanman", "Hebran", "Urahum", "Lakshmi", "Thamon", "Tiere", "Duduri", "Derkos", "Dundu", "Holyaul", "Poeta", "Verteron" };
    private static readonly string[] Elyos10 = { "Siel", "Nezekan", "Vaizel", "Kaisinel", "Yustiel", "Ariel", "Fregion", "Meslamtaeda", "Hithanya", "Nania", "Tahavatha", "Luteros", "Phernos", "Daminu", "Kasaka", "Bakarma", "Tsenka", "Kochi", "Ishtar", "Tiamat", "Poeta", "Verteron", "Nathara", "Talisra", "Zumion", "Nahid", "Asahr", "Caelid", "Laveis", "Perion", "Dramata", "Reda", "Auldor", "Vakron", "Narun", "Gartua", "Chloris", "Ione", "Teina", "Dymones", "Bargott", "Atheron", "Ruthilis", "Siliator", "Idris", "Satia", "Estian", "Rahu", "Rhanman", "Hebran", "Urahum", "Lakshmi", "Thamon", "Tiere", "Duduri", "Derkos", "Dundu", "Holyaul" };
    private static readonly string[] Asmo23 = { "Israphel", "Zikel", "Triniel", "Lumiel", "Marchutan", "Azphel", "Ereshkigal", "Beritra", "Nemon", "Hadala", "Ludra", "Ulgorn", "Munin", "Odar", "Zemurru", "Kromede", "Quai", "Baba", "Fafnir", "Indnath", "Agnita", "Atiel", "Tassin", "Heladrir", "Valdemar", "Lagta", "Gerod", "Urd", "Ecco", "Giselle", "Kashapa", "Stof", "Berk", "Nuakum", "Grisilla", "Santras", "Reuben", "Hugo", "Kraki", "Hystan", "Rathman", "Sigebert", "Nazmun", "Gelcos", "Paton", "Pelleir", "Elvida", "Ketu", "Pydeon", "Notun", "Murute", "Rotan", "Kwapo", "Duanka", "Brok", "Valter", "Purakhi", "Ignus", "Ishalgen", "Altgard" };
    private static readonly string[] Asmo20 = { "Israphel", "Zikel", "Triniel", "Lumiel", "Marchutan", "Azphel", "Ereshkigal", "Beritra", "Nemon", "Hadala", "Ludra", "Ulgorn", "Munin", "Odar", "Zemurru", "Kromede", "Quai", "Baba", "Fafnir", "Indnath", "Ishalgen", "Altgard", "Agnita", "Atiel", "Valdemar", "Lagta", "Gerod", "Urd", "Ecco", "Giselle", "Kashapa", "Stof", "Berk", "Nuakum", "Grisilla", "Santras", "Reuben", "Hugo", "Kraki", "Hystan", "Rathman", "Sigebert", "Nazmun", "Gelcos", "Paton", "Pelleir", "Elvida", "Ketu", "Pydeon", "Notun", "Murute", "Rotan", "Kwapo", "Duanka", "Brok", "Valter", "Purakhi", "Ignus" };

    // The region is the digit after the faction digit: 1 NA East, 2 NA West, 3 Europe, 4 LATAM, 5 Asia
    // (aion2.run, matching the client's six id blocks; only Europe is confirmed with real characters so
    // far - the game server address every upload carries will confirm the others). The first N servers of a
    // block are the live ones of that region; block 10 and the ids beyond are labelled "Name [id]".
    private static readonly Dictionary<int, (string Name, int PerFaction)> Regions = new()
    {
        [1] = ("NA East", 9),
        [2] = ("NA West", 5),
        [3] = ("Europe", 23),
        [4] = ("LATAM", 6),
        [5] = ("Asia", 10),
    };

    /// <summary>True for an id that names a server of the table (faction digit 1 or 2, region block 0-5, a number the block lists); false for numbers that only look like one (1801, 2819, 2823).</summary>
    public static bool IsKnown(int serverId)
    {
        int faction = serverId / 1000;
        int block = serverId / 100 % 10;
        int index = serverId % 100 - 1;
        if (faction is not (1 or 2) || index < 0 || block > 5)
        {
            return false;
        }

        return index < (faction == 1 ? (block == 0 ? Elyos10 : Elyos13) : (block == 0 ? Asmo20 : Asmo23)).Length;
    }

    /// <summary>The region of a server for the event timetable ("nae", "naw", "eu", "latam", "asia"), null for an id that is no server of the table or lies in block 10/20 (region unknown).</summary>
    public static string? RegionCodeOf(int serverId) =>
        !IsKnown(serverId) ? null : (serverId / 100 % 10) switch { 1 => "nae", 2 => "naw", 3 => "eu", 4 => "latam", 5 => "asia", _ => null };

    public static string NameOf(int serverId)
    {
        int faction = serverId / 1000;
        int block = serverId / 100 % 10;
        int index = serverId % 100 - 1;
        if (faction is not (1 or 2) || index < 0 || block > 5)
        {
            return $"Aion 2 server {serverId}";
        }

        string[] names = faction == 1 ? (block == 0 ? Elyos10 : Elyos13) : (block == 0 ? Asmo20 : Asmo23);
        if (index >= names.Length)
        {
            return $"Aion 2 server {serverId}";
        }

        return Regions.TryGetValue(block, out var region) && index < region.PerFaction
            ? $"{region.Name} - {names[index]}"
            : $"{names[index]} [{serverId}]";
    }

    private static Dictionary<string, Dictionary<string, string>>? _localNames;

    /// <summary>
    /// The name of the server in the player's language as the game's own text spells it (assets/i18n/server_names.json, made by Tools/aion2-dat/build_server_names.py from
    /// ServerName_&lt;id&gt;_desc): "Hogalum" for Tsenka in German, "Tahabata" for Tahavatha in French. The English name is the key of the database and the uploads
    /// (<see cref="NameOf"/>); this one is for what a window shows. The client has no texts for Chinese: English.
    /// </summary>
    public static string LocalizedNameOf(int serverId, string language)
    {
        string name = NameOf(serverId);
        int cut = name.LastIndexOf(" - ", StringComparison.Ordinal);
        string head = cut >= 0 ? name[..(cut + 3)] : "";
        string rest = cut >= 0 ? name[(cut + 3)..] : name;
        int bracket = rest.IndexOf(" [", StringComparison.Ordinal);
        string baseName = bracket >= 0 ? rest[..bracket] : rest;
        string tail = bracket >= 0 ? rest[bracket..] : "";
        _localNames ??= LoadLocalNames();
        return _localNames.TryGetValue(baseName, out var byLanguage) && byLanguage.TryGetValue(language, out string? local) ? head + local + tail : name;
    }

    /// <summary>The name of the server for the interface: "Kaisinel (EU)".</summary>
    public static string ShortNameOf(int serverId, string language)
    {
        string name = LocalizedNameOf(serverId, language);
        return name.StartsWith("Europe - ", StringComparison.Ordinal) ? name["Europe - ".Length..] + " (EU)" : name;
    }

    private static Dictionary<string, Dictionary<string, string>> LoadLocalNames()
    {
        try
        {
            string path = System.IO.Path.Combine(AionDPS.Update.AssetStore.ShippedRoot, "i18n", "server_names.json");
            if (System.IO.File.Exists(path))
            {
                return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(System.IO.File.ReadAllText(path)) ?? new();
            }
        }
        catch (Exception ex) when (ex is System.IO.IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            // a convenience: the English names are shown then
        }

        return new();
    }
}
