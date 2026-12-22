using System.Security.Cryptography;

namespace SQLitePass.Core.Models;

/// <summary>Encrypted-vault custom icon metadata and PNG bytes.</summary>
public sealed class PwCustomIcon
{
    public const int MaximumNameLength = 256;
    public const int MaximumDataBytes = 512 * 1024;
    public const int MaximumCount = 256;
    public const int MaximumTotalDataBytes = 8 * 1024 * 1024;

    public Guid Uuid { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public byte[] Data { get; set; } = [];
    public DateTime? LastModificationTime { get; set; }

    public PwCustomIcon DeepClone() => new()
    {
        Uuid = Uuid,
        Name = Name,
        Data = Data.ToArray(),
        LastModificationTime = LastModificationTime
    };

    public void Clear()
    {
        CryptographicOperations.ZeroMemory(Data);
        Data = [];
        Name = string.Empty;
    }

    public static void Validate(PwCustomIcon icon)
    {
        ArgumentNullException.ThrowIfNull(icon);
        if (icon.Uuid == Guid.Empty) throw new InvalidDataException("Un’icona personalizzata non ha un UUID valido.");
        if (string.IsNullOrWhiteSpace(icon.Name) || icon.Name.Length > MaximumNameLength)
            throw new InvalidDataException($"Il nome dell’icona personalizzata deve avere da 1 a {MaximumNameLength} caratteri.");
        if (icon.Data is not { Length: > 0 and <= MaximumDataBytes })
            throw new InvalidDataException($"I dati dell’icona personalizzata devono essere compresi tra 1 e {MaximumDataBytes} byte.");
    }

    public static void ValidateCollection(IEnumerable<PwCustomIcon> icons)
    {
        ArgumentNullException.ThrowIfNull(icons);
        var list = icons.ToList();
        if (list.Count > MaximumCount) throw new InvalidDataException($"Il vault contiene più di {MaximumCount} icone personalizzate.");
        if (list.Select(icon => icon.Uuid).Distinct().Count() != list.Count)
            throw new InvalidDataException("Il vault contiene UUID duplicati per le icone personalizzate.");
        long total = 0;
        foreach (var icon in list)
        {
            Validate(icon);
            total = checked(total + icon.Data.Length);
        }
        if (total > MaximumTotalDataBytes)
            throw new InvalidDataException($"Le icone personalizzate superano il limite aggregato di {MaximumTotalDataBytes} byte.");
    }
}
