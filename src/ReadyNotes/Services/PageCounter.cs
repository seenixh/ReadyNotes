using System.Windows.Threading;
using ReadyNotes.Documents;

namespace ReadyNotes.Services;

/// <summary>Lays notes out on pages, just as they are printed, to say where each page starts. On a thread of its own, so that writing doesn't wait for it.</summary>
public static class PageCounter
{
    private static readonly Lazy<Dispatcher> Own = new(() =>
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() => { ready.SetResult(Dispatcher.CurrentDispatcher); Dispatcher.Run(); }) { IsBackground = true, Name = "Pages", Priority = ThreadPriority.BelowNormal };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.Result;
    });

    /// <summary>For each page after the first: the paragraph it starts in, and how many characters into it.</summary>
    public static Task<List<(int Paragraph, int Offset)>> StartsOf(NoteDoc doc, string title, NoteLook look, INoteImages images, PageSetup page) =>
        Own.Value.InvokeAsync(() => new NotePages(doc, title, look, images, page, page.Sheet, new PrintSetup(), draws: false).Starts(), DispatcherPriority.Background).Task;
}
