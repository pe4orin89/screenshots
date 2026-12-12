using Avalonia.Media;

namespace Screenshots.Mac;

internal sealed class EditorPalette
{
    private readonly Dictionary<string, SolidColorBrush> brushes = new();
    internal bool Light { get; private set; }

    internal EditorPalette(string theme, bool reduceTransparency = false)
    {
        Light = theme == "Light";
        void Set(string name, string blue, string graphite, string light)
        {
            var colour = Color.Parse(theme switch { "Graphite" => graphite, "Light" => light, _ => blue });
            brushes.Add(name, new SolidColorBrush(colour));
        }

        //                          Blue         Graphite     Light grey
        Set("Workspace",           "#0D1625",   "#18191B",   "#E4E9EF");
        Set("Background",          "#111D2F",   "#202124",   "#EDF1F5");
        Set("Surface",             "#18263C",   "#26272B",   "#F8FAFC");
        Set("Toolbar",             "#18263C",   "#26272B",   "#F8FAFC");
        Set("PropertiesSurface",   "#18263B",   "#25262A",   "#F4F6F9");
        Set("Card",                "#202F47",   "#303135",   "#FFFFFF");
        Set("Raised",              "#273952",   "#393B40",   "#FFFFFF");
        Set("Input",               "#101E32",   "#1C1D21",   "#FFFFFF");
        Set("Divider",             "#2A3A52",   "#3B3C41",   "#DCE2EA");
        Set("Border",              "#354966",   "#484A50",   "#CCD5E0");
        Set("Island",              "#F2283952", "#F237383D", "#F7FFFFFF");
        Set("IslandBorder",        "#405F85B3", "#33D4D6DF", "#26324966");
        if (reduceTransparency) brushes["Island"].Color = Color.FromUInt32(brushes["Island"].Color.ToUInt32() | 0xFF000000);
        Set("Text",                "#F0F5FF",   "#F4F5F7",   "#192635");
        Set("Muted",               "#ABBED7",   "#BDBFC7",   "#566475");
        Set("Icon",                "#CFDDF1",   "#DBDDE3",   "#405063");
        Set("Accent",              "#94C6FF",   "#8FE2C4",   "#006B70");
        Set("SaveButton",          "#89BDFF",   "#8DE0C1",   "#006A70");
        Set("ActionHover",         "#A4CEFF",   "#A4EACE",   "#005C61");
        Set("SaveButtonText",      "#082448",   "#0C3026",   "#FFFFFF");
        Set("CaptureButton",       "#273F60",   "#2D4841",   "#D9EFEE");
        Set("TabSelected",         "#304767",   "#3D4045",   "#E0E9EF");
        Set("Hover",               "#354C6B",   "#484A51",   "#DFE7EE");
        Set("Selected",            "#284F7E",   "#2D5549",   "#CFEBEA");
        Set("SelectedBorder",      "#679CDA",   "#69B399",   "#34878A");
        Set("Thumb",               "#587291",   "#777982",   "#8493A5");
        Set("Track",               "#415575",   "#55575F",   "#CAD4DF");
        Set("Danger",              "#FFA4AD",   "#FFA4AD",   "#AD2D42");
    }

    internal IBrush this[string key] => brushes[key];

    internal void UpdateFrom(EditorPalette next)
    {
        Light = next.Light;
        foreach (var (key, brush) in brushes)
            brush.Color = next.brushes[key].Color;
    }
}
