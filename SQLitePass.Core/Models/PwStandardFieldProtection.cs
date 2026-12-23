using System;

namespace SQLitePass.Core.Models;

[Flags]
public enum PwStandardFieldProtection
{
    None = 0,
    Title = 1,
    UserName = 2,
    Password = 4,
    Url = 8,
    Notes = 16,
    All = Title | UserName | Password | Url | Notes
}
