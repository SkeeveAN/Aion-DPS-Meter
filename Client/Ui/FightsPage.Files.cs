using System.IO;
using System.Windows;
using System.Windows.Input;
using AionDPS.Combat;
using AionDPS.History;
using Microsoft.Win32;
using static AionDPS.Ui.FightLook;

namespace AionDPS.Ui;

/// <summary>Stays as files: keeping one with a click, saving under a name, saving all, loading, and where the automatic saving puts them.</summary>
internal sealed partial class FightsPage
{
    private static string Filter => $"{Loc("Sessions.FileType")} (*{SessionFile.Extension})|*{SessionFile.Extension}";

    private static string FileNameOf(SessionInfo stay) =>
        string.Concat($"{SessionLabels.NameOf(stay)} {stay.Start:yyyy-MM-dd HH-mm}".Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

    private static string AutoFolder(MeterSettings settings) => settings.SessionAutoSaveFolder is { Length: > 0 } chosen ? chosen : SessionFile.DefaultAutoFolder;

    private Window? Owner => Window.GetWindow(this);

    private void Warn(string text) => ThemedMessageBox.Show(Owner, text, Loc("Fights.Title"), MessageBoxButton.OK, MessageBoxImage.Warning);

    private void Write(SessionInfo stay, string path, bool extras)
    {
        SessionFile.SaveStay(path, stay, extras ? stay.Extras ?? _services.Extras(stay) : null);
        stay.IsSaved = true;
    }

    /// <summary>The star: the stay goes into the usual folder without a question. A file of the same name is another stay or an older copy and stays.</summary>
    private void Keep(SessionInfo stay)
    {
        if (stay.IsSaved || stay.IsOpen)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(SessionFile.DefaultDirectory);
            string name = FileNameOf(stay), path = Path.Combine(SessionFile.DefaultDirectory, name + SessionFile.Extension);
            for (int copy = 2; File.Exists(path); copy++)
            {
                path = Path.Combine(SessionFile.DefaultDirectory, $"{name} ({copy}){SessionFile.Extension}");
            }

            Write(stay, path, MeterSettings.Load().SessionSaveExtras);
            RenderAll();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Warn(ex.Message);
        }
    }

    private void SaveAs(SessionInfo stay)
    {
        Directory.CreateDirectory(SessionFile.DefaultDirectory);
        var dialog = new SaveFileDialog { InitialDirectory = SessionFile.DefaultDirectory, FileName = FileNameOf(stay) + SessionFile.Extension, Filter = Filter, DefaultExt = SessionFile.Extension };
        if (DialogOwner.Show(dialog, Owner) != true)
        {
            return;
        }

        try
        {
            Write(stay, dialog.FileName, MeterSettings.Load().SessionSaveExtras);
            RenderAll();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Warn(ex.Message);
        }
    }

    /// <summary>Saves every finished stay that is not a file already into a folder, one file each. A file that is there is asked about: overwrite it, leave it, or stop.</summary>
    private void SaveAll()
    {
        List<SessionInfo> stays = _recorder.Sessions.Where(s => !s.FromFile && !s.IsOpen && s.Data.Events.Count > 0).ToList();
        if (stays.Count == 0)
        {
            ThemedMessageBox.Show(Owner, Loc("Sessions.SaveAll.None"), Loc("Fights.Title"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        Directory.CreateDirectory(SessionFile.DefaultDirectory);
        var dialog = new OpenFolderDialog { InitialDirectory = SessionFile.DefaultDirectory, Title = Loc("Sessions.SaveAll.Folder") };
        if (DialogOwner.Show(dialog, Owner) != true)
        {
            return;
        }

        bool extras = MeterSettings.Load().SessionSaveExtras;
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int saved = 0, skipped = 0, failed = 0;
        Cursor? before = Mouse.OverrideCursor;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            foreach (SessionInfo stay in stays)
            {
                string first = FileNameOf(stay), name = first;
                for (int copy = 2; !used.Add(name); copy++)
                {
                    name = $"{first} ({copy})"; // two stays of the same name in the same minute: never ask about a file this run has just written
                }

                string path = Path.Combine(dialog.FolderName, name + SessionFile.Extension);
                if (File.Exists(path))
                {
                    Mouse.OverrideCursor = before;
                    MessageBoxResult answer = ThemedMessageBox.AskOverwrite(Owner, Loc("Fights.Title"), Say("Sessions.SaveAll.Exists", Path.GetFileName(path)));
                    Mouse.OverrideCursor = Cursors.Wait;
                    if (answer == MessageBoxResult.Cancel)
                    {
                        break;
                    }

                    if (answer == MessageBoxResult.No)
                    {
                        skipped++;
                        continue;
                    }
                }

                try
                {
                    Write(stay, path, extras);
                    saved++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    failed++;
                }
            }
        }
        finally
        {
            Mouse.OverrideCursor = before;
        }

        RenderAll();
        ThemedMessageBox.Show(Owner, Say("Sessions.SaveAll.Done", saved, skipped, failed, dialog.FolderName), Loc("Fights.Title"), MessageBoxButton.OK, failed > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }

    private void LoadFile()
    {
        Directory.CreateDirectory(SessionFile.DefaultDirectory);
        var dialog = new OpenFileDialog { InitialDirectory = SessionFile.DefaultDirectory, Filter = Filter };
        if (DialogOwner.Show(dialog, Owner) != true)
        {
            return;
        }

        try
        {
            SessionInfo loaded = _recorder.Import(SessionFile.Load(dialog.FileName));
            _last.Kind = 0;
            Open(loaded, RowOf(loaded).Fights is { Count: 1 } only ? only[0].Start : null, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        {
            Warn(ex.Message);
        }
    }

    private void Remove(SessionInfo stay)
    {
        if (ThemedMessageBox.Show(Owner, Say("Sessions.DeleteAsk", $"{SessionLabels.NameOf(stay)}, {Time(stay.Start)}"), Loc("Fights.Title"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            _recorder.Remove(stay);
        }
    }

    /// <summary>The lines of the menu "more" of a stay.</summary>
    private List<(string? Icon, string Words, bool On, Action? Click)> StayLines(SessionInfo stay) => new()
    {
        ("down", Loc("Sessions.Save"), false, stay.Data.Events.Count > 0 ? () => SaveAs(stay) : null),
        ("compare", Loc("Compare.Title"), false, () => _services.Compare(stay)),
        (null, "", false, null),
        ("bin", Loc("Fights.Remove"), false, stay.IsOpen ? null : () => Remove(stay)),
    };

    private List<(string? Icon, string Words, bool On, Action? Click)> FolderLines()
    {
        bool extras = MeterSettings.Load().SessionSaveExtras;
        return new()
        {
            ("folder", Loc("Sessions.AutoSave.Folder.Title"), false, PickAutoFolder),
            (null, "", false, null),
            (extras ? "check" : null, $"{Loc("Sessions.SaveExtras")}\t{Loc("Sessions.SaveExtras.Tip")}", extras, () =>
            {
                MeterSettings settings = MeterSettings.Load();
                settings.SessionSaveExtras = !extras;
                settings.Save();
            }),
        };
    }

    private void PickAutoFolder()
    {
        MeterSettings settings = MeterSettings.Load();
        string current = AutoFolder(settings);
        var dialog = new OpenFolderDialog { Title = Loc("Sessions.AutoSave.Folder.Title"), InitialDirectory = Directory.Exists(current) ? current : SessionFile.DefaultDirectory };
        if (DialogOwner.Show(dialog, Owner) == true)
        {
            settings.SessionAutoSaveFolder = dialog.FolderName;
            settings.Save();
            _headFor = default;
            RenderAll();
        }
    }

    private static void SetAutoSave(bool on)
    {
        MeterSettings settings = MeterSettings.Load();
        settings.SessionAutoSave = on;
        settings.Save();
    }
}
