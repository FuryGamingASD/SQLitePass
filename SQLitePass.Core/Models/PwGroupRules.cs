namespace SQLitePass.Core.Models;

public static class PwGroupRules
{
    public static IReadOnlyDictionary<Guid, bool> ResolveInherited(IEnumerable<PwGroup> groups,
        Func<PwGroup, bool?> rule, bool defaultValue)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(rule);
        var all = groups.ToArray();
        var byId = all.ToDictionary(group => group.Id);
        var children = all.Where(group => group.ParentId.HasValue)
            .ToLookup(group => group.ParentId!.Value);
        var result = new Dictionary<Guid, bool>(all.Length);
        var active = new HashSet<Guid>();

        void Visit(PwGroup group, bool inherited)
        {
            if (!active.Add(group.Id)) throw new InvalidDataException("La gerarchia dei gruppi contiene un ciclo.");
            bool effective = !group.IsRecycleBin && (rule(group) ?? inherited);
            result.Add(group.Id, effective);
            foreach (var child in children[group.Id]) Visit(child, effective);
            active.Remove(group.Id);
        }

        foreach (var root in all.Where(group => !group.ParentId.HasValue)) Visit(root, defaultValue);
        if (result.Count != all.Length || all.Any(group => !byId.ContainsKey(group.ParentId ?? group.Id)))
            throw new InvalidDataException("La gerarchia dei gruppi contiene gruppi orfani.");
        return result;
    }
}
