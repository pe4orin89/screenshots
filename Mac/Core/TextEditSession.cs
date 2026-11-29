namespace Screenshots.Mac.Core;

// One canvas edit produces one undo entry. Cancelling never overwrites text or
// adds a redundant undo snapshot, including a newly created empty text object.
public sealed class TextEditSession
{
    private readonly Document document;
    public Mark Mark { get; }
    private readonly string original;
    private readonly bool isNew;
    private bool finished;
    public TextEditSession(Document document, Mark mark, bool isNew)
    {
        this.document = document; Mark = mark; original = mark.Text; this.isNew = isNew;
    }
    public void Complete(bool commit)
    {
        if (finished) return; finished = true;
        string result = Mark.Text;
        if (!commit || isNew && string.IsNullOrWhiteSpace(result) && Mark.Tool == Tool.Text)
        {
            if (isNew) document.Objects.Remove(Mark); else Mark.Text = original;
            if (document.SelectedId == Mark.Id && isNew) document.SelectedId = null;
            return;
        }
        if (!isNew && result == original) return;
        int index = document.Objects.IndexOf(Mark);
        if (isNew) { document.Objects.Remove(Mark); document.SelectedId = null; } else Mark.Text = original;
        document.Remember();
        if (isNew) document.Objects.Insert(Math.Clamp(index, 0, document.Objects.Count), Mark);
        Mark.Text = result; document.SelectedId = Mark.Id;
    }
}
