using System.Xml.Linq;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public static partial class KeePassImportProfiles
{
    private static void ReadNPassword(XElement root, Guid destination, List<PwEntry> entries, CancellationToken token)
    {
        void Visit(XElement node, string[] path, string inheritedTags)
        {
            token.ThrowIfCancellationRequested();
            string tags = node.Element("keywords")?.Value ?? inheritedTags;
            foreach (var child in node.Elements())
            {
                if (child.Name == "folder")
                {
                    string name = string.Join(" ", child.Nodes().OfType<XText>().Select(t => t.Value.Trim()).Where(s => s.Length > 0));
                    if (name.Length is 0 or > 512 || name.Any(char.IsControl) || path.Length >= 64)
                        throw new InvalidDataException("Cartella nPassword non valida.");
                    Visit(child, [.. path, name], tags);
                }
                else if (child.Name == "record")
                {
                    var e = NewEntry(destination, path); entries.Add(e); CheckCount(entries.Count);
                    SetField(e, "Title", string.Join(" ", child.Nodes().OfType<XText>().Select(t => t.Value.Trim()).Where(s => s.Length > 0)));
                    e.Tags = child.Element("keywords")?.Value ?? tags;
                    bool expires = string.Equals(child.Element("expires")?.Value, "true", StringComparison.OrdinalIgnoreCase) ||
                        child.Element("expires")?.Value == "1";
                    foreach (var f in child.Elements())
                    {
                        string value = f.Value;
                        switch (f.Name.LocalName)
                        {
                            case "login": SetField(e, "UserName", value); break;
                            case "pass": SetField(e, "Password", value); break;
                            case "additional": AddCustom(e, "Password 2", value); break;
                            case "link": SetField(e, "Url", value); break;
                            case "comments": SetField(e, "Notes", value); break;
                            case "keywords": break;
                            case "expire_date": if (expires) SetDate(e, value, "Expiry"); break;
                            case "expires": break;
                            case "data": case "script": break;
                            case "macro":
                                string sequence = "";
                                bool safe = true;
                                foreach (var item in f.Elements("item"))
                                {
                                    string? mapped = item.Value.ToLowerInvariant() switch
                                    {
                                        "{login}" => "{USERNAME}", "{password}" => "{PASSWORD}",
                                        "{additional key}" => "{S:Password 2}", "{url}" => "{URL}",
                                        "{memo}" => "{NOTES}", "[tab]" => "{TAB}", "[enter]" => "{ENTER}", _ => null
                                    };
                                    if (mapped == null) { safe = false; break; }
                                    sequence += mapped;
                                }
                                if (safe && sequence.Length <= 4096)
                                {
                                    e.AutoTypeSequence = sequence; e.AutoTypeUseKeePassEnterAlias = true;
                                }
                                else { e.AutoTypeEnabled = false; AddCustom(e, "nPassword macro", value); }
                                break;
                            default: if (!f.HasElements) AddCustom(e, f.Name.LocalName, value);
                                else throw new InvalidDataException("Campo nPassword strutturato non supportato.");
                                break;
                        }
                    }
                }
            }
        }
        Visit(root, [], "");
    }
}
