using System.Text.Json;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private sealed record ClosedTabs((Document Document, int Index)[] Tabs, Guid ActiveId);
    private readonly List<ClosedTabs> closedTabs = new();

    private void CloseTab(Document document, bool remember = true)
    {
        int index = documents.IndexOf(document);
        if (index < 0) return;
        if (document == Active) scene.FinishText(true);
        if (remember) RememberClosed(new([(document, index)], document.Id));
        documents.RemoveAt(index);
        if (documents.Count == 0)
        {
            scene.SetDocument(new());
            RebuildTabs();
            Changed();
        }
        else if (document == Active) Switch(documents[Math.Min(index, documents.Count - 1)]);
        else { RebuildTabs(); Changed(); }
    }

    private void ClearTabs()
    {
        if (documents.Count == 0) return;
        scene.FinishText(true);
        RememberClosed(new(documents.Select((document, index) => (document, index)).ToArray(), Active.Id));
        documents.Clear();
        scene.SetDocument(new());
        RebuildTabs();
        Changed();
    }

    private void RememberClosed(ClosedTabs closed)
    {
        mainEditor.closedTabs.Add(closed);
        if (mainEditor.closedTabs.Count > 20) mainEditor.closedTabs.RemoveAt(0);
    }

    private void RestoreClosedTabs()
    {
        var stack = mainEditor.closedTabs;
        if (stack.Count == 0) return;
        var closed = stack[^1];
        stack.RemoveAt(stack.Count - 1);
        foreach (var (document, index) in closed.Tabs) documents.Insert(Math.Min(index, documents.Count), document);
        Switch(closed.Tabs.First(item => item.Document.Id == closed.ActiveId).Document);
        Fit();
    }

    private sealed record SessionTab(Guid Id, string Title, string? SavedPath);
    private sealed record SessionState(Guid? ActiveId, SessionTab[] Tabs);

    private void SaveSession()
    {
        if (!IsMainEditor) { mainEditor.SaveSession(); return; }
        if (restoring) return;
        try
        {
            string folder = Path.Combine(PlatformServices.Profile, "session");
            Directory.CreateDirectory(folder);
            var openDocuments = Editors.SelectMany(editor => editor.documents).ToArray();
            foreach (var document in openDocuments)
                ShotFile.Save(Path.Combine(folder, document.Id + ".shot"), document, RenderEngine.Background(document));
            var state = new SessionState((lastActiveEditor ?? this).Active.Id,
                openDocuments.Select(document => new SessionTab(document.Id, document.Title, document.SavedPath)).ToArray());
            string manifest = Path.Combine(folder, "tabs.json");
            string temporary = manifest + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(state));
            File.Move(temporary, manifest, true);

            var keep = openDocuments.Select(document => document.Id + ".shot").ToHashSet();
            foreach (string path in Directory.EnumerateFiles(folder, "*.shot"))
                if (!keep.Contains(Path.GetFileName(path))) File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            SetStatus(Words.T("Session could not be saved") + " · " + error.Message);
        }
    }

    private void RestoreSession()
    {
        restoring = true;
        try
        {
            string folder = Path.Combine(PlatformServices.Profile, "session");
            string manifest = Path.Combine(folder, "tabs.json");
            if (!File.Exists(manifest)) return;
            using var json = JsonDocument.Parse(File.ReadAllText(manifest));
            var state = json.RootElement.ValueKind == JsonValueKind.Array
                ? new SessionState(null, json.RootElement.Deserialize<SessionTab[]>() ?? [])
                : json.RootElement.Deserialize<SessionState>();
            if (state?.Tabs == null) return;
            foreach (var tab in state.Tabs)
            {
                try
                {
                    var document = RenderEngine.LoadProject(Path.Combine(folder, tab.Id + ".shot"));
                    document.Id = tab.Id;
                    document.Title = tab.Title;
                    document.SavedPath = tab.SavedPath;
                    documents.Add(document);
                }
                catch (Exception error) when (error is IOException or JsonException or InvalidDataException)
                {
                    SetStatus(error.Message);
                }
            }
            var active = documents.Find(document => document.Id == state.ActiveId) ?? documents.LastOrDefault();
            if (active != null) Switch(active);
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            SetStatus(error.Message);
        }
        finally { restoring = false; }
    }
}
