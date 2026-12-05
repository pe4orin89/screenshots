using Avalonia.Media;
namespace Screenshots.Mac;
internal sealed class EditorPalette
{
    private readonly Dictionary<string, IBrush> brushes = new();
    internal bool Light { get; private set; }
    internal EditorPalette(string theme)
    {
        Light = theme == "Light";
        string[] keys = ["BackgroundBrush", "SurfaceBrush", "ToolSurfaceBrush", "PropertiesSurfaceBrush", "RaisedBrush", "BorderBrush", "TextBrush", "MutedBrush", "AccentBrush", "AccentTextBrush", "ToolbarBrush", "WorkspaceBrush", "InputBrush", "HoverBrush", "SelectedBrush", "SelectedBorderBrush", "TabBarBrush", "CardBrush", "CardAltBrush", "InfoBrush", "ThumbBrush", "WarningBrush", "CaptureButtonBrush", "CaptureButtonTextBrush", "OpenButtonBrush", "OpenButtonTextBrush", "PasteButtonBrush", "PasteButtonTextBrush", "StitchButtonBrush", "StitchButtonTextBrush", "CopyButtonBrush", "CopyButtonTextBrush", "SaveButtonBrush", "SaveButtonTextBrush", "DangerBrush"];
        string[] values = theme switch
        {
            "Graphite" => ["#1B1B1E", "#252528", "#222225", "#29292D", "#35353B", "#494950", "#F0F0F3", "#B5B5BF", "#BED3F1", "#1F2C3E", "#232327", "#151518", "#202024", "#41414A", "#394451", "#71859E", "#1E1E22", "#313137", "#2B2B31", "#363E4A", "#6B6B77", "#E8CB96", "#C1D5EC", "#1D2C3C", "#333D4D", "#D5E3F8", "#3A3C48", "#E0E2F0", "#443D4B", "#E5D9EF", "#35433F", "#D5E9DD", "#3C4659", "#E1E9F9", "#EDACB5"],
            "Light" => ["#ECEDEF", "#F5F5F6", "#E5E7E9", "#F0F1F3", "#E4E7EB", "#BBC1C8", "#272B31", "#59616B", "#24686C", "#FFFFFF", "#EEEEF0", "#CACDD1", "#FFFFFF", "#D5DCE2", "#D2E4E5", "#4D8085", "#E1E4E8", "#FAFAFB", "#EAEDF0", "#E1EDF1", "#858F9A", "#805200", "#D3E9E5", "#174D46", "#DDE6EF", "#2C475F", "#E1E3EF", "#414366", "#ECE2EF", "#624A6C", "#DAE8E0", "#26513C", "#D6E2F2", "#24486A", "#A92D42"],
            _ => ["#0C1420", "#172437", "#132033", "#1B2534", "#243449", "#35475F", "#EFF4FB", "#A7B7CC", "#53D8CB", "#072D2C", "#121F30", "#0A101A", "#111D2C", "#2C425B", "#254B54", "#539B9D", "#101C2B", "#223147", "#1C2D42", "#203D4D", "#526D88", "#FFD289", "#69DDD0", "#082D2A", "#243D60", "#C5DDFF", "#304366", "#CADBFF", "#44395E", "#E3D5FA", "#25494B", "#C3F0E5", "#344D73", "#E0ECFF", "#F4A5AF"]
        };
        for (int i = 0; i < keys.Length; i++) brushes[keys[i]] = new SolidColorBrush(Color.Parse(values[i]));

        switch (theme)
        {
            case "Graphite":
                SetChrome(
                    background: "#202125", header: "#26272C", toolbar: "#26272C", workspace: "#1B1C20",
                    border: "#3B3E45", dialog: "#292B30", input: "#313339",
                    accent: "#AAD6C6", action: "#9BCEBD", actionText: "#142923",
                    selection: "#364742", selectedBorder: "#55756A");
                break;
            case "Light":
                SetChrome(
                    background: "#EDEFF2", header: "#F7F8FA", toolbar: "#F4F6F8", workspace: "#E1E5EA",
                    border: "#CCD4DD", dialog: "#F7F8FA", input: "#FFFFFF",
                    accent: "#235E72", action: "#2B697D", actionText: "#FFFFFF",
                    selection: "#DAEAF0", selectedBorder: "#85AEBB");
                break;
            default:
                SetChrome(
                    background: "#1A2333", header: "#202B40", toolbar: "#202B40", workspace: "#162031",
                    border: "#384960", dialog: "#243149", input: "#192438",
                    accent: "#A9C8FA", action: "#A1C3F6", actionText: "#15253F",
                    selection: "#354F73", selectedBorder: "#617FA8");
                break;
        }
    }
    private void SetChrome(string background, string header, string toolbar, string workspace, string border,
        string dialog, string input, string accent, string action, string actionText, string selection, string selectedBorder)
    {
        void Set(string key, string value) => ((SolidColorBrush)brushes[key + "Brush"]).Color = Color.Parse(value);
        Set("Background", background);
        Set("Surface", header);
        Set("Toolbar", toolbar);
        Set("Workspace", workspace);
        Set("Border", border);
        Set("PropertiesSurface", dialog);
        Set("Input", input);
        Set("Accent", accent);
        Set("Selected", selection);
        Set("SelectedBorder", selectedBorder);
        Set("CaptureButton", selection);
        Set("CaptureButtonText", accent);
        Set("OpenButton", input);
        Set("OpenButtonText", Light ? "#424D5C" : "#D7DEEE");
        Set("PasteButton", input);
        Set("PasteButtonText", Light ? "#424D5C" : "#D7DEEE");
        Set("CopyButton", input);
        Set("CopyButtonText", Light ? "#303F52" : "#F0F3FA");
        Set("SaveButton", action);
        Set("SaveButtonText", actionText);
        Set("Card", dialog);
        Set("CardAlt", header);
        Set("Raised", input);
        Set("Hover", selection);
    }

    internal IBrush this[string key] => brushes[key.EndsWith("Brush") ? key : key + "Brush"];
    internal void UpdateFrom(EditorPalette next)
    {
        Light = next.Light;
        foreach (var (key, brush) in brushes)
            ((SolidColorBrush)brush).Color = ((SolidColorBrush)next.brushes[key]).Color;
    }
}
