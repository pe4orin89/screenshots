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
    Check("New arrows always start straight", () => { var p = new Preferences(); p.SetDefault(new Mark { Tool = Tool.Arrow, ArrowCurve = .75, ArrowRoundness = 1, Thickness = 12 }); var m = p.For(Tool.Arrow); Require(m.ArrowCurve == 0 && m.ArrowRoundness == 1 && m.Thickness == 12); });
    Check("Undo restores canvas, image, object and selection", () => { var m = new Mark { Text = "before" }; var d = new Document { Objects = new() { m }, SelectedId = m.Id, ImagePng = new byte[] { 1 } }; d.Remember(); m.Text = "after"; d.Width = 50; d.ImagePng[0] = 2; d.SelectedId = null; d.Undo(); Require(d.Width == 1280 && d.Selected?.Text == "before" && d.ImagePng![0] == 1); d.Redo(); Require(d.Width == 50 && d.Objects[0].Text == "after"); });
    Check("A new edit discards redo", () => { var d = new Document(); d.Remember(); d.Width = 100; d.Undo(); d.Remember(); d.Width = 200; d.Redo(); Require(d.Width == 200); });
    Check("Deleting a block removes attached connectors only", () => { var a = new Mark { Tool = Tool.ProcessBlock }; var b = new Mark { Tool = Tool.ProcessBlock }; var edge = new Mark { Tool = Tool.ProcessConnector, SourceBlockId = a.Id, TargetBlockId = b.Id }; var d = new Document { Objects = new() { a, b, edge }, SelectedId = a.Id }; d.Delete(); Require(d.Objects.Count == 1 && d.Objects[0].Id == b.Id); d.Undo(); Require(d.Objects.Count == 3); });
    Check("Duplicate offsets editable geometry and clones pixels", () => { var m = new Mark { Tool = Tool.Image, X = 10, Y = 20, ImagePng = new byte[] { 7 } }; var d = new Document { Objects = new() { m }, SelectedId = m.Id }; d.Duplicate(); Require(d.Selected!.X == 30 && d.Selected.Y == 40 && d.Selected.Id != m.Id); d.Selected.ImagePng![0] = 9; Require(m.ImagePng![0] == 7); });
    Check("Invalid and excessive canvas sizes rejected", () => { Reject(() => Document.ValidateSize(0, 1)); Reject(() => Document.ValidateSize(16001, 10)); Reject(() => Document.ValidateSize(16000, 16000)); Document.ValidateSize(3840, 2160); });
    foreach (var code in new[] { "ru-RU", "en_GB", "es-ES", "fr-FR", "de-DE" }) Check("Language detection " + code, () => Require(Language.Resolve(code) == code[..2]));
    Check("Unsupported language falls back to English", () => Require(Language.Resolve("ja-JP") == "en" && Language.Resolve(null) == "en"));
    Check("Saved interface language has priority", () => Require(Language.Resolve("ru-RU", "de") == "de"));
    Check("Settings survive a restart", () => { string path = Path.Combine(folder, "settings.json"); var p = new Preferences { InterfaceLanguage = "fr" }; p.For(Tool.Arrow); p.Tools[Tool.Arrow].Thickness = 11; p.Save(path); var next = Preferences.Load(path); Require(next.InterfaceLanguage == "fr" && next.For(Tool.Arrow).Thickness == 11); });
    Check("Invalid settings recover to defaults", () => { string path = Path.Combine(folder, "bad.json"); File.WriteAllText(path, "{"); Require(Preferences.Load(path).Theme == "Blue"); });
    Check("Shot project round-trip keeps assets, alpha and transforms", () => { string path = Path.Combine(folder, "roundtrip.shot"); var mark = new Mark { Tool = Tool.Image, ImagePng = new byte[] { 1, 2, 3 }, Transform = new() { OffsetX = 12 }, ArrowControl1 = new(4, 5) }; var d = new Document { CanvasColor = null, Objects = new() { mark } }; ShotFile.Save(path, d, new byte[] { 9 }); var restored = ShotFile.Load(path, _ => (30, 40)); Require(restored.CanvasColor == null && restored.Width == 30 && restored.Height == 40 && restored.Objects[0].ImagePng!.SequenceEqual(mark.ImagePng) && restored.Objects[0].Transform!.OffsetX == 12 && restored.Objects[0].ArrowControl1 == new Pt(4, 5)); });
    Check("Repeated project save replaces the old file", () => { string path = Path.Combine(folder, "repeat.shot"); var d = new Document(); ShotFile.Save(path, d, new byte[] { 1 }); d.CanvasColor = "#FF112233"; ShotFile.Save(path, d, new byte[] { 2 }); Require(ShotFile.Load(path, _ => (10, 10)).CanvasColor == "#FF112233"); });
    Check("Project refuses asset traversal", () => { string path = Path.Combine(folder, "bad.shot"); using (var zip = ZipFile.Open(path, ZipArchiveMode.Create)) { using (var s = zip.CreateEntry("image.png").Open()) s.WriteByte(1); using var data = zip.CreateEntry("document.json").Open(); data.Write(Encoding.UTF8.GetBytes("{\"Objects\":[{\"ImageAsset\":\"../outside.png\"}]}")); } Reject(() => ShotFile.Load(path, _ => (10, 10))); });
    Console.WriteLine($"{passed} core checks passed.");
    return 0;
}
finally { Directory.Delete(folder, true); }
