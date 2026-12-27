namespace SQLitePass.Core.Models;

/// <summary>Explicit field-selection contract for applying the same group properties to multiple groups.</summary>
public sealed record GroupBatchEdit(
    bool ApplyIconIndex = false,
    int IconIndex = 48,
    bool ApplyCustomIcon = false,
    Guid CustomIconUuid = default,
    bool ApplyDefaultAutoTypeSequence = false,
    string? DefaultAutoTypeSequence = null,
    bool ApplyEnableAutoType = false,
    bool? EnableAutoType = null,
    bool ApplyEnableSearching = false,
    bool? EnableSearching = null,
    bool ApplyNotes = false,
    string Notes = "",
    bool ApplyIsExpanded = false,
    bool? IsExpanded = null,
    bool ApplyName = false,
    string Name = "",
    bool ApplyTags = false,
    string Tags = "",
    bool ApplyExpiryDate = false,
    DateTime? ExpiryDate = null)
{
    public const int MinimumIconIndex = 0;
    public const int MaximumIconIndex = 68;

    public void Validate()
    {
        if (!ApplyIconIndex && !ApplyCustomIcon && !ApplyDefaultAutoTypeSequence && !ApplyEnableAutoType &&
            !ApplyEnableSearching && !ApplyNotes && !ApplyIsExpanded && !ApplyName && !ApplyTags && !ApplyExpiryDate)
            throw new ArgumentException("Selezionare almeno una proprietà del gruppo da applicare.");
        if (ApplyIconIndex && IconIndex is < MinimumIconIndex or > MaximumIconIndex)
            throw new ArgumentOutOfRangeException(nameof(IconIndex), $"L'indice dell'icona deve essere compreso tra {MinimumIconIndex} e {MaximumIconIndex}.");
        if (ApplyDefaultAutoTypeSequence && DefaultAutoTypeSequence?.Length > 4096)
            throw new ArgumentOutOfRangeException(nameof(DefaultAutoTypeSequence), "La sequenza Auto-Type predefinita supera 4096 caratteri.");
        if (ApplyNotes && (Notes?.Length ?? 0) > PwGroup.MaximumNotesLength)
            throw new ArgumentOutOfRangeException(nameof(Notes), $"Le note del gruppo superano {PwGroup.MaximumNotesLength} unità UTF-16.");
        if (ApplyName && (string.IsNullOrWhiteSpace(Name) || Name.Trim().Length > PwGroup.MaximumNameLength || Name.Any(char.IsControl)))
            throw new ArgumentException($"Il nome del gruppo deve contenere da 1 a {PwGroup.MaximumNameLength} caratteri e non può contenere caratteri di controllo.", nameof(Name));
        if (ApplyTags && ((Tags?.Length ?? 0) > PwGroup.MaximumTagsLength || (Tags ?? string.Empty).Any(char.IsControl)))
            throw new ArgumentOutOfRangeException(nameof(Tags), $"I tag del gruppo non possono superare {PwGroup.MaximumTagsLength} caratteri né contenere caratteri di controllo.");
    }

    public PwGroup ApplyTo(PwGroup source)
    {
        ArgumentNullException.ThrowIfNull(source);
        Validate();
        PwGroup result = source.DeepClone();
        if (ApplyIconIndex) result.IconIndex = IconIndex;
        if (ApplyCustomIcon) result.CustomIconUuid = CustomIconUuid;
        if (ApplyDefaultAutoTypeSequence) result.DefaultAutoTypeSequence = DefaultAutoTypeSequence;
        if (ApplyEnableAutoType) result.EnableAutoType = EnableAutoType;
        if (ApplyEnableSearching) result.EnableSearching = EnableSearching;
        if (ApplyNotes) result.Notes = Notes ?? string.Empty;
        if (ApplyIsExpanded) result.IsExpanded = IsExpanded == true;
        if (ApplyName) result.Name = Name.Trim();
        if (ApplyTags) result.Tags = Tags ?? string.Empty;
        if (ApplyExpiryDate) result.ExpiryDate = ExpiryDate?.Date;
        return result;
    }
}
