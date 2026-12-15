using OrbitDrop.Core;

namespace OrbitDrop.Tools;

/// <summary>
/// 1.0.5 · What's using this file? (owner's pick, 2026-12-13; free): drag a file (or folder) that Windows says is "in
/// use", tap Shift to Actions, and let go on "Who's using it?". OrbitDrop names the apps that have it open and offers
/// to close them. The app shows the answer itself (NeedsInput), so there's nothing to run here.
/// </summary>
public sealed class FileUsersProvider : IOperationProvider
{
    public const string ProviderId = "file-users";
    public const string WhoId = "action.who-is-using";
    public string Id => ProviderId;

    public IEnumerable<OperationDescriptor> GetOperations(FileSet files, OperationMode mode)
    {
        if (mode != OperationMode.Actions || files.IsEmpty) yield break;
        yield return new(WhoId, ProviderId, OperationMode.Actions, "Who's using it?", null, "See which app has it open", "", "Looking", 292,
            NeedsInput: true, DoneTitle: "Checked");
    }

    public Task ExecuteAsync(OperationDescriptor operation, FileSet files, OperationContext context,
        IProgress<FileOutcome> progress, CancellationToken ct)
    {
        foreach (var f in files) progress.Report(new FileOutcome(f, OutcomeStatus.Skipped));
        return Task.CompletedTask;
    }

    public IEnumerable<(string Category, string Detail)> DescribeCapabilities()
    {
        yield return ("Who's using it?", "See which app has a file open when Windows says it's in use, and close it");
    }
}
