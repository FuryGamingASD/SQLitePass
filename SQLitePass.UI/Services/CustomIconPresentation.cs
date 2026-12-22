using SQLitePass.Core.Models;

namespace SQLitePass.UI.Services;

/// <summary>UI-only choice that never mutates the encrypted icon catalog.</summary>
public sealed class CustomIconChoice
{
    public CustomIconChoice(string name, Guid? uuid)
    {
        Name = name;
        Uuid = uuid;
    }

    public string Name { get; }
    public Guid? Uuid { get; }
    public bool IsNone => !Uuid.HasValue;

    public override string ToString() => Name;

    public static CustomIconChoice[] CreateChoices(IReadOnlyList<PwCustomIcon> icons, string noneLabel) =>
        [new CustomIconChoice(noneLabel, null), .. icons.OrderBy(icon => icon.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(icon => new CustomIconChoice(icon.Name, icon.Uuid))];
}
