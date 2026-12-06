using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Screenshots.Mac.Core;

int passed = 0;
void Check(string name, Action test) { test(); Console.WriteLine("PASS " + name); passed++; }
void Require(bool condition) { if (!condition) throw new Exception("Assertion failed"); }
void Reject(Action action) { try { action(); } catch (InvalidDataException) { return; } throw new Exception("Expected invalid data"); }
string folder = Path.Combine(Path.GetTempPath(), "screenshots-core-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(folder);
try
{
    Check("Windows tool enum values remain stable", () => Require((int)Tool.Text == 7 && (int)Tool.ProcessConnector == 19 && (int)Tool.CanvasResize == 20));
    Check("Windows point JSON reads correctly", () => { var m = JsonSerializer.Deserialize<Mark>("{\"Tool\":5,\"Points\":[{\"X\":12,\"Y\":34}]}")!; Require(m.Points[0] == new Pt(12, 34)); });
    Check("Legacy step colors are distinguished", () => { var m = JsonSerializer.Deserialize<Mark>("{\"Tool\":10,\"Color\":\"#FF00FF00\"}")!; Require(!m.StepColorsSeparated); });
    Check("New step uses separate digit and circle colors", () => { var m = new Preferences().For(Tool.Step); Require(m.StepColorsSeparated && m.Color != m.Fill); });
    Check("Per-tool defaults do not leak", () => { var p = new Preferences(); p.For(Tool.Arrow); p.Tools[Tool.Arrow].Color = "#FF112233"; Require(p.For(Tool.Line).Color != p.For(Tool.Arrow).Color); });
    Check("New object has independent identity and values", () => { var p = new Preferences(); var a = p.For(Tool.Text); a.Color = "#FF123456"; var b = p.For(Tool.Text); Require(a.Id != b.Id && a.Color != b.Color); });
    Check("Tool defaults retain style without copying old geometry", () => { var p = new Preferences(); p.SetDefault(new Mark { Tool = Tool.Pen, Thickness = 9, Points = new() { new(10, 20) }, Transform = new() { OffsetX = 30 }, ImagePng = new byte[] { 1 } }); var m = p.For(Tool.Pen); Require(m.Thickness == 9 && m.Points.Count == 0 && m.Transform == null && m.ImagePng == null); });
    Check("Editing an arrow does not set a default bend for new arrows", () => { var p = new Preferences(); p.SetDefault(new Mark { Tool = Tool.Arrow, ArrowCurve = .75, ArrowRoundness = 1, Thickness = 12 }); var m = p.For(Tool.Arrow); Require(m.ArrowCurve == 0 && m.ArrowRoundness == 1 && m.Thickness == 12); });
    Check("Undo restores canvas, image, object and selection", () => { var m = new Mark { Text = "before" }; var d = new Document { Objects = new() { m }, SelectedId = m.Id, ImagePng = new byte[] { 1 } }; d.Remember(); m.Text = "after"; d.Width = 50; d.ImagePng[0] = 2; d.SelectedId = null; d.Undo(); Require(d.Width == 1280 && d.Selected?.Text == "before" && d.ImagePng![0] == 1); d.Redo(); Require(d.Width == 50 && d.Objects[0].Text == "after"); });
    Check("A new edit discards redo", () => { var d = new Document(); d.Remember(); d.Width = 100; d.Undo(); d.Remember(); d.Width = 200; d.Redo(); Require(d.Width == 200); });
    Check("Arrows from numbered steps follow both circles and free endpoints", () =>
    {
        var first = new Mark { Tool = Tool.Step, X = 50, Y = 50, FontSize = 20 };
        var second = new Mark { Tool = Tool.Step, X = 150, Y = 50, FontSize = 20 };
        var arrow = new Mark { Tool = Tool.Arrow, SourceBlockId = first.Id, TargetBlockId = second.Id, EndX = 150, EndY = 50 };
        var document = new Document { Objects = new() { first, second, arrow } };
        var resolved = document.ResolveArrow(arrow);
        Require(resolved.X == 64 && resolved.EndX == 136);

        second.Move(0, 100);
        resolved = document.ResolveArrow(arrow);
        Require(resolved.Y > first.Y && resolved.EndY < second.Y);

        arrow.TargetBlockId = null;
        first.Move(0, 50);
        resolved = document.ResolveArrow(arrow);
        Require(resolved.Y < first.Y && resolved.EndX == 150 && resolved.EndY == 50);

        document.SelectedId = first.Id;
        document.Delete();
        Require(document.Objects.Count == 1);
        document.Undo();
        Require(document.Objects.Count == 3 && document.ResolveArrow(document.Objects[2]).Y == resolved.Y);
    });
    Check("Shift preserves proportions from corner and side handles", () =>
    {
        var box = new Box(20, 30, 200, 100);
        Require(ResizeGeometry.Drag(box, 4, new Pt(320, 135), true) == new Box(20, 30, 300, 150));
        Require(ResizeGeometry.Drag(box, 0, new Pt(120, 35), true) == new Box(120, 80, 100, 50));
        Require(ResizeGeometry.Drag(box, 3, new Pt(320, 80), true) == new Box(20, 5, 300, 150));
        Require(ResizeGeometry.Drag(box, 4, new Pt(320, 135), false) == new Box(20, 30, 300, 105));
    });
    Check("Block connections use square turns and keep the selected ports", () =>
    {
        var source = new Mark { Tool = Tool.ProcessBlock, X = 50, Y = 50, EndX = 130, EndY = 100 };
        var target = new Mark { Tool = Tool.ProcessBlock, X = 240, Y = 150, EndX = 330, EndY = 210 };
        for (int from = 0; from < 4; from++)
            for (int to = 0; to < 4; to++)
            {
                var route = BlockConnection.Route(source, from, target, to);
                Require(route[0] == source.BlockPort(from) && route[^1] == target.BlockPort(to));
                Require(route.Zip(route.Skip(1)).All(segment =>
                    segment.First.X == segment.Second.X || segment.First.Y == segment.Second.Y));
            }

        var around = BlockConnection.Route(source, 0, target, 2);
        Require(around.Min(point => point.X) < source.X && around.Max(point => point.X) > target.EndX);
        Require(around.Skip(1).SkipLast(1).All(point =>
            !source.Bounds().Contains(point) && !target.Bounds().Contains(point)));

        target.Move(30, 30);
        var moved = BlockConnection.Route(source, 2, target, 0);
        Require(moved[^1] == target.BlockPort(0) && moved.Zip(moved.Skip(1)).Any(segment =>
            segment.First.X == segment.Second.X && segment.First.Y != segment.Second.Y));
    });
    Check("Deleting a block removes attached connectors only", () => { var a = new Mark { Tool = Tool.ProcessBlock }; var b = new Mark { Tool = Tool.ProcessBlock }; var edge = new Mark { Tool = Tool.ProcessConnector, SourceBlockId = a.Id, TargetBlockId = b.Id }; var d = new Document { Objects = new() { a, b, edge }, SelectedId = a.Id }; d.Delete(); Require(d.Objects.Count == 1 && d.Objects[0].Id == b.Id); d.Undo(); Require(d.Objects.Count == 3); });
    Check("Duplicate offsets editable geometry and clones pixels", () => { var m = new Mark { Tool = Tool.Image, X = 10, Y = 20, ImagePng = new byte[] { 7 } }; var d = new Document { Objects = new() { m }, SelectedId = m.Id }; d.Duplicate(); Require(d.Selected!.X == 30 && d.Selected.Y == 40 && d.Selected.Id != m.Id); d.Selected.ImagePng![0] = 9; Require(m.ImagePng![0] == 7); });
    Check("Invalid and excessive canvas sizes rejected", () => { Reject(() => Document.ValidateSize(0, 1)); Reject(() => Document.ValidateSize(16001, 10)); Reject(() => Document.ValidateSize(16000, 16000)); Document.ValidateSize(3840, 2160); });
    foreach (var code in new[] { "ru-RU", "en_GB", "es-ES", "fr-FR", "de-DE" }) Check("Language detection " + code, () => Require(Language.Resolve(code) == code[..2]));
    Check("Unsupported language falls back to English", () => Require(Language.Resolve("ja-JP") == "en" && Language.Resolve(null) == "en"));
    Check("Saved interface language has priority", () => Require(Language.Resolve("ru-RU", "de") == "de"));
    Check("Settings survive a restart", () => { string path = Path.Combine(folder, "settings.json"); var p = new Preferences { InterfaceLanguage = "fr" }; p.For(Tool.Arrow); p.Tools[Tool.Arrow].Thickness = 11; p.Save(path); var next = Preferences.Load(path); Require(next.InterfaceLanguage == "fr" && next.For(Tool.Arrow).Thickness == 11); });
    Check("Last region and history settings survive a restart", () =>
    {
        string path = Path.Combine(folder, "capture-settings.json");
        var preferences = new Preferences { LastRegion = new(-80, 12, 240, 140), KeepHistory = false, HistoryLimit = 25 };
        preferences.Save(path);
        var loaded = Preferences.Load(path);
        Require(loaded.LastRegion == preferences.LastRegion && !loaded.KeepHistory && loaded.HistoryLimit == 25);
    });
    Check("Capture history keeps the newest entries independently of open tabs", () =>
    {
        string path = Path.Combine(folder, "history");
        var history = new CaptureHistory(path);
        Require(history.List().Length == 0);
        history.Add([1], 2); history.Add([2], 2); history.Add([3], 2);
        File.WriteAllBytes(Path.Combine(path, "unrelated.png"), [4]);
        var reloaded = new CaptureHistory(path);
        var items = reloaded.List();
        Require(items.Length == 2);
        using (var latest = reloaded.Open(items[0])) Require(latest.ReadByte() == 3);
        reloaded.Remove(items[1]);
        Require(reloaded.List().Length == 1 && File.Exists(Path.Combine(path, "unrelated.png")));
        reloaded.Clear();
        Require(reloaded.List().Length == 0 && File.Exists(Path.Combine(path, "unrelated.png")));
    });
    Check("OCR word bounds are mapped back to the original selection", () =>
    {
        var decoded = RecognizedText.FromTsv("5\t1\t1\t1\t1\t1\t30\t20\t60\t20\t90\tTwo\n" +
            "5\t1\t1\t1\t1\t2\t100\t20\t50\t25\t95\twords\n5\t1\t1\t1\t2\t1\t30\t50\t70\t20\t95\tNext", 2, 2);
        Require(decoded.Text == "Two words\nNext" && decoded.Bounds == new Box(15, 10, 60, 25));
    });
    Check("Transforming separate marks does not share mutable geometry", () =>
    {
        var rotation = Affine.Rotate(new(10, 20), 90);
        var first = new Mark { X = 10, Y = 20, EndX = 20, EndY = 40, Transform = rotation.After(null) };
        var second = new Mark { X = 10, Y = 20, EndX = 20, EndY = 40, Transform = rotation.After(null) };
        var point = first.ToCanvas(new(20, 20));
        Require((point - new Pt(10, 30)).Length < .001 && (first.FromCanvas(point) - new Pt(20, 20)).Length < .001);
        first.Move(10, 0);
        Require((second.ToCanvas(new(20, 20)) - point).Length < .001);
    });
    Check("Invalid settings recover to defaults", () => { string path = Path.Combine(folder, "bad.json"); File.WriteAllText(path, "{"); Require(Preferences.Load(path).Theme == "Blue"); });
    Check("Shot project round-trip keeps assets, alpha and transforms", () => { string path = Path.Combine(folder, "roundtrip.shot"); var mark = new Mark { Tool = Tool.Image, ImagePng = new byte[] { 1, 2, 3 }, Transform = new() { OffsetX = 12 }, ArrowControl1 = new(4, 5) }; var d = new Document { CanvasColor = null, Objects = new() { mark } }; ShotFile.Save(path, d, new byte[] { 9 }); var restored = ShotFile.Load(path, _ => (30, 40)); Require(restored.CanvasColor == null && restored.Width == 30 && restored.Height == 40 && restored.Objects[0].ImagePng!.SequenceEqual(mark.ImagePng) && restored.Objects[0].Transform!.OffsetX == 12 && restored.Objects[0].ArrowControl1 == new Pt(4, 5)); });
    Check("Repeated project save replaces the old file", () => { string path = Path.Combine(folder, "repeat.shot"); var d = new Document(); ShotFile.Save(path, d, new byte[] { 1 }); d.CanvasColor = "#FF112233"; ShotFile.Save(path, d, new byte[] { 2 }); Require(ShotFile.Load(path, _ => (10, 10)).CanvasColor == "#FF112233"); });
    Check("Project refuses asset traversal", () => { string path = Path.Combine(folder, "bad.shot"); using (var zip = ZipFile.Open(path, ZipArchiveMode.Create)) { using (var s = zip.CreateEntry("image.png").Open()) s.WriteByte(1); using var data = zip.CreateEntry("document.json").Open(); data.Write(Encoding.UTF8.GetBytes("{\"Objects\":[{\"ImageAsset\":\"../outside.png\"}]}")); } Reject(() => ShotFile.Load(path, _ => (10, 10))); });
    Check("Style captures independent tool colours and stroke widths", () => { var p = new Preferences(); p.SetDefault(new Mark { Tool = Tool.Arrow, Color = "#FF112233", Thickness = 14 }); p.SetDefault(new Mark { Tool = Tool.Rectangle, Fill = "#FF445566", Thickness = 3 }); var style = p.CaptureStyle("Test"); Require(style.Tools[Tool.Arrow].Thickness == 14 && style.Tools[Tool.Rectangle].Thickness == 3 && style.Tools[Tool.Arrow].Color == "#FF112233" && style.Tools[Tool.Rectangle].Fill == "#FF445566"); });
    Check("Selected object updates only its tool in a captured style", () => { var p = new Preferences(); var style = p.CaptureStyle("One", new Mark { Tool = Tool.Text, FontSize = 52, Text = "Private text", X = 500, ImagePng = new byte[] {1} }); Require(style.Tools[Tool.Text].FontSize == 52 && style.Tools[Tool.Text].Text == "" && style.Tools[Tool.Text].X == 0 && style.Tools[Tool.Text].ImagePng == null && style.Tools[Tool.Arrow].Thickness == 6); });
    Check("Style names reject case and whitespace duplicates", () => { var p = new Preferences(); var a = p.SaveStyle(null, p.CaptureStyle("  My   Style ")); Require(a.Name == "My Style" && p.ValidateStyleName("my style") != null && p.ValidateStyleName("   ") != null && p.ValidateStyleName(a.Name, a.Id) == null); });
    Check("Style edits preserve identity and allow rename", () => { var p = new Preferences(); var a = p.SaveStyle(null, p.CaptureStyle("One")); var b = a.Clone(); b.Name = "Two"; b.Tools[Tool.Text].FontSize = 44; var saved = p.SaveStyle(a.Id, b); Require(saved.Id == a.Id && p.Styles.Count == 1 && p.Styles[0].Name == "Two" && p.Styles[0].Tools[Tool.Text].FontSize == 44); });
    Check("Deleting selected style clears selection", () => { var p = new Preferences(); var a = p.SaveStyle(null, p.CaptureStyle("One")); p.UseStyle(a); p.DeleteStyle(a.Id); Require(p.Styles.Count == 0 && p.SelectedStyleId == null); });
    Check("Editing a style draft never mutates saved data", () => { var p = new Preferences(); var a = p.SaveStyle(null, p.CaptureStyle("One")); var b = a.Clone(); b.Tools[Tool.Arrow].Thickness = 51; Require(a.Tools[Tool.Arrow].Thickness != 51); });
    Check("Applying appearance preserves object geometry and content", () => { var target = new Mark { Tool = Tool.Text, X = 20, Y = 35, EndX = 100, Angle = 16, Text = "Keep me" }; Guid id = target.Id; Appearance.Apply(new Mark { Tool = Tool.Text, Color = "#FF123456", FontSize = 50 }, target); Require(target.Id == id && target.X == 20 && target.Y == 35 && target.EndX == 100 && target.Angle == 16 && target.Text == "Keep me" && target.FontSize == 50); });
    Check("Style preference round trip preserves selection and tool effects", () => { var p = new Preferences(); p.SetDefault(new Mark { Tool = Tool.Blur, BlurRadius = 45 }); var a = p.SaveStyle(null, p.CaptureStyle("Profile")); p.UseStyle(a); string path = Path.Combine(folder, "styles.json"); p.Save(path); var loaded = Preferences.Load(path); Require(loaded.SelectedStyleId == a.Id && loaded.Styles.Single().Tools[Tool.Blur].BlurRadius == 45 && loaded.For(Tool.Blur).BlurRadius == 45); });
    Check("Styles persist a bend for ordinary arrows independently of object geometry", () =>
    {
        var preferences = new Preferences();
        var picked = new Mark { Tool = Tool.Arrow, ArrowCurve = -.65, X = 20, EndX = 200, ArrowControl1 = new(60, 80) };
        var style = preferences.SaveStyle(null, preferences.CaptureStyle("Curved", picked));
        preferences.UseStyle(style);
        preferences.SetDefault(new Mark { Tool = Tool.Arrow, ArrowCurve = .9, Thickness = 18 });
        string path = Path.Combine(folder, "curved-style.json");
        preferences.Save(path);
        var restored = Preferences.Load(path);
        var drawn = restored.For(Tool.Arrow);
        Require(drawn is { ArrowCurve: -.65, X: 0, EndX: 0, ArrowControl1: null, Thickness: 18 });
        var template = restored.Styles.Single().Tools[Tool.Arrow];
        Appearance.Apply(template, picked, applyArrowBend: true);
        Require(picked is { ArrowCurve: -.65, X: 20, EndX: 200, ArrowControl1: null });
        picked.SourceBlockId = Guid.NewGuid();
        picked.ArrowCurve = 0;
        Appearance.Apply(template, picked, applyArrowBend: true);
        Require(picked.ArrowCurve == 0 && picked.SourceBlockId != null);
    });
    Check("New inline text is a single undoable action", () => { var d = new Document(); var m = new Mark { Tool = Tool.Text, Text = "" }; d.Objects.Add(m); var edit = new TextEditSession(d,m,true); m.Text = "First\nSecond"; edit.Complete(true); d.Undo(); Require(d.Objects.Count == 0); d.Redo(); Require(d.Objects.Single().Text == "First\nSecond"); });
    Check("Cancelling inline text preserves the original and undo state", () => { var d = new Document(); var m = new Mark { Tool = Tool.Text, Text = "Original" }; d.Objects.Add(m); var edit = new TextEditSession(d,m,false); m.Text = "Changed"; edit.Complete(false); Require(m.Text == "Original" && !d.CanUndo); });
    Check("Empty new inline text leaves no object or undo entry", () => { var d = new Document(); var m = new Mark { Tool = Tool.Text, Text = "" }; d.Objects.Add(m); var edit = new TextEditSession(d,m,true); edit.Complete(true); Require(d.Objects.Count == 0 && !d.CanUndo); });
    Check("Repeated inline edit can be undone independently", () => { var d = new Document(); var m = new Mark { Tool = Tool.Text, Text = "First" }; d.Objects.Add(m); var edit = new TextEditSession(d,m,false); m.Text = "Second"; edit.Complete(true); var next = new TextEditSession(d,m,false); m.Text = "Second plus"; next.Complete(true); d.Undo(); Require(d.Objects.Single().Text == "Second"); d.Undo(); Require(d.Objects.Single().Text == "First"); });
    Console.WriteLine($"{passed} core checks passed.");
    return 0;
}
finally { Directory.Delete(folder, true); }
