using SQLitePass.Core.Models;

namespace SQLitePass.UI.Services;

public enum EntryDragField
{
    Title,
    UserName,
    Password,
    Url,
    Notes
}

public static class EntryFieldDrag
{
    public static bool TryGetValue(PwEntry entry, EntryDragField field, bool allowPassword, out string value)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return TryGetValue(entry.Title, entry.UserName, entry.Password, entry.Url, entry.Notes,
            field, allowPassword, out value);
    }

    public static bool TryGetValue(string title, string userName, string password, string url, string notes,
        EntryDragField field, bool allowPassword, out string value)
    {
        value = field switch
        {
            EntryDragField.Title => title,
            EntryDragField.UserName => userName,
            EntryDragField.Password when allowPassword => password,
            EntryDragField.Url => url,
            EntryDragField.Notes => notes,
            _ => string.Empty
        };
        return value.Length > 0;
    }
}
