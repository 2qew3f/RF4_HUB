using System.Text.RegularExpressions;

namespace Rf4Hub;

public record ThemeDefinition(string Id, string Name, string Caption, string Mode, string Style,
    string Landscape, Dictionary<string,string> Colors, Dictionary<string,string> Chips, int Cover = 0);
public record LayoutItem(string Component, int Span);
public record LayoutDefinition(string Id, string Navigation, LayoutItem[] Home);

public sealed record Appearance(int Format, ThemeDefinition[] Themes, LayoutDefinition[] Layouts)
{
    private static readonly Lazy<Appearance> Catalog = new(Load);
    public static Appearance Current => Catalog.Value;
    public ThemeDefinition Theme(string id) => Themes.FirstOrDefault(t => t.Id == id) ?? Themes[0];

    private static Appearance Load()
    {
        var data = Disk.Read<Appearance>(Combine(AppContext.BaseDirectory, "catalog", "appearance.json"), 128 << 10);
        Require(data.Format == 1 && data.Themes.FirstOrDefault()?.Id == "morning" &&
            data.Layouts.FirstOrDefault()?.Id == "classic", "内置外观清单缺少默认设置。");
        var ids = new HashSet<string>();
        foreach (var theme in data.Themes)
        {
            Require(Regex.IsMatch(theme.Id, @"\A[a-z][a-z0-9-]{0,47}\z") && ids.Add(theme.Id) &&
                theme.Cover is >= 0 and <= 6 && theme.Mode is "light" or "dark" && theme.Style is "default" or "paper" or "pill" or "rounded" &&
                (theme.Landscape == "" || (theme.Mode == "light" && Regex.IsMatch(theme.Landscape, @"\A[a-z][a-z0-9-]{0,47}\z"))) &&
                theme.Colors.ContainsKey("base") && theme.Colors.ContainsKey("accent") &&
                theme.Colors.Values.Concat(theme.Chips.Values).All(c => Regex.IsMatch(c, @"\A#[0-9a-fA-F]{6}\z")),
                "内置主题格式不正确。");
        }
        ids.Clear();
        foreach (var layout in data.Layouts)
            Require(Regex.IsMatch(layout.Id, @"\A[a-z][a-z0-9-]{0,47}\z") && ids.Add(layout.Id) &&
                layout.Navigation is "side" or "top", "内置布局格式不正确。");
        return data;
    }
}
