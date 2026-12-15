namespace OrbitDrop.Core;

/// <summary>Single source of truth for what the wheel may offer. The UI never hard-codes options.</summary>
public sealed class OperationRegistry
{
    private readonly Dictionary<string, IOperationProvider> _providers;

    public OperationRegistry(IEnumerable<IOperationProvider> providers) =>
        _providers = providers.ToDictionary(p => p.Id, StringComparer.Ordinal);

    public IReadOnlyCollection<IOperationProvider> Providers => _providers.Values;

    /// <summary>All options valid for every file in the set, in display order.</summary>
    public IReadOnlyList<OperationDescriptor> Query(FileSet files, OperationMode mode)
    {
        if (files.IsEmpty) return [];
        return _providers.Values.SelectMany(p => p.GetOperations(files, mode)).Where(d => d.Mode == mode).Select(Localize)
            .OrderBy(d => d.Order).ThenBy(d => d.Label, StringComparer.CurrentCulture).ToList();
    }

    /// <summary>The option's words in the app's language (<see cref="Loc"/>); ids and behaviour stay the same.</summary>
    public static OperationDescriptor Localize(OperationDescriptor d) => !Loc.Translated ? d : d with
    {
        Label = Loc.T(d.Label), DropText = Loc.T(d.DropText), DropInsert = Loc.T(d.DropInsert), ProgressTitle = Loc.T(d.ProgressTitle),
        DoneTitle = d.DoneTitle is null ? null : Loc.T(d.DoneTitle), Group = d.Group is null ? null : d.Group with { Label = Loc.T(d.Group.Label) },
    };

    public IOperationProvider ProviderFor(OperationDescriptor descriptor) =>
        _providers.TryGetValue(descriptor.ProviderId, out var p)
            ? p
            : throw new KeyNotFoundException($"No provider '{descriptor.ProviderId}' for '{descriptor.Id}'");
}
