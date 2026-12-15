using OrbitDrop.Core;
using OrbitDrop.Jobs;
using OrbitDrop.UI.Toasts;

namespace OrbitDrop.Tests;

/// <summary>1.0.1 · A result that is an answer and not a file (Find the BPM) shows the answer on its card (a user: "BPM seems
/// to not show up once it finishes calculating it"; the card only said the file's name).</summary>
public class AnswerCardTests
{
    private sealed class Answers(params string?[] messages) : IOperationProvider
    {
        public string Id => "answers";
        public static OperationDescriptor Op { get; } = new("tool.answer", "answers", OperationMode.Tools, "Find the BPM", null, "How fast", "", "Listening", 0);
        public IEnumerable<OperationDescriptor> GetOperations(FileSet files, OperationMode mode) => [Op];
        public Task ExecuteAsync(OperationDescriptor operation, FileSet files, OperationContext context, IProgress<FileOutcome> progress, CancellationToken ct)
        {
            int i = 0;
            foreach (var f in files) progress.Report(new FileOutcome(f, OutcomeStatus.Succeeded, Message: messages[i++]));
            return Task.CompletedTask;
        }
    }

    private static async Task<Job> Run(string[] files, params string?[] messages)
    {
        var job = new JobQueue(new OperationRegistry([new Answers(messages)])).Enqueue(Answers.Op, new FileSet(files.Select(f => @"C:\x\" + f)), Ctx.Default());
        await job.Completion;
        return job;
    }

    [Fact]
    public async Task One_song_shows_its_BPM()
    {
        var (kind, title, detail) = ToastManager.Summarize(await Run(["song.mp3"], "128 BPM (copied)"));
        Assert.Equal(ToastKind.Success, kind);
        Assert.Equal("128 BPM (copied)", title);
        Assert.Equal("song.mp3", detail);
    }

    [Fact]
    public async Task Several_songs_show_their_answers()
    {
        var (_, title, detail) = ToastManager.Summarize(await Run(["a.mp3", "b.mp3"], "120 BPM (copied)", "90 BPM (copied)"));
        Assert.Equal("Find the BPM", title);
        Assert.Contains("120 BPM", detail);
        Assert.Contains("90 BPM", detail);
    }

    [Fact]
    public async Task Without_an_answer_it_still_names_the_file()
    {
        var (_, title, detail) = ToastManager.Summarize(await Run(["song.mp3"], (string?)null));
        Assert.Equal("Find the BPM", title);
        Assert.Equal("song.mp3", detail);
    }
}
