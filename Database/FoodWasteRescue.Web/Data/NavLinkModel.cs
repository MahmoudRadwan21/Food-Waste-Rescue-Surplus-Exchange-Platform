namespace FoodWasteRescue.Web.Data;

// One menu item in the sidebar.
public record NavLinkModel(string Href, string Label, string Icon, int? Badge = null, string? Except = null);

// SVG paths for the sidebar icons (all drawn on a 24x24 grid).
public static class Icons
{
    private static readonly Dictionary<string, string> Paths = new()
    {
        ["grid"]     = "<rect x='3' y='3' width='7' height='7' rx='1.5'/><rect x='14' y='3' width='7' height='7' rx='1.5'/><rect x='3' y='14' width='7' height='7' rx='1.5'/><rect x='14' y='14' width='7' height='7' rx='1.5'/>",
        ["box"]      = "<path d='M21 8l-9-5-9 5v8l9 5 9-5V8z'/><path d='M3.3 7.5L12 12l8.7-4.5M12 22V12'/>",
        ["plus"]     = "<circle cx='12' cy='12' r='9'/><path d='M12 8v8M8 12h8'/>",
        ["inbox"]    = "<path d='M22 12h-6l-2 3h-4l-2-3H2'/><path d='M5.5 5.1L2 12v6a2 2 0 002 2h16a2 2 0 002-2v-6l-3.5-6.9A2 2 0 0016.8 4H7.2a2 2 0 00-1.7 1.1z'/>",
        ["chart"]    = "<path d='M3 3v18h18'/><path d='M7 15l4-4 3 3 5-6'/>",
        ["search"]   = "<circle cx='11' cy='11' r='7'/><path d='M21 21l-4.3-4.3'/>",
        ["calendar"] = "<rect x='3' y='4' width='18' height='18' rx='2'/><path d='M16 2v4M8 2v4M3 10h18'/>",
        ["heart"]    = "<path d='M20.8 4.6a5.5 5.5 0 00-7.8 0L12 5.7l-1-1.1a5.5 5.5 0 00-7.8 7.8l1 1.1L12 21l7.8-7.5 1-1.1a5.5 5.5 0 000-7.8z'/>",
        ["store"]    = "<path d='M3 9l1-5h16l1 5M3 9v11h18V9M3 9a3 3 0 006 0 3 3 0 006 0 3 3 0 006 0M9 20v-6h6v6'/>",
        ["users"]    = "<circle cx='9' cy='8' r='4'/><path d='M2 21c0-4 3-6 7-6s7 2 7 6'/><path d='M16 4a4 4 0 010 8M22 21c0-3-2-5-4-5.5'/>",
        ["shield"]   = "<path d='M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z'/><path d='M9 12l2 2 4-4'/>",
        ["list"]     = "<path d='M8 6h13M8 12h13M8 18h13M3 6h.01M3 12h.01M3 18h.01'/>",
        ["user"]     = "<circle cx='12' cy='8' r='4'/><path d='M4 21c0-4 4-6 8-6s8 2 8 6'/>",
        ["info"]     = "<circle cx='12' cy='12' r='9'/><path d='M12 11v5M12 8h.01'/>",
        ["login"]    = "<path d='M15 3h4a2 2 0 012 2v14a2 2 0 01-2 2h-4M10 17l5-5-5-5M15 12H3'/>",
        ["flag"]     = "<path d='M4 22V4M4 4h13l-2 4 2 4H4'/>",
        ["bell"]     = "<path d='M18 8A6 6 0 006 8c0 7-3 9-3 9h18s-3-2-3-9'/><path d='M13.7 21a2 2 0 01-3.4 0'/>"
    };

    public static string Get(string name) => Paths.TryGetValue(name, out var p) ? p : Paths["grid"];
}
