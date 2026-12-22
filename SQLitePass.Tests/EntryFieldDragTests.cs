using SQLitePass.Core.Models;
using SQLitePass.UI.Services;

namespace SQLitePass.Tests;

public sealed class EntryFieldDragTests
{
    [Fact]
    public void ExposesNonSecretFieldsAndRejectsEmptyValues()
    {
        var entry = new PwEntry
        {
            Title = "Example",
            UserName = "alice",
            Url = "https://example.invalid",
            Notes = "synthetic notes"
        };

        Assert.True(EntryFieldDrag.TryGetValue(entry, EntryDragField.Title, allowPassword: false, out var title));
        Assert.Equal("Example", title);
        Assert.True(EntryFieldDrag.TryGetValue(entry, EntryDragField.UserName, allowPassword: false, out var userName));
        Assert.Equal("alice", userName);
        Assert.True(EntryFieldDrag.TryGetValue(entry, EntryDragField.Url, allowPassword: false, out var url));
        Assert.Equal("https://example.invalid", url);
        Assert.True(EntryFieldDrag.TryGetValue(entry, EntryDragField.Notes, allowPassword: false, out var notes));
        Assert.Equal("synthetic notes", notes);

        entry.ClearSecrets();
        Assert.False(EntryFieldDrag.TryGetValue(entry, EntryDragField.Title, allowPassword: false, out _));
    }

    [Fact]
    public void PasswordRequiresExplicitRevealPermission()
    {
        var entry = new PwEntry { Password = "secret" };

        Assert.False(EntryFieldDrag.TryGetValue(entry, EntryDragField.Password, allowPassword: false, out _));
        Assert.True(EntryFieldDrag.TryGetValue(entry, EntryDragField.Password, allowPassword: true, out var password));
        Assert.Equal("secret", password);
        entry.ClearSecrets();
    }
}
